namespace ProjectAtlas.Core.Domain;

public static class ProjectProgressCalculator
{
    public static ProjectProgressSignal BuildSignal(
        Guid projectId,
        string projectPath,
        GitInfo? git,
        int uncommittedChanges,
        int uncommittedFiles,
        int todoCount,
        int fixmeCount,
        DateTimeOffset? now = null)
    {
        var reference = now ?? DateTimeOffset.Now;
        var commitsLast30Days = git?.RecentCommits.Count(commit =>
            commit.CommittedAt >= reference.AddDays(-30)) ?? 0;
        var signal = new ProjectProgressSignal
        {
            ProjectId = projectId,
            LastCommitAt = git?.LastCommitAt,
            CommitsLast30Days = commitsLast30Days,
            UncommittedChanges = uncommittedChanges,
            UncommittedFiles = uncommittedFiles,
            TodoCount = todoCount,
            FixmeCount = fixmeCount,
            CalculatedAt = reference
        };
        signal.SuggestedProgress = CalculateSuggestedProgress(signal);
        signal.SignalFingerprint = string.Join(
            "|",
            git?.LastCommitSha,
            commitsLast30Days,
            uncommittedChanges,
            uncommittedFiles,
            todoCount,
            fixmeCount,
            signal.SuggestedProgress);
        return signal;
    }

    public static int CalculateSuggestedProgress(ProjectProgressSignal signal)
    {
        var progress = 20;
        if (signal.LastCommitAt is not null)
        {
            progress += 20;
        }

        if (signal.CommitsLast30Days > 0)
        {
            progress += 20;
        }

        if (signal.UncommittedChanges > 0)
        {
            progress += Math.Min(15, signal.UncommittedChanges * 3);
        }

        if (signal.TodoCount > 0 || signal.FixmeCount > 0)
        {
            progress -= Math.Min(15, (signal.TodoCount + signal.FixmeCount) * 2);
        }

        return Math.Clamp(progress, 0, 100);
    }
}
