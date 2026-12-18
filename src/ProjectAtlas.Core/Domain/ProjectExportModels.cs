namespace ProjectAtlas.Core.Domain;

public enum ProjectExportFormat
{
    Markdown = 0,
    Csv = 1,
    Json = 2
}

public sealed class ProjectExportOptions
{
    public ProjectExportFormat Format { get; set; } = ProjectExportFormat.Markdown;
    public bool IncludeExcluded { get; set; }
    public bool IncludeMissing { get; set; }
}

public sealed class ProjectExportDialogResult
{
    public ProjectExportFormat Format { get; set; } = ProjectExportFormat.Markdown;
    public bool IncludeExcluded { get; set; }
    public bool IncludeMissing { get; set; }
}
