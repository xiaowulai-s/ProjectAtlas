using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Infrastructure.Data;

public sealed class SqliteProjectRepository : IProjectRepository
{
    private readonly string _databasePath;
    private readonly string _connectionString;

    public SqliteProjectRepository(string databasePath)
    {
        Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;
        _databasePath = databasePath;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
            Pooling = true
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(_databasePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;",
            cancellationToken: cancellationToken));

        const string schema = """
            CREATE TABLE IF NOT EXISTS app_meta (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS roots (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                path TEXT NOT NULL COLLATE NOCASE UNIQUE,
                is_available INTEGER NOT NULL DEFAULT 1,
                last_scanned_at TEXT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS projects (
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

            CREATE INDEX IF NOT EXISTS ix_projects_root ON projects(root_id);
            CREATE INDEX IF NOT EXISTS ix_projects_parent ON projects(parent_id);

            CREATE TABLE IF NOT EXISTS profiles (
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

            CREATE TABLE IF NOT EXISTS git_cache (
                project_id TEXT PRIMARY KEY REFERENCES projects(id) ON DELETE CASCADE,
                is_repository INTEGER NOT NULL DEFAULT 0,
                branch TEXT NOT NULL DEFAULT '',
                last_commit_sha TEXT NOT NULL DEFAULT '',
                last_commit_message TEXT NOT NULL DEFAULT '',
                last_commit_at TEXT NULL,
                remote_url TEXT NOT NULL DEFAULT '',
                is_dirty INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS github_cache (
                project_id TEXT PRIMARY KEY REFERENCES projects(id) ON DELETE CASCADE,
                repository_full_name TEXT NOT NULL DEFAULT '',
                repository_url TEXT NOT NULL DEFAULT '',
                default_branch TEXT NOT NULL DEFAULT '',
                description TEXT NOT NULL DEFAULT '',
                topics_json TEXT NOT NULL DEFAULT '[]',
                stars INTEGER NOT NULL DEFAULT 0,
                forks INTEGER NOT NULL DEFAULT 0,
                etag TEXT NOT NULL DEFAULT '',
                languages_etag TEXT NOT NULL DEFAULT '',
                languages_json TEXT NOT NULL DEFAULT '[]',
                languages_raw_json TEXT NOT NULL DEFAULT '{}',
                fetched_at TEXT NOT NULL,
                metadata_fetched_at TEXT NULL,
                last_error TEXT NULL
            );

            CREATE TABLE IF NOT EXISTS tree_snapshots (
                project_id TEXT PRIMARY KEY REFERENCES projects(id) ON DELETE CASCADE,
                captured_at TEXT NOT NULL,
                payload BLOB NOT NULL
            );

            CREATE TABLE IF NOT EXISTS ignore_rules (
                id TEXT PRIMARY KEY,
                root_id TEXT NULL REFERENCES roots(id) ON DELETE CASCADE,
                pattern TEXT NOT NULL,
                is_enabled INTEGER NOT NULL DEFAULT 1,
                is_builtin INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS file_operations (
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

            CREATE TABLE IF NOT EXISTS scan_runs (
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

            CREATE TABLE IF NOT EXISTS settings (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );

            INSERT OR IGNORE INTO app_meta(key, value) VALUES ('schema_version', '1');
            """;

        await connection.ExecuteAsync(new CommandDefinition(
            schema,
            cancellationToken: cancellationToken));

