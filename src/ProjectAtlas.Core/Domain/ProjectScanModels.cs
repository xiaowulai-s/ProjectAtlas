namespace ProjectAtlas.Core.Domain;

public sealed class ExtractedProjectInfo
{
    public string Description { get; set; } = string.Empty;
    public string FunctionDescription { get; set; } = string.Empty;
    public List<string> TechStack { get; set; } = [];
    public List<string> Scripts { get; set; } = [];
    public List<string> EntryPoints { get; set; } = [];
    public List<string> MainDirectories { get; set; } = [];
    public List<string> SourceFiles { get; set; } = [];
    public string Fingerprint { get; set; } = string.Empty;
}

public sealed class ProjectScanResult
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string? ParentPath { get; set; }
    public ProjectKind Kind { get; set; }
    public ExtractedProjectInfo Extraction { get; set; } = new();
    public GitInfo? Git { get; set; }
    public ProjectProgressSignal? ProgressSignal { get; set; }
    public List<FolderEntry> FolderEntries { get; set; } = [];
    public int FolderCount { get; set; }
    public int FileCount { get; set; }
    public bool IsExcluded { get; set; }
    public string ScanSignature { get; set; } = string.Empty;
    public bool IsUnchanged { get; set; }
}

public sealed class RootScanResult
{
    public Guid RootId { get; set; }
    public string RootPath { get; set; } = string.Empty;
    public bool IsAvailable { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset ScannedAt { get; set; } = DateTimeOffset.Now;
    public List<ProjectScanResult> Projects { get; set; } = [];
    public int ReusedProjects { get; set; }
    public int ScannedProjects { get; set; }
}

public sealed class ScanPersistenceResult
{
    public int AddedProjects { get; set; }
    public int UpdatedProjects { get; set; }
    public int MissingProjects { get; set; }
    public int PendingDescriptionUpdates { get; set; }
}

public sealed record ProjectScanProgress(
    string Stage,
    int Processed,
    int Total,
    string? CurrentProject = null);

public sealed class ProjectScanCacheEntry
{
    public Guid ProjectId { get; set; }
    public string Path { get; set; } = string.Empty;
    public string Signature { get; set; } = string.Empty;
}
