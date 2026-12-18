namespace ProjectAtlas.Core.Domain;

public sealed class ProjectBatchUpdate
{
    public IReadOnlyCollection<Guid> ProjectIds { get; init; } = [];
    public bool? IsFavorite { get; init; }
    public ProjectLifecycleStage? LifecycleStage { get; init; }
    public ProjectPriority? Priority { get; init; }
    public bool ReplaceTags { get; init; }
    public IReadOnlyCollection<string> Tags { get; init; } = [];
}

public sealed class BatchMetadataDialogResult
{
    public bool UpdateFavorite { get; set; }
    public bool IsFavorite { get; set; }
    public bool UpdateLifecycleStage { get; set; }
    public ProjectLifecycleStage LifecycleStage { get; set; } = ProjectLifecycleStage.Planning;
    public bool UpdatePriority { get; set; }
    public ProjectPriority Priority { get; set; } = ProjectPriority.Medium;
    public bool ReplaceTags { get; set; }
    public string Tags { get; set; } = string.Empty;
}
