using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Data;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class GitStateTests
{
    [Fact]
    public async Task Persists_git_tracking_and_recent_commits()
    {
        using var directory = new TestDirectory();
        var databasePath = Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "GitProject");
        File.WriteAllText(Path.Combine(projectPath, "README.md"), "# Git Project");
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = await repository.GetIgnoreRulesAsync();
        var scan = await new ProjectScanner(new GitInfoReader()).ScanRootAsync(root, rules);
        scan.Projects[0].Git = new GitInfo
        {
            IsRepository = true,
            Branch = "feature/test",
            RemoteUrl = "https://example.test/repo.git",
            IsDirty = true,
            AheadCount = 2,
            BehindCount = 1,
            UpstreamBranch = "origin/feature/test",
            IsDetachedHead = false,
            RecentCommits =
            [
                new GitCommitSummary
                {
                    Sha = "1234567890",
                    ShortSha = "1234567",
                    Message = "Test commit",
                    Author = "Tester",
                    CommittedAt = DateTimeOffset.UtcNow
                }
            ]
        };
        await repository.SaveScanAsync(scan);

        var project = Assert.Single(await repository.GetProjectsAsync());
        Assert.NotNull(project.Git);
        Assert.Equal(2, project.Git!.AheadCount);
        Assert.Equal(1, project.Git.BehindCount);
        Assert.Equal("origin/feature/test", project.Git.UpstreamBranch);
        Assert.Single(project.Git.RecentCommits);
        Assert.Equal("Test commit", project.Git.RecentCommits[0].Message);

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
        Assert.Equal("7", Convert.ToString(await version.ExecuteScalarAsync()));
        SqliteConnection.ClearAllPools();
    }
}
