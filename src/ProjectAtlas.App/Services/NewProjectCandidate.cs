namespace ProjectAtlas.App.Services;

public sealed record NewProjectCandidate(
    string Name,
    string Path,
    bool IsSubproject,
    string? ParentPath);
