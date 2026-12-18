using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Data;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class ProjectScanCacheTests
{
    [Fact]
    public async Task Incremental_scan_reuses_unchanged_project_and_rescans_changed_project()
    {
        using var directory = new TestDirectory();
        var rootPath = directory.CreateDirectory("workspace");
        var projectPath = directory.CreateDirectory("workspace", "Alpha");
        File.WriteAllText(Path.Combine(projectPath, "README.md"), "# Alpha");
        var root = new ProjectRoot
        {
            Id = Guid.NewGuid(),
            Name = "workspace",
            Path = rootPath
        };
        var rules = DefaultIgnoreRules.Patterns
            .Select(pattern => new IgnoreRule
            {
                Id = Guid.NewGuid(),
                Pattern = pattern,
                IsEnabled = true,
                IsBuiltIn = true
            })
            .ToList();
        var scanner = new ProjectScanner(new GitInfoReader());
        var first = await scanner.ScanRootAsync(root, rules);
        Assert.Equal(1, first.ScannedProjects);
        var signatures = first.Projects.ToDictionary(
            project => project.Path,
            project => project.ScanSignature,
            StringComparer.OrdinalIgnoreCase);

        var second = await scanner.ScanRootAsync(
            root,
            rules,
            signatures,
            forceFullScan: false);
        Assert.Equal(1, second.ReusedProjects);
        Assert.Equal(0, second.ScannedProjects);
        Assert.True(Assert.Single(second.Projects).IsUnchanged);

        File.AppendAllText(Path.Combine(projectPath, "README.md"), "\nchanged");
        File.SetLastWriteTimeUtc(Path.Combine(projectPath, "README.md"), DateTime.UtcNow.AddMinutes(1));
        var third = await scanner.ScanRootAsync(
            root,
            rules,
            signatures,
            forceFullScan: false);
        Assert.Equal(0, third.ReusedProjects);
        Assert.Equal(1, third.ScannedProjects);

        var forced = await scanner.ScanRootAsync(
            root,
            rules,
            signatures,
            forceFullScan: true);
        Assert.Equal(0, forced.ReusedProjects);
        Assert.Equal(1, forced.ScannedProjects);
    }

    [Fact]
    public async Task Repository_persists_scan_cache_and_migrates_to_schema_v5()
    {
        using var directory = new TestDirectory();
        var databasePath = Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "Project");
        File.WriteAllText(Path.Combine(projectPath, "README.md"), "# Project");
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = await repository.GetIgnoreRulesAsync();
        var scanner = new ProjectScanner(new GitInfoReader());
        var scan = await scanner.ScanRootAsync(root, rules);
        await repository.SaveScanAsync(scan);

        var signatures = await repository.GetProjectScanSignaturesAsync(root.Id);
        Assert.Single(signatures);
        Assert.True(signatures.ContainsKey(projectPath));

        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
        await connection.OpenAsync();
        await using var version = connection.CreateCommand();
        version.CommandText = "SELECT value FROM app_meta WHERE key = 'schema_version';";
        Assert.Equal("8", Convert.ToString(await version.ExecuteScalarAsync()));
        SqliteConnection.ClearAllPools();
    }
}