        var githubColumns = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT name FROM pragma_table_info('github_cache');",
            cancellationToken: cancellationToken))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!githubColumns.Contains("languages_etag"))
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "ALTER TABLE github_cache ADD COLUMN languages_etag TEXT NOT NULL DEFAULT '';",
                cancellationToken: cancellationToken));
        }

        if (!githubColumns.Contains("languages_raw_json"))
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "ALTER TABLE github_cache ADD COLUMN languages_raw_json TEXT NOT NULL DEFAULT '{}';",
                cancellationToken: cancellationToken));
        }

        if (!githubColumns.Contains("metadata_fetched_at"))
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "ALTER TABLE github_cache ADD COLUMN metadata_fetched_at TEXT NULL;",
                cancellationToken: cancellationToken));
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO app_meta(key, value)
            VALUES('schema_version', '3')
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """,
            cancellationToken: cancellationToken));

        foreach (var pattern in DefaultIgnoreRules.Patterns)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO ignore_rules(id, root_id, pattern, is_enabled, is_builtin)
                SELECT @Id, NULL, @Pattern, 1, 1
                WHERE NOT EXISTS (
                    SELECT 1 FROM ignore_rules WHERE root_id IS NULL AND pattern = @Pattern
                );
                """,
                new { Id = Guid.NewGuid().ToString("N"), Pattern = pattern },
                cancellationToken: cancellationToken));
        }
    }

    public async Task<IReadOnlyList<ProjectRoot>> GetRootsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<RootRow>(new CommandDefinition(
            "SELECT * FROM roots ORDER BY name COLLATE NOCASE;",
            cancellationToken: cancellationToken));
        return rows.Select(MapRoot).ToList();
    }

    public async Task<ProjectRoot> AddRootAsync(
        string path,
        string? displayName,
        CancellationToken cancellationToken = default)
    {
        var normalizedPath = AppPaths.NormalizePath(path);
        if (!Directory.Exists(normalizedPath))
        {
            throw new DirectoryNotFoundException($"Directory does not exist: {normalizedPath}");
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        var existing = await connection.QuerySingleOrDefaultAsync<RootRow>(new CommandDefinition(
            "SELECT * FROM roots WHERE path = @Path COLLATE NOCASE;",
            new { Path = normalizedPath },
            cancellationToken: cancellationToken));

        if (existing is not null)
        {
            return MapRoot(existing);
        }

        var root = new ProjectRoot
        {
            Id = Guid.NewGuid(),
            Name = string.IsNullOrWhiteSpace(displayName)
                ? new DirectoryInfo(normalizedPath).Name
                : displayName.Trim(),
            Path = normalizedPath,
            IsAvailable = true,
            CreatedAt = DateTimeOffset.Now
        };

        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO roots(id, name, path, is_available, created_at)
            VALUES (@Id, @Name, @Path, 1, @CreatedAt);
            """,
            new
            {
                Id = root.Id.ToString("N"),
                root.Name,
                root.Path,
                CreatedAt = root.CreatedAt.ToString("O")
            },
            cancellationToken: cancellationToken));

        return root;
    }

    public async Task RemoveRootAsync(Guid rootId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM roots WHERE id = @RootId;",
            new { RootId = rootId.ToString("N") },
            cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<ProjectRecord>> GetProjectsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        var projectRows = await connection.QueryAsync<ProjectRow>(new CommandDefinition(
            """
            SELECT
                p.*,
                r.name AS root_name,
                r.path AS root_path,
                r.is_available AS root_is_available
            FROM projects p
            JOIN roots r ON r.id = p.root_id
            ORDER BY r.name COLLATE NOCASE, p.path COLLATE NOCASE;
            """,
            cancellationToken: cancellationToken));

        var profileRows = await connection.QueryAsync<ProfileRow>(new CommandDefinition(
            "SELECT * FROM profiles;",
            cancellationToken: cancellationToken));
        var profiles = profileRows.ToDictionary(row => row.ProjectId, MapProfile);

        var gitRows = await connection.QueryAsync<GitRow>(new CommandDefinition(
            "SELECT * FROM git_cache;",
            cancellationToken: cancellationToken));
        var gitInfos = gitRows.ToDictionary(row => row.ProjectId, MapGit);

        var githubRows = await connection.QueryAsync<GitHubRow>(new CommandDefinition(
            "SELECT * FROM github_cache;",
            cancellationToken: cancellationToken));
        var githubCaches = githubRows.ToDictionary(row => row.ProjectId, MapGitHub);

        return projectRows.Select(row =>
        {
            var project = MapProject(row);
            if (profiles.TryGetValue(row.Id, out var profile))
            {
                project.Profile = profile;
            }

            if (gitInfos.TryGetValue(row.Id, out var git))
            {
                project.Git = git;
            }

            if (githubCaches.TryGetValue(row.Id, out var github))
            {
                project.GitHub = github;
            }

            return project;
        }).ToList();
    }

    public async Task<ProjectRecord?> GetProjectAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        var projects = await GetProjectsAsync(cancellationToken);
        return projects.FirstOrDefault(project => project.Id == projectId);
    }

    public async Task<GitHubRepositoryCache?> GetGitHubCacheAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<GitHubRow>(new CommandDefinition(
            "SELECT * FROM github_cache WHERE project_id = @ProjectId;",
            new { ProjectId = projectId.ToString("N") },
            cancellationToken: cancellationToken));
        return row is null ? null : MapGitHub(row);
    }

    public async Task SaveGitHubCacheAsync(
        GitHubRepositoryCache cache,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO github_cache(
                project_id, repository_full_name, repository_url, default_branch,
                description, topics_json, stars, forks, etag, languages_json,
                languages_etag, languages_raw_json, fetched_at, metadata_fetched_at, last_error)
            VALUES(
                @ProjectId, @RepositoryFullName, @RepositoryUrl, @DefaultBranch,
                @Description, @TopicsJson, @Stars, @Forks, @ETag, @LanguagesJson,
                @LanguagesETag, @LanguagesRawJson, @FetchedAt, @MetadataFetchedAt, @LastError)
            ON CONFLICT(project_id) DO UPDATE SET
                repository_full_name = excluded.repository_full_name,
                repository_url = excluded.repository_url,
                default_branch = excluded.default_branch,
                description = excluded.description,
                topics_json = excluded.topics_json,
                stars = excluded.stars,
                forks = excluded.forks,
                etag = excluded.etag,
                languages_etag = excluded.languages_etag,
                languages_json = excluded.languages_json,
                languages_raw_json = excluded.languages_raw_json,
                fetched_at = excluded.fetched_at,
                metadata_fetched_at = excluded.metadata_fetched_at,
                last_error = excluded.last_error;
            """,
            new
            {
                ProjectId = cache.ProjectId.ToString("N"),
                cache.RepositoryFullName,
                cache.RepositoryUrl,
                cache.DefaultBranch,
                cache.Description,
                TopicsJson = JsonSerializer.Serialize(cache.Topics),
                cache.Stars,
                cache.Forks,
                cache.ETag,
                cache.LanguagesETag,
                LanguagesJson = JsonSerializer.Serialize(cache.Languages),
                cache.LanguagesRawJson,
                FetchedAt = cache.FetchedAt.ToString("O"),
                MetadataFetchedAt = cache.MetadataFetchedAt?.ToString("O"),
                cache.LastError
            },
            cancellationToken: cancellationToken));
    }

    public async Task<ScanPersistenceResult> SaveScanAsync(
        RootScanResult scanResult,
        CancellationToken cancellationToken = default)
    {
        var result = new ScanPersistenceResult();
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE roots
                SET is_available = @IsAvailable,
                    last_scanned_at = @LastScannedAt
                WHERE id = @RootId;
                """,
                new
                {
                    RootId = scanResult.RootId.ToString("N"),
                    IsAvailable = scanResult.IsAvailable ? 1 : 0,
                    LastScannedAt = scanResult.ScannedAt.ToString("O")
                },
                transaction,
                cancellationToken: cancellationToken));

            var existingRows = (await connection.QueryAsync<ProjectRow>(new CommandDefinition(
                "SELECT * FROM projects WHERE root_id = @RootId;",
                new { RootId = scanResult.RootId.ToString("N") },
                transaction,
                cancellationToken: cancellationToken)))
                .ToList();
            var existingByPath = existingRows.ToDictionary(
                row => row.Path,
                StringComparer.OrdinalIgnoreCase);

            var existingProfileRows = (await connection.QueryAsync<ProfileRow>(new CommandDefinition(
                """
                SELECT pr.*
                FROM profiles pr
                JOIN projects p ON p.id = pr.project_id
                WHERE p.root_id = @RootId;
                """,
                new { RootId = scanResult.RootId.ToString("N") },
                transaction,
                cancellationToken: cancellationToken)))
                .ToDictionary(row => row.ProjectId, StringComparer.OrdinalIgnoreCase);

            var pathToProjectId = existingRows.ToDictionary(
                row => row.Path,
                row => row.Id,
                StringComparer.OrdinalIgnoreCase);

            var discoveredPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var now = scanResult.ScannedAt.ToString("O");

            foreach (var project in scanResult.Projects
                         .OrderBy(item => item.Path.Count(character => character is '\\' or '/'))
                         .ThenBy(item => item.Path, StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                discoveredPaths.Add(project.Path);
                var existing = existingByPath.GetValueOrDefault(project.Path);
                var projectId = existing?.Id ?? Guid.NewGuid().ToString("N");
                pathToProjectId[project.Path] = projectId;

                Guid? parentId = null;
                if (!string.IsNullOrWhiteSpace(project.ParentPath) &&
                    pathToProjectId.TryGetValue(project.ParentPath, out var parentValue))
                {
                    parentId = Guid.ParseExact(parentValue, "N");
                }

                if (existing is null)
                {
                    await connection.ExecuteAsync(new CommandDefinition(
                        """
                        INSERT INTO projects(
                            id, root_id, parent_id, name, path, kind,
                            is_manually_added, is_excluded, is_missing,
                            first_seen_at, last_seen_at, folder_count, file_count, sort_order)
                        VALUES(
                            @Id, @RootId, @ParentId, @Name, @Path, @Kind,
                            0, @IsExcluded, 0, @Now, @Now, @FolderCount, @FileCount, 0);
                        """,
                        new
                        {
                            Id = projectId,
                            RootId = scanResult.RootId.ToString("N"),
                            ParentId = parentId?.ToString("N"),
                            project.Name,
                            project.Path,
                            Kind = (int)project.Kind,
                            Now = now,
                            project.FolderCount,
                            project.FileCount,
                            IsExcluded = project.IsExcluded ? 1 : 0
                        },
                        transaction,
                        cancellationToken: cancellationToken));
                    result.AddedProjects++;
                }
                else
                {
                    await connection.ExecuteAsync(new CommandDefinition(
                        """
                        UPDATE projects
                        SET parent_id = @ParentId,
                            name = @Name,
                            kind = @Kind,
                            is_missing = 0,
                            last_seen_at = @Now,
                            folder_count = @FolderCount,
                            file_count = @FileCount
                        WHERE id = @Id;
                        """,
                        new
                        {
                            Id = projectId,
                            ParentId = parentId?.ToString("N"),
                            project.Name,
                            Kind = (int)project.Kind,
                            Now = now,
                            project.FolderCount,
                            project.FileCount
                        },
                        transaction,
                        cancellationToken: cancellationToken));
                    result.UpdatedProjects++;
                }

                var existingProfile = existingProfileRows.GetValueOrDefault(projectId);
                var pendingCreated = await UpsertProfileAsync(
                    connection,
                    transaction,
                    projectId,
                    project.Extraction,
                    existingProfile,
                    scanResult.ScannedAt,
                    cancellationToken);
                if (pendingCreated)
                {
                    result.PendingDescriptionUpdates++;
                }

                await UpsertGitAsync(
                    connection,
                    transaction,
                    projectId,
                    project.Git,
                    cancellationToken);

                await UpsertTreeSnapshotAsync(
                    connection,
                    transaction,
                    projectId,
                    project.FolderEntries,
                    scanResult.ScannedAt,
                    cancellationToken);
            }

            foreach (var existing in existingRows.Where(row =>
                         !discoveredPaths.Contains(row.Path)))
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE projects SET is_missing = 1 WHERE id = @Id;",
                    new { Id = existing.Id },
                    transaction,
                    cancellationToken: cancellationToken));
                result.MissingProjects++;
            }

            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO scan_runs(
                    id, root_id, started_at, completed_at, is_available,
                    project_count, added_count, missing_count, error_message)
                VALUES(
                    @Id, @RootId, @StartedAt, @CompletedAt, @IsAvailable,
                    @ProjectCount, @AddedCount, @MissingCount, @ErrorMessage);
                """,
                new
                {
                    Id = Guid.NewGuid().ToString("N"),
                    RootId = scanResult.RootId.ToString("N"),
                    StartedAt = scanResult.ScannedAt.ToString("O"),
                    CompletedAt = DateTimeOffset.Now.ToString("O"),
                    IsAvailable = scanResult.IsAvailable ? 1 : 0,
                    ProjectCount = scanResult.Projects.Count,
                    AddedCount = result.AddedProjects,
                    MissingCount = result.MissingProjects,
                    ErrorMessage = scanResult.ErrorMessage
                },
                transaction,
                cancellationToken: cancellationToken));

            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task SaveProfileAsync(
        ProjectProfile profile,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE profiles
            SET manual_description = @ManualDescription,
                manual_function_description = @ManualFunctionDescription,
                progress_percent = @ProgressPercent,
                progress_note = @ProgressNote
            WHERE project_id = @ProjectId;
            """,
            new
            {
                ProjectId = profile.ProjectId.ToString("N"),
                profile.ManualDescription,
                profile.ManualFunctionDescription,
                ProgressPercent = Math.Clamp(profile.ProgressPercent, 0, 100),
                profile.ProgressNote
            },
            cancellationToken: cancellationToken));
    }

    public async Task SetProjectExcludedAsync(
        Guid projectId,
        bool isExcluded,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE projects SET is_excluded = @IsExcluded WHERE id = @ProjectId;",
            new
            {
                ProjectId = projectId.ToString("N"),
                IsExcluded = isExcluded ? 1 : 0
            },
            cancellationToken: cancellationToken));
    }

    public async Task RelocateProjectTreeAsync(
        Guid projectId,
        string oldPath,
        string newPath,
        CancellationToken cancellationToken = default)
    {
        var normalizedOldPath = AppPaths.NormalizePath(oldPath);
        var normalizedNewPath = AppPaths.NormalizePath(newPath);
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            var project = await connection.QuerySingleOrDefaultAsync<ProjectRow>(new CommandDefinition(
                "SELECT * FROM projects WHERE id = @ProjectId;",
                new { ProjectId = projectId.ToString("N") },
                transaction,
                cancellationToken: cancellationToken));
            if (project is null)
            {
                throw new InvalidOperationException("Project was not found.");
            }

            if (!PathEquals(project.Path, normalizedOldPath))
            {
                throw new InvalidOperationException("The project path changed before the operation was saved.");
            }

            var roots = (await connection.QueryAsync<RootRow>(new CommandDefinition(
                "SELECT * FROM roots;",
                transaction: transaction,
                cancellationToken: cancellationToken))).ToList();
            var destinationRoot = roots
                .Where(root => IsStrictAncestor(root.Path, normalizedNewPath))
                .OrderByDescending(root => root.Path.Length)
                .FirstOrDefault();
            if (destinationRoot is null)
            {
                throw new InvalidOperationException("The destination is outside all managed roots.");
            }

            if (IsSameOrDescendant(normalizedOldPath, normalizedNewPath))
            {
                throw new InvalidOperationException("A project cannot be moved inside itself.");
            }

            var rows = (await connection.QueryAsync<ProjectRow>(new CommandDefinition(
                "SELECT * FROM projects;",
                transaction,
                cancellationToken: cancellationToken))).ToList();

            var oldPrefix = normalizedOldPath + Path.DirectorySeparatorChar;
            var subtree = rows
                .Where(row => PathEquals(row.Path, normalizedOldPath) ||
                              row.Path.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase))
                .OrderBy(row => row.Path.Length)
                .ToList();
            var subtreeIds = subtree.Select(row => row.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var outside = rows.Where(row => !subtreeIds.Contains(row.Id)).ToList();

            var plannedPaths = subtree.ToDictionary(
                row => row.Id,
                row =>
                {
                    var suffix = row.Path.Length == normalizedOldPath.Length
                        ? string.Empty
                        : row.Path[normalizedOldPath.Length..];
                    return normalizedNewPath + suffix;
                },
                StringComparer.OrdinalIgnoreCase);

            if (outside.Any(row => plannedPaths.Values.Any(path => PathEquals(row.Path, path))))
            {
                throw new InvalidOperationException("The destination path is already managed by another project.");
            }

            var newParentId = outside
                .Where(row => IsStrictAncestor(row.Path, normalizedNewPath))
                .OrderByDescending(row => row.Path.Length)
                .Select(row => row.Id)
                .FirstOrDefault();

            foreach (var row in subtree)
            {
                var updatedPath = plannedPaths[row.Id];
                var isRootProject = string.Equals(row.Id, project.Id, StringComparison.OrdinalIgnoreCase);
                await connection.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE projects
                    SET path = @Path,
                        root_id = @NewRootId,
                        name = CASE WHEN @IsRootProject = 1 THEN @Name ELSE name END,
                        parent_id = CASE WHEN @IsRootProject = 1 THEN @ParentId ELSE parent_id END
                    WHERE id = @Id;
                    """,
                    new
                    {
                        Id = row.Id,
                        Path = updatedPath,
                        IsRootProject = isRootProject ? 1 : 0,
                        Name = Path.GetFileName(normalizedNewPath),
                        ParentId = newParentId,
                        NewRootId = destinationRoot.Id
                    },
                    transaction,
                    cancellationToken: cancellationToken));
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task SetProjectTreeDeletedAsync(
        Guid projectId,
        bool isDeleted,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            var project = await connection.QuerySingleOrDefaultAsync<ProjectRow>(new CommandDefinition(
                "SELECT * FROM projects WHERE id = @ProjectId;",
                new { ProjectId = projectId.ToString("N") },
                transaction,
                cancellationToken: cancellationToken));
            if (project is null)
            {
                throw new InvalidOperationException("Project was not found.");
            }

            var rows = (await connection.QueryAsync<ProjectRow>(new CommandDefinition(
                "SELECT * FROM projects WHERE root_id = @RootId;",
                new { project.RootId },
                transaction,
                cancellationToken: cancellationToken))).ToList();
            var prefix = project.Path + Path.DirectorySeparatorChar;
            var subtree = rows.Where(row =>
                PathEquals(row.Path, project.Path) ||
                row.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

            foreach (var row in subtree)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    """
                    UPDATE projects
                    SET is_missing = @Deleted,
                        is_excluded = @Deleted
                    WHERE id = @Id;
                    """,
                    new
                    {
                        Id = row.Id,
                        Deleted = isDeleted ? 1 : 0
                    },
                    transaction,
                    cancellationToken: cancellationToken));
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task RemoveProjectTreeAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            var project = await connection.QuerySingleOrDefaultAsync<ProjectRow>(new CommandDefinition(
                "SELECT * FROM projects WHERE id = @ProjectId;",
                new { ProjectId = projectId.ToString("N") },
                transaction,
                cancellationToken: cancellationToken));
            if (project is null)
            {
                return;
            }

            var rows = (await connection.QueryAsync<ProjectRow>(new CommandDefinition(
                "SELECT * FROM projects WHERE root_id = @RootId;",
                new { project.RootId },
                transaction,
                cancellationToken: cancellationToken))).ToList();
            var prefix = project.Path + Path.DirectorySeparatorChar;
            var subtreeIds = rows
                .Where(row => PathEquals(row.Path, project.Path) ||
                              row.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(row => row.Path.Length)
                .Select(row => row.Id)
                .ToList();

            foreach (var id in subtreeIds)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "DELETE FROM projects WHERE id = @Id;",
                    new { Id = id },
                    transaction,
                    cancellationToken: cancellationToken));
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task AddFileOperationAsync(
        FileOperationRecord operation,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO file_operations(
                    id, operation_type, project_id, source_path, destination_path,
                    created_at, undone_at, is_undoable, details_json)
                VALUES(
                    @Id, @OperationType, @ProjectId, @SourcePath, @DestinationPath,
                    @CreatedAt, @UndoneAt, @IsUndoable, @DetailsJson);
                """,
                new
                {
                    Id = operation.Id.ToString("N"),
                    OperationType = operation.Kind.ToString(),
                    ProjectId = operation.ProjectId?.ToString("N"),
                    operation.SourcePath,
                    operation.DestinationPath,
                    CreatedAt = operation.CreatedAt.ToString("O"),
                    UndoneAt = operation.UndoneAt?.ToString("O"),
                    IsUndoable = operation.IsUndoable ? 1 : 0,
                    operation.DetailsJson
                },
                transaction,
                cancellationToken: cancellationToken));

            var cutoff = DateTimeOffset.Now.AddDays(-90).ToString("O");
            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM file_operations WHERE created_at < @Cutoff;",
                new { Cutoff = cutoff },
                transaction,
                cancellationToken: cancellationToken));
            await connection.ExecuteAsync(new CommandDefinition(
                """
                DELETE FROM file_operations
                WHERE id IN (
                    SELECT id FROM file_operations
                    ORDER BY created_at DESC
                    LIMIT -1 OFFSET 200
                );
                """,
                transaction: transaction,
                cancellationToken: cancellationToken));

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IReadOnlyList<FileOperationRecord>> GetFileOperationsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<FileOperationRow>(new CommandDefinition(
            "SELECT * FROM file_operations ORDER BY created_at DESC;",
            cancellationToken: cancellationToken));
        return rows.Select(MapFileOperation).ToList();
    }

    public async Task MarkFileOperationUndoneAsync(
        Guid operationId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE file_operations SET undone_at = @UndoneAt WHERE id = @Id;",
            new
            {
                Id = operationId.ToString("N"),
                UndoneAt = DateTimeOffset.Now.ToString("O")
            },
            cancellationToken: cancellationToken));
    }

    public async Task ApplyPendingAutoSummaryAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE profiles
            SET auto_description = COALESCE(pending_auto_description, auto_description),
                auto_function_description = COALESCE(pending_auto_function_description, auto_function_description),
                fingerprint = COALESCE(pending_fingerprint, fingerprint),
                pending_auto_description = NULL,
                pending_auto_function_description = NULL,
                pending_fingerprint = NULL
            WHERE project_id = @ProjectId;
            """,
            new { ProjectId = projectId.ToString("N") },
            cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<FolderEntry>> GetFolderSnapshotAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        var payload = await connection.ExecuteScalarAsync<byte[]?>(new CommandDefinition(
            "SELECT payload FROM tree_snapshots WHERE project_id = @ProjectId;",
            new { ProjectId = projectId.ToString("N") },
            cancellationToken: cancellationToken));
        return payload is null ? [] : DeserializeSnapshot(payload);
    }

    public async Task<IReadOnlyList<IgnoreRule>> GetIgnoreRulesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<IgnoreRuleRow>(new CommandDefinition(
            """
            SELECT *
            FROM ignore_rules
            ORDER BY
                is_builtin DESC,
                CASE WHEN pattern LIKE '!%' THEN 1 ELSE 0 END,
                pattern COLLATE NOCASE;
            """,
            cancellationToken: cancellationToken));
        return rows.Select(row => new IgnoreRule
        {
            Id = Guid.ParseExact(row.Id, "N"),
            RootId = string.IsNullOrWhiteSpace(row.RootId)
                ? null
                : Guid.ParseExact(row.RootId, "N"),
            Pattern = row.Pattern,
            IsEnabled = row.IsEnabled != 0,
            IsBuiltIn = row.IsBuiltIn != 0
        }).ToList();
    }

    public async Task AddIgnoreRuleAsync(
        string pattern,
        Guid? rootId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedPattern = pattern.Trim();
        if (normalizedPattern.Length == 0)
        {
            throw new ArgumentException("Ignore rule cannot be empty.", nameof(pattern));
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        var existing = await connection.QuerySingleOrDefaultAsync<string?>(new CommandDefinition(
            """
            SELECT id
            FROM ignore_rules
            WHERE pattern = @Pattern
              AND ((root_id IS NULL AND @RootId IS NULL) OR root_id = @RootId);
            """,
            new { Pattern = normalizedPattern, RootId = rootId?.ToString("N") },
            cancellationToken: cancellationToken));
        if (existing is not null)
        {
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO ignore_rules(id, root_id, pattern, is_enabled, is_builtin)
            VALUES(@Id, @RootId, @Pattern, 1, 0);
            """,
            new
            {
                Id = Guid.NewGuid().ToString("N"),
                RootId = rootId?.ToString("N"),
                Pattern = normalizedPattern
            },
            cancellationToken: cancellationToken));
    }

    public async Task SetIgnoreRuleEnabledAsync(
        Guid ruleId,
        bool isEnabled,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE ignore_rules SET is_enabled = @IsEnabled WHERE id = @Id;",
            new
            {
                Id = ruleId.ToString("N"),
                IsEnabled = isEnabled ? 1 : 0
            },
            cancellationToken: cancellationToken));
    }

    public async Task DeleteIgnoreRuleAsync(
        Guid ruleId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM ignore_rules WHERE id = @Id AND is_builtin = 0;",
            new { Id = ruleId.ToString("N") },
            cancellationToken: cancellationToken));
    }

    public async Task<string?> GetSettingAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<string?>(new CommandDefinition(
            "SELECT value FROM settings WHERE key = @Key;",
            new { Key = key },
            cancellationToken: cancellationToken));
    }

    public async Task SaveSettingAsync(
        string key,
        string value,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO settings(key, value)
            VALUES(@Key, @Value)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """,
            new { Key = key, Value = value },
            cancellationToken: cancellationToken));
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;",
            cancellationToken: cancellationToken));
        return connection;
    }

    private static async Task<bool> UpsertProfileAsync(
        SqliteConnection connection,
        System.Data.Common.DbTransaction transaction,
        string projectId,
        ExtractedProjectInfo extraction,
        ProfileRow? existing,
        DateTimeOffset extractedAt,
        CancellationToken cancellationToken)
    {
        var isPending = false;
        var setAuto = existing is null || string.IsNullOrWhiteSpace(existing.Fingerprint);
        var setPending = false;

        if (existing is not null && !string.IsNullOrWhiteSpace(existing.Fingerprint))
        {
            if (!string.Equals(existing.Fingerprint, extraction.Fingerprint, StringComparison.Ordinal))
            {
                var descriptionUnchanged =
                    string.Equals(
                        existing.AutoDescription,
                        extraction.Description,
                        StringComparison.Ordinal) &&
                    string.Equals(
                        existing.AutoFunctionDescription,
                        extraction.FunctionDescription,
                        StringComparison.Ordinal);

                if (descriptionUnchanged)
                {
                    setAuto = true;
                }
                else if (!string.Equals(
                             existing.PendingFingerprint,
                             extraction.Fingerprint,
                             StringComparison.Ordinal))
                {
                    setPending = true;
                    isPending = true;
                }
            }
        }

        if (existing is null)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO profiles(
                    project_id, auto_description, auto_function_description,
                    manual_description, manual_function_description,
                    progress_percent, progress_note, tech_stack_json, scripts_json,
                    entry_points_json, main_directories_json, source_files_json,
                    fingerprint, extracted_at,
                    pending_auto_description, pending_auto_function_description, pending_fingerprint)
                VALUES(
                    @ProjectId, @AutoDescription, @AutoFunctionDescription,
                    '', '', 0, '', @TechStackJson, @ScriptsJson,
                    @EntryPointsJson, @MainDirectoriesJson, @SourceFilesJson,
                    @Fingerprint, @ExtractedAt,
                    NULL, NULL, NULL);
                """,
                ProfileParameters(projectId, extraction, extractedAt),
                transaction,
                cancellationToken: cancellationToken));
            return false;
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE profiles
            SET auto_description = CASE WHEN @SetAuto = 1 THEN @AutoDescription ELSE auto_description END,
                auto_function_description = CASE WHEN @SetAuto = 1 THEN @AutoFunctionDescription ELSE auto_function_description END,
                fingerprint = CASE WHEN @SetAuto = 1 THEN @Fingerprint ELSE fingerprint END,
                pending_auto_description = CASE
                    WHEN @SetAuto = 1 THEN NULL
                    WHEN @SetPending = 1 THEN @AutoDescription
                    ELSE pending_auto_description
                END,
                pending_auto_function_description = CASE
                    WHEN @SetAuto = 1 THEN NULL
                    WHEN @SetPending = 1 THEN @AutoFunctionDescription
                    ELSE pending_auto_function_description
                END,
                pending_fingerprint = CASE
                    WHEN @SetAuto = 1 THEN NULL
                    WHEN @SetPending = 1 THEN @Fingerprint
                    ELSE pending_fingerprint
                END,
                tech_stack_json = @TechStackJson,
                scripts_json = @ScriptsJson,
                entry_points_json = @EntryPointsJson,
                main_directories_json = @MainDirectoriesJson,
                source_files_json = @SourceFilesJson,
                extracted_at = @ExtractedAt
            WHERE project_id = @ProjectId;
            """,
            new
            {
                ProjectId = projectId,
                SetAuto = setAuto ? 1 : 0,
                SetPending = setPending ? 1 : 0,
                extraction.Description,
                FunctionDescription = extraction.FunctionDescription,
                extraction.Fingerprint,
                ExtractedAt = extractedAt.ToString("O"),
                TechStackJson = JsonSerializer.Serialize(extraction.TechStack),
                ScriptsJson = JsonSerializer.Serialize(extraction.Scripts),
                EntryPointsJson = JsonSerializer.Serialize(extraction.EntryPoints),
                MainDirectoriesJson = JsonSerializer.Serialize(extraction.MainDirectories),
                SourceFilesJson = JsonSerializer.Serialize(extraction.SourceFiles),
                AutoDescription = extraction.Description,
                AutoFunctionDescription = extraction.FunctionDescription
            },
            transaction,
            cancellationToken: cancellationToken));

        return isPending;
    }

    private static object ProfileParameters(
        string projectId,
        ExtractedProjectInfo extraction,
        DateTimeOffset extractedAt) =>
        new
        {
            ProjectId = projectId,
            AutoDescription = extraction.Description,
            AutoFunctionDescription = extraction.FunctionDescription,
            TechStackJson = JsonSerializer.Serialize(extraction.TechStack),
            ScriptsJson = JsonSerializer.Serialize(extraction.Scripts),
            EntryPointsJson = JsonSerializer.Serialize(extraction.EntryPoints),
            MainDirectoriesJson = JsonSerializer.Serialize(extraction.MainDirectories),
            SourceFilesJson = JsonSerializer.Serialize(extraction.SourceFiles),
            extraction.Fingerprint,
            ExtractedAt = extractedAt.ToString("O")
        };

    private static async Task UpsertGitAsync(
        SqliteConnection connection,
        System.Data.Common.DbTransaction transaction,
        string projectId,
        GitInfo? git,
        CancellationToken cancellationToken)
    {
        git ??= new GitInfo();
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO git_cache(
                project_id, is_repository, branch, last_commit_sha,
                last_commit_message, last_commit_at, remote_url, is_dirty)
            VALUES(
                @ProjectId, @IsRepository, @Branch, @LastCommitSha,
                @LastCommitMessage, @LastCommitAt, @RemoteUrl, @IsDirty)
            ON CONFLICT(project_id) DO UPDATE SET
                is_repository = excluded.is_repository,
                branch = excluded.branch,
                last_commit_sha = excluded.last_commit_sha,
                last_commit_message = excluded.last_commit_message,
                last_commit_at = excluded.last_commit_at,
                remote_url = excluded.remote_url,
                is_dirty = excluded.is_dirty;
            """,
            new
            {
                ProjectId = projectId,
                IsRepository = git.IsRepository ? 1 : 0,
                git.Branch,
                git.LastCommitSha,
                git.LastCommitMessage,
                LastCommitAt = git.LastCommitAt?.ToString("O"),
                git.RemoteUrl,
                IsDirty = git.IsDirty ? 1 : 0
            },
            transaction,
            cancellationToken: cancellationToken));
    }

    private static async Task UpsertTreeSnapshotAsync(
        SqliteConnection connection,
        System.Data.Common.DbTransaction transaction,
        string projectId,
        IReadOnlyList<FolderEntry> entries,
        DateTimeOffset capturedAt,
        CancellationToken cancellationToken)
    {
        var payload = CompressSnapshot(entries);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO tree_snapshots(project_id, captured_at, payload)
            VALUES(@ProjectId, @CapturedAt, @Payload)
            ON CONFLICT(project_id) DO UPDATE SET
                captured_at = excluded.captured_at,
                payload = excluded.payload;
            """,
            new
            {
                ProjectId = projectId,
                CapturedAt = capturedAt.ToString("O"),
                Payload = payload
            },
            transaction,
            cancellationToken: cancellationToken));
    }

    private static byte[] CompressSnapshot(IReadOnlyList<FolderEntry> entries)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        using (var writer = new StreamWriter(gzip, Encoding.UTF8))
        {
            writer.Write(JsonSerializer.Serialize(entries));
        }

        return output.ToArray();
    }

    private static IReadOnlyList<FolderEntry> DeserializeSnapshot(byte[] payload)
    {
        using var input = new MemoryStream(payload);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        return JsonSerializer.Deserialize<List<FolderEntry>>(reader.ReadToEnd()) ?? [];
    }

    private static ProjectRoot MapRoot(RootRow row) =>
        new()
        {
            Id = Guid.ParseExact(row.Id, "N"),
            Name = row.Name,
            Path = row.Path,
            IsAvailable = row.IsAvailable != 0,
            LastScannedAt = ParseDate(row.LastScannedAt),
            CreatedAt = ParseDate(row.CreatedAt) ?? DateTimeOffset.MinValue
        };

    private static ProjectRecord MapProject(ProjectRow row) =>
        new()
        {
            Id = Guid.ParseExact(row.Id, "N"),
            RootId = Guid.ParseExact(row.RootId, "N"),
            ParentId = string.IsNullOrWhiteSpace(row.ParentId)
                ? null
                : Guid.ParseExact(row.ParentId, "N"),
            RootName = row.RootName,
            RootPath = row.RootPath,
            RootIsAvailable = row.RootIsAvailable != 0,
            Name = row.Name,
            Path = row.Path,
            Kind = (ProjectKind)row.Kind,
            IsManuallyAdded = row.IsManuallyAdded != 0,
            IsExcluded = row.IsExcluded != 0,
            IsMissing = row.IsMissing != 0,
            FirstSeenAt = ParseDate(row.FirstSeenAt) ?? DateTimeOffset.MinValue,
            LastSeenAt = ParseDate(row.LastSeenAt) ?? DateTimeOffset.MinValue,
            FolderCount = row.FolderCount,
            FileCount = row.FileCount
        };

    private static ProjectProfile MapProfile(ProfileRow row) =>
        new()
        {
            ProjectId = Guid.ParseExact(row.ProjectId, "N"),
            AutoDescription = row.AutoDescription,
            AutoFunctionDescription = row.AutoFunctionDescription,
            ManualDescription = row.ManualDescription,
            ManualFunctionDescription = row.ManualFunctionDescription,
            ProgressPercent = row.ProgressPercent,
            ProgressNote = row.ProgressNote,
            TechStack = DeserializeList(row.TechStackJson),
            Scripts = DeserializeList(row.ScriptsJson),
            EntryPoints = DeserializeList(row.EntryPointsJson),
            MainDirectories = DeserializeList(row.MainDirectoriesJson),
            SourceFiles = DeserializeList(row.SourceFilesJson),
            Fingerprint = row.Fingerprint,
            ExtractedAt = ParseDate(row.ExtractedAt),
            PendingAutoDescription = row.PendingAutoDescription,
            PendingAutoFunctionDescription = row.PendingAutoFunctionDescription,
            PendingFingerprint = row.PendingFingerprint
        };

    private static GitInfo MapGit(GitRow row) =>
        new()
        {
            IsRepository = row.IsRepository != 0,
            Branch = row.Branch,
            LastCommitSha = row.LastCommitSha,
            LastCommitMessage = row.LastCommitMessage,
            LastCommitAt = ParseDate(row.LastCommitAt),
            RemoteUrl = row.RemoteUrl,
            IsDirty = row.IsDirty != 0
        };

    private static GitHubRepositoryCache MapGitHub(GitHubRow row) =>
        new()
        {
            ProjectId = Guid.ParseExact(row.ProjectId, "N"),
            RepositoryFullName = row.RepositoryFullName,
            RepositoryUrl = row.RepositoryUrl,
            DefaultBranch = row.DefaultBranch,
            Description = row.Description,
            Topics = DeserializeList(row.TopicsJson),
            Stars = row.Stars,
            Forks = row.Forks,
            ETag = row.ETag,
            LanguagesETag = row.LanguagesETag,
            Languages = DeserializeLanguages(row.LanguagesJson),
            LanguagesRawJson = row.LanguagesRawJson,
            FetchedAt = ParseDate(row.FetchedAt) ?? DateTimeOffset.MinValue,
            MetadataFetchedAt = ParseDate(row.MetadataFetchedAt),
            LastError = row.LastError
        };

    private static FileOperationRecord MapFileOperation(FileOperationRow row) =>
        new()
        {
            Id = Guid.ParseExact(row.Id, "N"),
            Kind = Enum.TryParse<FileOperationKind>(row.OperationType, ignoreCase: true, out var kind)
                ? kind
                : FileOperationKind.Move,
            ProjectId = string.IsNullOrWhiteSpace(row.ProjectId)
                ? null
                : Guid.ParseExact(row.ProjectId, "N"),
            SourcePath = row.SourcePath,
            DestinationPath = row.DestinationPath,
            CreatedAt = ParseDate(row.CreatedAt) ?? DateTimeOffset.MinValue,
            UndoneAt = ParseDate(row.UndoneAt),
            IsUndoable = row.IsUndoable != 0,
            DetailsJson = row.DetailsJson
        };

    private static List<string> DeserializeList(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static List<GitHubLanguageShare> DeserializeLanguages(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<GitHubLanguageShare>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static DateTimeOffset? ParseDate(string? value) =>
        DateTimeOffset.TryParse(value, out var date) ? date : null;

    private static bool PathEquals(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(left),
            Path.TrimEndingDirectorySeparator(right),
            StringComparison.OrdinalIgnoreCase);

    private static bool IsStrictAncestor(string ancestor, string candidate)
    {
        var normalizedAncestor = Path.TrimEndingDirectorySeparator(ancestor) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(normalizedAncestor, StringComparison.OrdinalIgnoreCase) &&
               !PathEquals(ancestor, candidate);
    }

    private static bool IsSameOrDescendant(string ancestor, string candidate) =>
        PathEquals(ancestor, candidate) || IsStrictAncestor(ancestor, candidate);
}

internal sealed class RootRow
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int IsAvailable { get; set; }
    public string? LastScannedAt { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}

internal sealed class ProjectRow
{
    public string Id { get; set; } = string.Empty;
    public string RootId { get; set; } = string.Empty;
    public string? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int Kind { get; set; }
    public int IsManuallyAdded { get; set; }
    public int IsExcluded { get; set; }
    public int IsMissing { get; set; }
    public string FirstSeenAt { get; set; } = string.Empty;
    public string LastSeenAt { get; set; } = string.Empty;
    public int FolderCount { get; set; }
    public int FileCount { get; set; }
    public int SortOrder { get; set; }
    public string RootName { get; set; } = string.Empty;
    public string RootPath { get; set; } = string.Empty;
    public int RootIsAvailable { get; set; }
}

internal sealed class ProfileRow
{
    public string ProjectId { get; set; } = string.Empty;
    public string AutoDescription { get; set; } = string.Empty;
    public string AutoFunctionDescription { get; set; } = string.Empty;
    public string ManualDescription { get; set; } = string.Empty;
    public string ManualFunctionDescription { get; set; } = string.Empty;
    public int ProgressPercent { get; set; }
    public string ProgressNote { get; set; } = string.Empty;
    public string TechStackJson { get; set; } = "[]";
    public string ScriptsJson { get; set; } = "[]";
    public string EntryPointsJson { get; set; } = "[]";
    public string MainDirectoriesJson { get; set; } = "[]";
    public string SourceFilesJson { get; set; } = "[]";
    public string? Fingerprint { get; set; }
    public string? ExtractedAt { get; set; }
    public string? PendingAutoDescription { get; set; }
    public string? PendingAutoFunctionDescription { get; set; }
    public string? PendingFingerprint { get; set; }
}

internal sealed class GitRow
{
    public string ProjectId { get; set; } = string.Empty;
    public int IsRepository { get; set; }
    public string Branch { get; set; } = string.Empty;
    public string LastCommitSha { get; set; } = string.Empty;
    public string LastCommitMessage { get; set; } = string.Empty;
    public string? LastCommitAt { get; set; }
    public string RemoteUrl { get; set; } = string.Empty;
    public int IsDirty { get; set; }
}

internal sealed class GitHubRow
{
    public string ProjectId { get; set; } = string.Empty;
    public string RepositoryFullName { get; set; } = string.Empty;
    public string RepositoryUrl { get; set; } = string.Empty;
    public string DefaultBranch { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string TopicsJson { get; set; } = "[]";
    public int Stars { get; set; }
    public int Forks { get; set; }
    public string ETag { get; set; } = string.Empty;
    public string LanguagesETag { get; set; } = string.Empty;
    public string LanguagesJson { get; set; } = "[]";
    public string LanguagesRawJson { get; set; } = "{}";
    public string FetchedAt { get; set; } = string.Empty;
    public string? MetadataFetchedAt { get; set; }
    public string? LastError { get; set; }
}

internal sealed class IgnoreRuleRow
{
    public string Id { get; set; } = string.Empty;
    public string? RootId { get; set; }
    public string Pattern { get; set; } = string.Empty;
    public int IsEnabled { get; set; }
    public int IsBuiltIn { get; set; }
}

internal sealed class FileOperationRow
{
    public string Id { get; set; } = string.Empty;
    public string OperationType { get; set; } = string.Empty;
    public string? ProjectId { get; set; }
    public string SourcePath { get; set; } = string.Empty;
    public string? DestinationPath { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string? UndoneAt { get; set; }
    public int IsUndoable { get; set; }
    public string DetailsJson { get; set; } = "{}";
}
