using Dapper;
using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Data;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class ProjectMetadataTests
{
    [Fact]
    public async Task Migrates_v3_database_and_preserves_existing_profile_data()
    {
        using var directory = new TestDirectory();
        var databasePath = Path.Combine(directory.Path, "projectatlas.db");
        await CreateLegacyV3DatabaseAsync(databasePath);

        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();

        var project = Assert.Single(await repository.GetProjectsAsync());
        Assert.Equal("Legacy manual note", project.Profile.ManualDescription);
        Assert.Equal(37, project.Profile.ProgressPercent);
        Assert.Equal("Legacy progress note", project.Profile.ProgressNote);
        Assert.Equal("Legacy auto summary", project.Profile.AutoDescription);
        Assert.Equal(string.Empty, project.Profile.Category);
        Assert.Empty(project.Profile.Tags);
        Assert.False(project.Profile.IsFavorite);
        Assert.Equal(ProjectLifecycleStage.Planning, project.Profile.LifecycleStage);
        Assert.Equal(ProjectPriority.Medium, project.Profile.Priority);

        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
        await connection.OpenAsync();
        var version = await connection.ExecuteScalarAsync<string>(
            "SELECT value FROM app_meta WHERE key = 'schema_version';");
        Assert.Equal("7", version);
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Saves_and_reloads_fixed_project_fields_with_normalized_tags()
    {
        using var directory = new TestDirectory();
        var databasePath = Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "MetadataProject");
        File.WriteAllText(Path.Combine(projectPath, "README.md"), "# Metadata");
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = await repository.GetIgnoreRulesAsync();
        var scan = await new ProjectScanner(new GitInfoReader()).ScanRootAsync(root, rules);
        await repository.SaveScanAsync(scan);

        var project = Assert.Single(await repository.GetProjectsAsync());
        var profile = project.Profile;
        profile.Category = " Desktop ";
        profile.Tags = ["WPF", " dotnet ", "wpf", ""];
        profile.IsFavorite = true;
        profile.LifecycleStage = ProjectLifecycleStage.Testing;
        profile.Priority = ProjectPriority.High;
        profile.Owner = " Atlas Team ";
        profile.ProjectUrl = " https://example.test/atlas ";
        await repository.SaveProfileAsync(profile);

        var saved = Assert.Single(await repository.GetProjectsAsync()).Profile;
        Assert.Equal("Desktop", saved.Category);
        Assert.Equal(["dotnet", "WPF"], saved.Tags);
        Assert.True(saved.IsFavorite);
        Assert.Equal(ProjectLifecycleStage.Testing, saved.LifecycleStage);
        Assert.Equal(ProjectPriority.High, saved.Priority);
        Assert.Equal("Atlas Team", saved.Owner);
        Assert.Equal("https://example.test/atlas", saved.ProjectUrl);
        SqliteConnection.ClearAllPools();
    }

    private static async Task CreateLegacyV3DatabaseAsync(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ToString());
        await connection.OpenAsync();
        await connection.ExecuteAsync(
            """
            CREATE TABLE app_meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            INSERT INTO app_meta(key, value) VALUES('schema_version', '3');

            CREATE TABLE roots (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                path TEXT NOT NULL COLLATE NOCASE UNIQUE,
                is_available INTEGER NOT NULL DEFAULT 1,
                last_scanned_at TEXT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE projects (
                id TEXT PRIMARY KEY,
                root_id TEXT NOT NULL REFERENCES roots(id) ON DELETE CASCADE,
                parent_id TEXT NULL REFERENCES projects(id) ON DELETE SET NULL,
                name TEXT NOT NULL,
                path TEXT NOT NULL COLLATE NOCASE,
                kind INTEGER NOT NULL,
                is_manually_added INTEGER NOT NULL DEFAULT 0,
                is_excluded INTEGER NOT NULL DEFAULT 0,
                is_missing INTEGER NOT NULL DEFAULT 0,
                first_seen_at TEXT NOT NULL,
                last_seen_at TEXT NOT NULL,
                folder_count INTEGER NOT NULL DEFAULT 0,
                file_count INTEGER NOT NULL DEFAULT 0,
                sort_order INTEGER NOT NULL DEFAULT 0,
                UNIQUE(root_id, path)
            );

            CREATE TABLE profiles (
                project_id TEXT PRIMARY KEY REFERENCES projects(id) ON DELETE CASCADE,
                auto_description TEXT NOT NULL DEFAULT '',
                auto_function_description TEXT NOT NULL DEFAULT '',
                manual_description TEXT NOT NULL DEFAULT '',
                manual_function_description TEXT NOT NULL DEFAULT '',
                progress_percent INTEGER NOT NULL DEFAULT 0,
                progress_note TEXT NOT NULL DEFAULT '',
                tech_stack_json TEXT NOT NULL DEFAULT '[]',
                scripts_json TEXT NOT NULL DEFAULT '[]',
                entry_points_json TEXT NOT NULL DEFAULT '[]',
                main_directories_json TEXT NOT NULL DEFAULT '[]',
                source_files_json TEXT NOT NULL DEFAULT '[]',
                fingerprint TEXT NULL,
                extracted_at TEXT NULL,
                pending_auto_description TEXT NULL,
                pending_auto_function_description TEXT NULL,
                pending_fingerprint TEXT NULL
            );

            CREATE TABLE git_cache (
                project_id TEXT PRIMARY KEY REFERENCES projects(id) ON DELETE CASCADE,
                is_repository INTEGER NOT NULL DEFAULT 0,
                branch TEXT NOT NULL DEFAULT '',
                last_commit_sha TEXT NOT NULL DEFAULT '',
                last_commit_message TEXT NOT NULL DEFAULT '',
                last_commit_at TEXT NULL,
                remote_url TEXT NOT NULL DEFAULT '',
                is_dirty INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE github_cache (
                project_id TEXT PRIMARY KEY REFERENCES projects(id) ON DELETE CASCADE,
                repository_full_name TEXT NOT NULL DEFAULT '',
                repository_url TEXT NOT NULL DEFAULT '',
                default_branch TEXT NOT NULL DEFAULT '',
                description TEXT NOT NULL DEFAULT '',
                topics_json TEXT NOT NULL DEFAULT '[]',
                stars INTEGER NOT NULL DEFAULT 0,
                forks INTEGER NOT NULL DEFAULT 0,
                etag TEXT NOT NULL DEFAULT '',
                languages_json TEXT NOT NULL DEFAULT '[]',
                fetched_at TEXT NOT NULL,
                last_error TEXT NULL
            );

            CREATE TABLE tree_snapshots (
                project_id TEXT PRIMARY KEY REFERENCES projects(id) ON DELETE CASCADE,
                captured_at TEXT NOT NULL,
                payload BLOB NOT NULL
            );

            CREATE TABLE ignore_rules (
                id TEXT PRIMARY KEY,
                root_id TEXT NULL REFERENCES roots(id) ON DELETE CASCADE,
                pattern TEXT NOT NULL,
                is_enabled INTEGER NOT NULL DEFAULT 1,
                is_builtin INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE file_operations (
                id TEXT PRIMARY KEY,
                operation_type TEXT NOT NULL,
                project_id TEXT NULL,
                source_path TEXT NOT NULL,
                destination_path TEXT NULL,
                created_at TEXT NOT NULL,
                undone_at TEXT NULL,
                is_undoable INTEGER NOT NULL DEFAULT 1,
                details_json TEXT NOT NULL DEFAULT '{}'
            );

            CREATE TABLE scan_runs (
                id TEXT PRIMARY KEY,
                root_id TEXT NOT NULL REFERENCES roots(id) ON DELETE CASCADE,
                started_at TEXT NOT NULL,
                completed_at TEXT NOT NULL,
                is_available INTEGER NOT NULL,
                project_count INTEGER NOT NULL,
                added_count INTEGER NOT NULL,
                missing_count INTEGER NOT NULL,
                error_message TEXT NULL
            );

            CREATE TABLE settings (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """);

        var rootId = Guid.NewGuid().ToString("N");
        var projectId = Guid.NewGuid().ToString("N");
        await connection.ExecuteAsync(
            """
            INSERT INTO roots(id, name, path, is_available, created_at)
            VALUES(@RootId, 'Legacy', @RootPath, 1, @Now);
            INSERT INTO projects(
                id, root_id, name, path, kind, first_seen_at, last_seen_at)
            VALUES(
                @ProjectId, @RootId, 'LegacyProject', @ProjectPath, 0, @Now, @Now);
            INSERT INTO profiles(
                project_id, auto_description, manual_description,
                progress_percent, progress_note, fingerprint)
            VALUES(
                @ProjectId, 'Legacy auto summary', 'Legacy manual note',
                37, 'Legacy progress note', 'fingerprint');
            """,
            new
            {
                RootId = rootId,
                ProjectId = projectId,
                RootPath = @"C:\LegacyRoot",
                ProjectPath = @"C:\LegacyRoot\LegacyProject",
                Now = DateTimeOffset.UtcNow.ToString("O")
            });
    }
}
