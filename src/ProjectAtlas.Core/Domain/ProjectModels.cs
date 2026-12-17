namespace ProjectAtlas.Core.Domain;

public enum ProjectKind
{
    Project = 0,
    Subproject = 1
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
    public int FolderCount { get; set; }
    public int FileCount { get; set; }
    public bool IsAvailable => RootIsAvailable && !IsMissing;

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
