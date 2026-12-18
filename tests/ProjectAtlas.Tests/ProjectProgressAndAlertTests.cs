using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Data;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class ProjectProgressAndAlertTests
{
    [Fact]
    public void Progress_signal_is_bounded_and_uses_recent_commits_and_todos()
    {
        var now = new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero);
        var signal = ProjectProgressCalculator.BuildSignal(
            Guid.NewGuid(),
            @"C:\Project",
            new GitInfo
            {
                IsRepository = true,
                LastCommitSha = "abc",
                LastCommitAt = now.AddDays(-1),
                RecentCommits =
                [
                    new GitCommitSummary { CommittedAt = now.AddDays(-1) }
                ]
            },
            uncommittedChanges: 2,
            uncommittedFiles: 2,
            todoCount: 3,
            fixmeCount: 1,
            now);

        Assert.Equal(1, signal.CommitsLast30Days);
        Assert.InRange(signal.SuggestedProgress, 0, 100);
        Assert.Contains("abc", signal.SignalFingerprint);
    }

    [Fact]
    public void Alert_calculator_finds_new_pending_github_and_inactive_projects()
    {
        var now = new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero);
        var projects = new[]
        {
            new ProjectRecord
            {
                Id = Guid.NewGuid(),
                Name = "New",
                FirstSeenAt = now.AddDays(-1),
                Profile = new ProjectProfile(),
                GitHub = new GitHubRepositoryCache { LastError = "404" }
            },
            new ProjectRecord
            {
                Id = Guid.NewGuid(),
                Name = "Inactive",
                FirstSeenAt = now.AddYears(-1),
                Profile = new ProjectProfile(),
                Git = new GitInfo
                {
                    IsRepository = true,
                    LastCommitAt = now.AddDays(-90)
                }
            }
        };

        var alerts = ProjectAlertCalculator.Calculate(projects, now);

        Assert.Contains(alerts, alert => alert.Kind == "new");
        Assert.Contains(alerts, alert => alert.Kind == "github");
        Assert.Contains(alerts, alert => alert.Kind == "inactive");
    }

    [Fact]
    public async Task Persists_progress_links_and_ai_summary()
    {
        using var directory = new TestDirectory();
        var databasePath = Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var rootPath = directory.CreateDirectory("root");
        var firstPath = directory.CreateDirectory("root", "First");
        var secondPath = directory.CreateDirectory("root", "Second");
        File.WriteAllText(Path.Combine(firstPath, "README.md"), "# First");
        File.WriteAllText(Path.Combine(secondPath, "README.md"), "# Second");
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = await repository.GetIgnoreRulesAsync();
        var scan = await new ProjectScanner(new GitInfoReader()).ScanRootAsync(root, rules);
        await repository.SaveScanAsync(scan);
        var projects = await repository.GetProjectsAsync();
        var first = projects.Single(project => project.Name == "First");
        var second = projects.Single(project => project.Name == "Second");

        await repository.SaveProgressSignalAsync(new ProjectProgressSignal
        {
            ProjectId = first.Id,
            SuggestedProgress = 61,
            CalculatedAt = DateTimeOffset.Now
        });
        await repository.AddProjectLinkAsync(new ProjectLink
        {
            Id = Guid.NewGuid(),
            SourceProjectId = first.Id,
            TargetProjectId = second.Id,
            Type = ProjectLinkType.DependsOn,
            Note = "depends",
            CreatedAt = DateTimeOffset.Now
        });
        await repository.SaveAiSummaryAsync(new ProjectAiSummary
        {
            ProjectId = first.Id,
            Summary = "Local summary",
            Model = "local",
            SourceScope = "README.md",
            GeneratedAt = DateTimeOffset.Now
        });

        var loaded = Assert.Single(await repository.GetProjectsAsync(), project => project.Id == first.Id);
        Assert.Equal(61, loaded.ProgressSignal!.SuggestedProgress);
        Assert.Single(loaded.Links);
        Assert.Equal(ProjectLinkType.DependsOn, loaded.Links[0].Type);
        Assert.Equal("Local summary", loaded.AiSummary!.Summary);
        SqliteConnection.ClearAllPools();
    }
}
