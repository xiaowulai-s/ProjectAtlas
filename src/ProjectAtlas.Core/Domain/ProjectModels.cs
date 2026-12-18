namespace ProjectAtlas.Core.Domain;

public enum ProjectKind
{
    Project = 0,
    Subproject = 1
}

public enum ProjectLifecycleStage
{
    Planning = 0,
    Development = 1,
    Testing = 2,
    Completed = 3,
    Archived = 4
}

public enum ProjectPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Urgent = 3
}

public sealed class ProjectRoot
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public bool IsAvailable { get; set; } = true;
    public DateTimeOffset? LastScannedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ProjectProfile
{
    public Guid ProjectId { get; set; }
    public string AutoDescription { get; set; } = string.Empty;
    public string AutoFunctionDescription { get; set; } = string.Empty;
    public string ManualDescription { get; set; } = string.Empty;
    public string ManualFunctionDescription { get; set; } = string.Empty;
    public int ProgressPercent { get; set; }
    public string ProgressNote { get; set; } = string.Empty;
    public bool ManualProgressOverride { get; set; } = true;
    public string Category { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = [];
    public bool IsFavorite { get; set; }
    public ProjectLifecycleStage LifecycleStage { get; set; } = ProjectLifecycleStage.Planning;
    public ProjectPriority Priority { get; set; } = ProjectPriority.Medium;
    public string Owner { get; set; } = string.Empty;
    public string ProjectUrl { get; set; } = string.Empty;
    public List<string> TechStack { get; set; } = [];
    public List<string> Scripts { get; set; } = [];
    public List<string> EntryPoints { get; set; } = [];
    public List<string> MainDirectories { get; set; } = [];
    public List<string> SourceFiles { get; set; } = [];
    public string? Fingerprint { get; set; }
    public DateTimeOffset? ExtractedAt { get; set; }
    public string? PendingAutoDescription { get; set; }
    public string? PendingAutoFunctionDescription { get; set; }
    public string? PendingFingerprint { get; set; }
    public bool HasPendingAutoSummary =>
        !string.IsNullOrWhiteSpace(PendingFingerprint) &&
        !string.Equals(PendingFingerprint, Fingerprint, StringComparison.Ordinal);

    public string DisplayDescription =>
        string.IsNullOrWhiteSpace(ManualDescription) ? AutoDescription : ManualDescription;

    public string DisplayFunctionDescription =>
        string.IsNullOrWhiteSpace(ManualFunctionDescription)
            ? AutoFunctionDescription
            : ManualFunctionDescription;
}

public sealed class GitInfo
{
    public bool IsRepository { get; set; }
    public string Branch { get; set; } = string.Empty;
    public string LastCommitSha { get; set; } = string.Empty;
    public string LastCommitMessage { get; set; } = string.Empty;
    public DateTimeOffset? LastCommitAt { get; set; }
    public string RemoteUrl { get; set; } = string.Empty;
    public bool IsDirty { get; set; }
    public int AheadCount { get; set; }
    public int BehindCount { get; set; }
    public string UpstreamBranch { get; set; } = string.Empty;
    public bool IsDetachedHead { get; set; }
    public List<GitCommitSummary> RecentCommits { get; set; } = [];
    public int CommitsLast30Days { get; set; }

    public string StatusText
    {
        get
        {
            if (!IsRepository)
            {
                return "Not a Git repository";
            }

            return IsDirty ? "Uncommitted changes" : "Clean working tree";
        }
    }
}

public sealed class GitCommitSummary
{
    public string Sha { get; set; } = string.Empty;
    public string ShortSha { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public DateTimeOffset CommittedAt { get; set; }
}

public sealed class ProjectRecord
{
    public Guid Id { get; set; }
    public Guid RootId { get; set; }
    public Guid? ParentId { get; set; }
    public string RootName { get; set; } = string.Empty;
    public string RootPath { get; set; } = string.Empty;
    public bool RootIsAvailable { get; set; } = true;
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public ProjectKind Kind { get; set; }
    public bool IsManuallyAdded { get; set; }
    public bool IsExcluded { get; set; }
    public bool IsMissing { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public ProjectProfile Profile { get; set; } = new();
    public GitInfo? Git { get; set; }
    public GitHubRepositoryCache? GitHub { get; set; }
    public ProjectProgressSignal? ProgressSignal { get; set; }
    public ProjectAiSummary? AiSummary { get; set; }
    public List<ProjectLink> Links { get; set; } = [];
    public int FolderCount { get; set; }
    public int FileCount { get; set; }
    public bool IsAvailable => RootIsAvailable && !IsMissing;

    public string? ProjectIconPath { get; set; }

    public string RelativePath
    {
        get
        {
            if (string.IsNullOrWhiteSpace(RootPath))
            {
                return Name;
            }

            return System.IO.Path.GetRelativePath(RootPath, Path);
        }
    }
}

public sealed class ProjectProgressSignal
{
    public Guid ProjectId { get; set; }
    public DateTimeOffset? LastCommitAt { get; set; }
    public int CommitsLast30Days { get; set; }
    public int UncommittedChanges { get; set; }
    public int UncommittedFiles { get; set; }
    public int TodoCount { get; set; }
    public int FixmeCount { get; set; }
    public int SuggestedProgress { get; set; }
    public string SignalFingerprint { get; set; } = string.Empty;
    public DateTimeOffset CalculatedAt { get; set; }
}

public enum ProjectLinkType
{
    Related = 0,
    DependsOn = 1,
    SharedLibrary = 2
}

public sealed class ProjectLink
{
    public Guid Id { get; set; }
    public Guid SourceProjectId { get; set; }
    public Guid TargetProjectId { get; set; }
    public ProjectLinkType Type { get; set; }
    public string Note { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ProjectAiSummary
{
    public Guid ProjectId { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string SourceScope { get; set; } = string.Empty;
    public DateTimeOffset GeneratedAt { get; set; }
}

public sealed class ProjectAlert
{
    public string Kind { get; set; } = string.Empty;
    public string ProjectId { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string FilterQuery { get; set; } = string.Empty;
}

public sealed class FolderEntry
{
    public string RelativePath { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDirectory { get; set; }
    public long Size { get; set; }
    public DateTimeOffset? ModifiedAt { get; set; }
    public bool IsIgnored { get; set; }
    public bool IsHidden { get; set; }
    public bool IsReparsePoint { get; set; }
    public int Depth { get; set; }
}

public sealed class IgnoreRule
{
    public Guid Id { get; set; }
    public Guid? RootId { get; set; }
    public string Pattern { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public bool IsBuiltIn { get; set; }
}
