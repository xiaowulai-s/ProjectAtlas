namespace ProjectAtlas.Core.Domain;

public static class ProjectDashboardCalculator
{
    public static ProjectDashboardSnapshot Calculate(
        IEnumerable<ProjectRecord> source,
        DateTimeOffset? now = null)
    {
        var reference = now ?? DateTimeOffset.Now;
        var projects = source
            .Where(project => !project.IsExcluded)
            .ToList();
        var visible = projects
            .Where(project => !project.IsMissing)
            .ToList();

        return new ProjectDashboardSnapshot
        {
            TotalProjects = visible.Count,
            OnlineProjects = projects.Count(project => project.IsAvailable),
            MissingProjects = projects.Count(project => project.IsMissing),
            PendingSummaryProjects = visible.Count(project => project.Profile.HasPendingAutoSummary),
            GitRepositoryProjects = visible.Count(project => project.Git?.IsRepository == true),
            DirtyProjects = visible.Count(project => project.Git?.IsRepository == true && project.Git.IsDirty),
            FavoriteProjects = visible.Count(project => project.Profile.IsFavorite),
            AverageProgress = visible.Count == 0
                ? 0
                : Math.Round(visible.Average(project => project.Profile.ProgressPercent), 1),
            RecentlyActiveProjects = visible.Count(project =>
                project.Git?.IsRepository == true &&
                project.Git.LastCommitAt is { } commitAt &&
                commitAt >= reference.AddDays(-30)),
            StageDistribution = BuildStageDistribution(visible),
            PriorityDistribution = BuildPriorityDistribution(visible),
            CategoryDistribution = BuildCategoryDistribution(visible),
            TechStackDistribution = BuildTechStackDistribution(visible),
            GitHubLanguageDistribution = BuildGitHubLanguageDistribution(visible),
            RootDistribution = BuildRootDistribution(projects),
            MissingItems = projects
                .Where(project => project.IsMissing)
                .OrderBy(project => project.RootName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(project => project.Name, StringComparer.OrdinalIgnoreCase)
                .ToList()
        };
    }

    private static IReadOnlyList<DashboardItem> BuildStageDistribution(
        IReadOnlyList<ProjectRecord> projects)
    {
        var total = projects.Count;
        return Enum.GetValues<ProjectLifecycleStage>()
            .Select(stage =>
            {
                var count = projects.Count(project => project.Profile.LifecycleStage == stage);
                return new DashboardItem
                {
                    Label = GetStageLabel(stage),
                    Count = count,
                    Percentage = Percentage(count, total),
                    FilterValue = stage.ToString()
                };
            })
            .ToList();
    }

    private static IReadOnlyList<DashboardItem> BuildPriorityDistribution(
        IReadOnlyList<ProjectRecord> projects)
    {
        var total = projects.Count;
        return Enum.GetValues<ProjectPriority>()
            .Select(priority =>
            {
                var count = projects.Count(project => project.Profile.Priority == priority);
                return new DashboardItem
                {
                    Label = GetPriorityLabel(priority),
                    Count = count,
                    Percentage = Percentage(count, total),
                    FilterValue = priority.ToString()
                };
            })
            .ToList();
    }

    private static IReadOnlyList<DashboardItem> BuildCategoryDistribution(
        IReadOnlyList<ProjectRecord> projects)
    {
        var total = projects.Count;
        return projects
            .GroupBy(
                project => string.IsNullOrWhiteSpace(project.Profile.Category)
                    ? "未分类"
                    : project.Profile.Category.Trim(),
                StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .Select(group => new DashboardItem
            {
                Label = group.Key,
                Count = group.Count(),
                Percentage = Percentage(group.Count(), total),
                FilterValue = string.Equals(group.Key, "未分类", StringComparison.OrdinalIgnoreCase)
                    ? string.Empty
                    : group.Key
            })
            .ToList();
    }

    private static IReadOnlyList<DashboardItem> BuildTechStackDistribution(
        IReadOnlyList<ProjectRecord> projects)
    {
        var total = projects.Count;
        return projects
            .SelectMany(project => project.Profile.TechStack)
            .Where(stack => !string.IsNullOrWhiteSpace(stack))
            .GroupBy(stack => stack.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .Select(group => new DashboardItem
            {
                Label = group.Key,
                Count = group.Count(),
                Percentage = Percentage(group.Count(), total),
                FilterValue = group.Key
            })
            .ToList();
    }

    private static IReadOnlyList<DashboardItem> BuildGitHubLanguageDistribution(
        IReadOnlyList<ProjectRecord> projects)
    {
        var totals = projects
            .SelectMany(project => project.GitHub?.Languages ?? [])
            .Where(language => language.Bytes > 0)
            .GroupBy(language => language.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(language => language.Bytes),
                StringComparer.OrdinalIgnoreCase);
        var totalBytes = totals.Values.Sum();
        return totals
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .Select(pair => new DashboardItem
            {
                Label = pair.Key,
                Count = (int)Math.Min(int.MaxValue, pair.Value),
                Percentage = Percentage(pair.Value, totalBytes),
                FilterValue = pair.Key
            })
            .ToList();
    }

    private static IReadOnlyList<DashboardItem> BuildRootDistribution(
        IReadOnlyList<ProjectRecord> projects)
    {
        var total = projects.Count;
        return projects
            .GroupBy(project => project.RootName, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new DashboardItem
            {
                Label = group.Key,
                Count = group.Count(),
                Percentage = Percentage(group.Count(), total),
                FilterValue = group.Key,
                Detail = $"在线 {group.Count(project => project.IsAvailable)} · 缺失 {group.Count(project => project.IsMissing)}"
            })
            .ToList();
    }

    private static double Percentage(long count, long total) =>
        total <= 0 ? 0 : Math.Round(count * 100d / total, 1);

    private static string GetStageLabel(ProjectLifecycleStage stage) => stage switch
    {
        ProjectLifecycleStage.Development => "开发",
        ProjectLifecycleStage.Testing => "测试",
        ProjectLifecycleStage.Completed => "完成",
        ProjectLifecycleStage.Archived => "归档",
        _ => "规划"
    };

    private static string GetPriorityLabel(ProjectPriority priority) => priority switch
    {
        ProjectPriority.Low => "低",
        ProjectPriority.High => "高",
        ProjectPriority.Urgent => "紧急",
        _ => "中"
    };
}
