using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Data;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class SqliteProjectRepositoryTests
{
    [Fact]
    public async Task Persists_roots_projects_profiles_and_snapshots()
    {
        using var directory = new TestDirectory();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "DemoProject");
        File.WriteAllText(System.IO.Path.Combine(projectPath, "README.md"), "# Demo\n\nDemo project.");

        var databasePath = System.IO.Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();

        var root = await repository.AddRootAsync(rootPath, "Test root");
        var rules = (await repository.GetIgnoreRulesAsync()).ToList();
        var scanner = new ProjectScanner(new GitInfoReader());
        var scan = await scanner.ScanRootAsync(root, rules);
        var saveResult = await repository.SaveScanAsync(scan);

        Assert.Equal(1, saveResult.AddedProjects);
        var projects = await repository.GetProjectsAsync();
        var project = Assert.Single(projects);
        Assert.Equal("DemoProject", project.Name);
        Assert.Equal("Test root", project.RootName);
        Assert.True(project.IsAvailable);
        Assert.Contains("Demo project.", project.Profile.AutoDescription);

        project.Profile.ManualDescription = "Manual note";
        project.Profile.ProgressPercent = 42;
        project.Profile.ProgressNote = "In progress";
        await repository.SaveProfileAsync(project.Profile);

        var updated = Assert.Single(await repository.GetProjectsAsync());
        Assert.Equal("Manual note", updated.Profile.ManualDescription);
        Assert.Equal(42, updated.Profile.ProgressPercent);

        var snapshot = await repository.GetFolderSnapshotAsync(project.Id);
        Assert.Contains(snapshot, entry => entry.Name == "README.md");

        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Marks_existing_project_missing_when_it_disappears()
    {
        using var directory = new TestDirectory();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "Disappearing");
        File.WriteAllText(System.IO.Path.Combine(projectPath, "README.md"), "# Temporary");

        var databasePath = System.IO.Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var root = await repository.AddRootAsync(rootPath, null);
        var scanner = new ProjectScanner(new GitInfoReader());
        var rules = (await repository.GetIgnoreRulesAsync()).ToList();
        await repository.SaveScanAsync(await scanner.ScanRootAsync(root, rules));

        Directory.Delete(projectPath, recursive: true);
        var secondScan = await scanner.ScanRootAsync(root, rules);
        var saveResult = await repository.SaveScanAsync(secondScan);

        Assert.Equal(1, saveResult.MissingProjects);
        var project = Assert.Single(await repository.GetProjectsAsync());
        Assert.True(project.IsMissing);
        Assert.False(project.IsAvailable);

        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Stores_exclusion_state_and_settings()
    {
        using var directory = new TestDirectory();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "ExcludedProject");
        File.WriteAllText(System.IO.Path.Combine(projectPath, "README.md"), "# Excluded");

        var databasePath = System.IO.Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = (await repository.GetIgnoreRulesAsync()).ToList();
        var scanner = new ProjectScanner(new GitInfoReader());
        var scan = await scanner.ScanRootAsync(root, rules);
        scan.Projects[0].IsExcluded = true;
        await repository.SaveScanAsync(scan);

        var project = Assert.Single(await repository.GetProjectsAsync());
        Assert.True(project.IsExcluded);

        await repository.SetProjectExcludedAsync(project.Id, false);
        project = Assert.Single(await repository.GetProjectsAsync());
        Assert.False(project.IsExcluded);

        await repository.SaveSettingAsync("editor.customPath", @"C:\Tools\editor.exe");
        Assert.Equal(
            @"C:\Tools\editor.exe",
            await repository.GetSettingAsync("editor.customPath"));

        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Stores_and_reads_github_cache()
    {
        using var directory = new TestDirectory();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "GitHubProject");
        File.WriteAllText(System.IO.Path.Combine(projectPath, "README.md"), "# GitHub");

        var databasePath = System.IO.Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = (await repository.GetIgnoreRulesAsync()).ToList();
        var scanner = new ProjectScanner(new GitInfoReader());
        await repository.SaveScanAsync(await scanner.ScanRootAsync(root, rules));
        var project = Assert.Single(await repository.GetProjectsAsync());

        var cache = new GitHubRepositoryCache
        {
            ProjectId = project.Id,
            RepositoryFullName = "owner/repo",
            RepositoryUrl = "https://github.com/owner/repo",
            DefaultBranch = "main",
            Description = "Sample repository",
            Topics = ["dotnet", "wpf"],
            Stars = 123,
            Forks = 45,
            ETag = "\"etag\"",
            LanguagesETag = "\"languages-etag\"",
            LanguagesRawJson = """{"C#": 700, "Python": 300}""",
            Languages =
            [
                new GitHubLanguageShare { Name = "C#", Bytes = 700, Percentage = 70 },
                new GitHubLanguageShare { Name = "Python", Bytes = 300, Percentage = 30 }
            ],
            FetchedAt = DateTimeOffset.Now
        };
        await repository.SaveGitHubCacheAsync(cache);

        var saved = await repository.GetGitHubCacheAsync(project.Id);
        Assert.NotNull(saved);
        Assert.Equal("owner/repo", saved!.RepositoryFullName);
        Assert.Equal(123, saved.Stars);
        Assert.Equal(2, saved.Topics.Count);
        Assert.Equal(2, saved.Languages.Count);
        Assert.Equal("C# 70% · Python 30%", saved.TopLanguageSummary);

        var loadedProject = Assert.Single(await repository.GetProjectsAsync());
        Assert.NotNull(loadedProject.GitHub);
        Assert.Equal("Sample repository", loadedProject.GitHub!.Description);

        SqliteConnection.ClearAllPools();
    }
}
