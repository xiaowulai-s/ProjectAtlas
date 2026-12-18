namespace ProjectAtlas.Core.Domain;

public sealed class DashboardItem
{
    public string Label { get; set; } = string.Empty;
    public int Count { get; set; }
    public double Percentage { get; set; }
    public string FilterValue { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
}

public sealed class ProjectDashboardSnapshot
{
    public int TotalProjects { get; set; }
    public int OnlineProjects { get; set; }
    public int MissingProjects { get; set; }
    public int PendingSummaryProjects { get; set; }
    public int GitRepositoryProjects { get; set; }
    public int DirtyProjects { get; set; }
    public int FavoriteProjects { get; set; }
    public double AverageProgress { get; set; }
    public int RecentlyActiveProjects { get; set; }
    public IReadOnlyList<DashboardItem> StageDistribution { get; set; } = [];
    public IReadOnlyList<DashboardItem> PriorityDistribution { get; set; } = [];
    public IReadOnlyList<DashboardItem> CategoryDistribution { get; set; } = [];
    public IReadOnlyList<DashboardItem> TechStackDistribution { get; set; } = [];
    public IReadOnlyList<DashboardItem> GitHubLanguageDistribution { get; set; } = [];
    public IReadOnlyList<DashboardItem> RootDistribution { get; set; } = [];
    public IReadOnlyList<ProjectRecord> MissingItems { get; set; } = [];
}
