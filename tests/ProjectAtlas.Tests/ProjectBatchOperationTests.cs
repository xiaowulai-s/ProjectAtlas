using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Data;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class ProjectBatchOperationTests
{
    [Fact]
    public async Task Batch_excludes_and_restores_distinct_projects()
    {
        using var directory = new TestDirectory();
        var (repository, projects) = await CreateProjectsAsync(directory, 3);
        var ids = projects.Take(2).Select(project => project.Id).ToList();

        await repository.SetProjectsExcludedAsync(ids.Concat([ids[0]]).ToList(), true);
        var afterExclude = (await repository.GetProjectsAsync())
            .ToDictionary(project => project.Id);
        Assert.All(ids, id => Assert.True(afterExclude[id].IsExcluded));
        Assert.False(afterExclude[projects[2].Id].IsExcluded);

        await repository.SetProjectsExcludedAsync(ids, false);
        var afterRestore = (await repository.GetProjectsAsync())
            .ToDictionary(project => project.Id);
        Assert.All(ids, id => Assert.False(afterRestore[id].IsExcluded));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Batch_metadata_updates_favorite_stage_priority_and_appends_tags()
    {
        using var directory = new TestDirectory();
        var (repository, projects) = await CreateProjectsAsync(directory, 2);
        var ids = projects.Select(project => project.Id).ToList();
        foreach (var project in projects)
        {
            project.Profile.ManualDescription = "keep description";
            project.Profile.ProgressPercent = 42;
            project.Profile.ProgressNote = "keep note";
            project.Profile.Tags = ["existing"];
            await repository.SaveProfileAsync(project.Profile);
        }

        await repository.UpdateProjectMetadataBatchAsync(new ProjectBatchUpdate
        {
            ProjectIds = ids,
            IsFavorite = true,
            LifecycleStage = ProjectLifecycleStage.Testing,
            Priority = ProjectPriority.High,
            Tags = ["new", " NEW ", "shared"]
        });

        var updated = await repository.GetProjectsAsync();
        Assert.All(updated, project =>
        {
            Assert.True(project.Profile.IsFavorite);
            Assert.Equal(ProjectLifecycleStage.Testing, project.Profile.LifecycleStage);
            Assert.Equal(ProjectPriority.High, project.Profile.Priority);
            Assert.Equal(["existing", "new", "shared"], project.Profile.Tags);
            Assert.Equal("keep description", project.Profile.ManualDescription);
            Assert.Equal(42, project.Profile.ProgressPercent);
            Assert.Equal("keep note", project.Profile.ProgressNote);
        });
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Batch_metadata_replace_tags_and_ignore_empty_selection()
    {
        using var directory = new TestDirectory();
        var (repository, projects) = await CreateProjectsAsync(directory, 2);
        var ids = projects.Select(project => project.Id).ToList();
        foreach (var project in projects)
        {
            project.Profile.Tags = ["old"];
            await repository.SaveProfileAsync(project.Profile);
        }

        await repository.UpdateProjectMetadataBatchAsync(new ProjectBatchUpdate
        {
            ProjectIds = ids,
            ReplaceTags = true,
            Tags = ["replacement", "replacement"]
        });
        var replaced = await repository.GetProjectsAsync();
        Assert.All(replaced, project => Assert.Equal(["replacement"], project.Profile.Tags));

        await repository.UpdateProjectMetadataBatchAsync(new ProjectBatchUpdate
        {
            ProjectIds = [],
            IsFavorite = false
        });
        var unchanged = await repository.GetProjectsAsync();
        Assert.All(unchanged, project => Assert.Equal(["replacement"], project.Profile.Tags));
        SqliteConnection.ClearAllPools();
    }

    private static async Task<(SqliteProjectRepository Repository, List<ProjectRecord> Projects)>
        CreateProjectsAsync(TestDirectory directory, int count)
    {
        var databasePath = Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var rootPath = directory.CreateDirectory("root");
        var root = await repository.AddRootAsync(rootPath, null);
        for (var index = 0; index < count; index++)
        {
            var projectPath = directory.CreateDirectory("root", $"Project{index}");
            File.WriteAllText(Path.Combine(projectPath, "README.md"), $"# Project {index}");
        }

        var rules = await repository.GetIgnoreRulesAsync();
        var scan = await new ProjectScanner(new GitInfoReader()).ScanRootAsync(root, rules);
        await repository.SaveScanAsync(scan);
        return (repository, (await repository.GetProjectsAsync()).ToList());
    }
}
