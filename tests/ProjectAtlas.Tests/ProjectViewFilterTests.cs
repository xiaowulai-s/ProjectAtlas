using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Tests;

public sealed class ProjectViewFilterTests
{
    [Fact]
    public void Counts_exclude_missing_projects_from_total_and_pending()
    {
        var projects = new[]
        {
            CreateProject(isMissing: false, pending: true),
            CreateProject(isMissing: false, pending: false),
            CreateProject(isMissing: true, pending: false),
            CreateExcludedProject()
        };

        var counts = ProjectViewFilter.CalculateCounts(projects);

        Assert.Equal(2, counts.Total);
        Assert.Equal(2, counts.Online);
        Assert.Equal(1, counts.Missing);
        Assert.Equal(1, counts.Pending);
    }

    [Fact]
    public void Metric_filter_shows_missing_only_when_requested()
    {
        var visible = CreateProject(isMissing: false, pending: false);
        var missing = CreateProject(isMissing: true, pending: false);
        var pending = CreateProject(isMissing: false, pending: true);

        Assert.False(ProjectViewFilter.MatchesMetric(missing, "all"));
        Assert.True(ProjectViewFilter.MatchesMetric(visible, "all"));
        Assert.True(ProjectViewFilter.MatchesMetric(missing, "missing"));
        Assert.True(ProjectViewFilter.MatchesMetric(visible, "online"));
        Assert.True(ProjectViewFilter.MatchesMetric(pending, "pending"));
        Assert.False(ProjectViewFilter.MatchesMetric(missing, "pending"));
    }

    private static ProjectRecord CreateProject(bool isMissing, bool pending)
    {
        var profile = new ProjectProfile();
        if (pending)
        {
            profile.Fingerprint = "old";
            profile.PendingFingerprint = "new";
        }

        return new ProjectRecord
        {
            IsMissing = isMissing,
            RootIsAvailable = true,
            Profile = profile
        };
    }

    private static ProjectRecord CreateExcludedProject() =>
        new()
        {
            IsExcluded = true,
            RootIsAvailable = true
        };
}
