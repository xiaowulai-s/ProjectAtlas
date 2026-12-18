namespace ProjectAtlas.Core.Domain;

public static class ProjectViewFilter
{
    public static bool MatchesMetric(ProjectRecord project, string metric)
    {
        return metric switch
        {
            "missing" => project.IsMissing,
            "online" => !project.IsMissing && project.IsAvailable,
            "pending" => !project.IsMissing && project.Profile.HasPendingAutoSummary,
            _ => !project.IsMissing
        };
    }

    public static (int Total, int Online, int Missing, int Pending) CalculateCounts(
        IEnumerable<ProjectRecord> projects)
    {
        var active = projects.Where(project => !project.IsExcluded).ToList();
        var visible = active.Where(project => !project.IsMissing).ToList();
        return (
            visible.Count,
            active.Count(project => project.IsAvailable),
            active.Count(project => project.IsMissing),
            visible.Count(project => project.Profile.HasPendingAutoSummary));
    }
}
