using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Tests;

public sealed class ProjectDashboardCalculatorTests
{
    [Fact]
    public void Calculates_project_dashboard_distributions()
    {
        var now = new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero);
        var projects = new[]
        {
            CreateProject(
                "Alpha",
                "Root A",
                stage: ProjectLifecycleStage.Development,
                priority: ProjectPriority.High,
                category: "Desktop",
                techStack: ["C#", ".NET"],
                languages: [("C#", 800), ("JavaScript", 200)],
                isRepository: true,
                lastCommitAt: now.AddDays(-2)),
            CreateProject(
                "Beta",
                "Root A",
                stage: ProjectLifecycleStage.Testing,
                priority: ProjectPriority.Medium,
                category: "Desktop",
                techStack: ["Python"],
                languages: [("Python", 500)],
                isRepository: true,
                isDirty: true),
            CreateProject(
                "Missing",
                "Root B",
                isMissing: true)
        };

        var snapshot = ProjectDashboardCalculator.Calculate(projects, now);

        Assert.Equal(2, snapshot.TotalProjects);
        Assert.Equal(2, snapshot.OnlineProjects);
        Assert.Equal(1, snapshot.MissingProjects);
        Assert.Equal(2, snapshot.GitRepositoryProjects);
        Assert.Equal(1, snapshot.DirtyProjects);
        Assert.Equal(1, snapshot.RecentlyActiveProjects);
        Assert.Equal(1, snapshot.StageDistribution.Single(item => item.Label == "开发").Count);
        Assert.Contains(snapshot.PriorityDistribution, item => item.Label == "高" && item.Count == 1);
        Assert.Contains(snapshot.CategoryDistribution, item => item.Label == "Desktop" && item.Count == 2);
        Assert.Contains(snapshot.TechStackDistribution, item => item.Label == "C#" && item.Count == 1);
        Assert.Contains(
            snapshot.GitHubLanguageDistribution,
            item => item.Label == "C#" && Math.Abs(item.Percentage - 53.3) < 0.1);
        Assert.Single(snapshot.MissingItems);
    }

    [Fact]
    public void Empty_dashboard_is_safe()
    {
        var snapshot = ProjectDashboardCalculator.Calculate([]);

        Assert.Equal(0, snapshot.TotalProjects);
        Assert.Equal(0, snapshot.AverageProgress);
        Assert.All(snapshot.StageDistribution, item => Assert.Equal(0, item.Count));
        Assert.All(snapshot.PriorityDistribution, item => Assert.Equal(0, item.Count));
    }

    private static ProjectRecord CreateProject(
        string name,
        string rootName,
        ProjectLifecycleStage stage = ProjectLifecycleStage.Planning,
        ProjectPriority priority = ProjectPriority.Medium,
        string category = "",
        IReadOnlyList<string>? techStack = null,
        IReadOnlyList<(string Name, long Bytes)>? languages = null,
        bool isMissing = false,
        bool isRepository = false,
        bool isDirty = false,
        DateTimeOffset? lastCommitAt = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            RootName = rootName,
            Path = $@"C:\{rootName}\{name}",
            RootIsAvailable = true,
            IsMissing = isMissing,
            Profile = new ProjectProfile
            {
                LifecycleStage = stage,
                Priority = priority,
                Category = category,
                TechStack = techStack?.ToList() ?? [],
                ProgressPercent = 50
            },
            Git = new GitInfo
            {
                IsRepository = isRepository,
                IsDirty = isDirty,
                LastCommitAt = lastCommitAt
            },
            GitHub = languages is null
                ? null
                : new GitHubRepositoryCache
                {
                    Languages = languages
                        .Select(language => new GitHubLanguageShare
                        {
                            Name = language.Name,
                            Bytes = language.Bytes
                        })
                        .ToList()
                }
        };
}
