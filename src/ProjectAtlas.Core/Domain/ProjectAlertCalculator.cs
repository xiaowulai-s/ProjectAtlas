namespace ProjectAtlas.Core.Domain;

public static class ProjectAlertCalculator
{
    public static IReadOnlyList<ProjectAlert> Calculate(
        IEnumerable<ProjectRecord> projects,
        DateTimeOffset? now = null)
    {
        var reference = now ?? DateTimeOffset.Now;
        var result = new List<ProjectAlert>();
        foreach (var project in projects.Where(project => !project.IsExcluded && !project.IsMissing))
        {
            if (project.FirstSeenAt >= reference.AddDays(-7))
            {
                result.Add(new ProjectAlert
                {
                    Kind = "new",
                    ProjectId = project.Id.ToString("N"),
                    ProjectName = project.Name,
                    Message = "近 7 天新增工程",
                    FilterQuery = project.Name
                });
            }

            if (project.Profile.HasPendingAutoSummary)
            {
                result.Add(new ProjectAlert
                {
                    Kind = "summary",
                    ProjectId = project.Id.ToString("N"),
                    ProjectName = project.Name,
                    Message = "自动摘要待确认",
                    FilterQuery = project.Name
                });
            }

            if (!string.IsNullOrWhiteSpace(project.GitHub?.LastError))
            {
                result.Add(new ProjectAlert
                {
                    Kind = "github",
                    ProjectId = project.Id.ToString("N"),
                    ProjectName = project.Name,
                    Message = $"GitHub 同步失败：{project.GitHub.LastError}",
                    FilterQuery = project.Name
                });
            }

            if (project.Git is { IsRepository: true, LastCommitAt: { } lastCommit } &&
                lastCommit < reference.AddDays(-60))
            {
                result.Add(new ProjectAlert
                {
                    Kind = "inactive",
                    ProjectId = project.Id.ToString("N"),
                    ProjectName = project.Name,
                    Message = "超过 60 天没有新提交",
                    FilterQuery = project.Name
                });
            }
        }

        return result
            .OrderBy(alert => alert.Kind)
            .ThenBy(alert => alert.ProjectName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
