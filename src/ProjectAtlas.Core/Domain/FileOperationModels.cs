namespace ProjectAtlas.Core.Domain;

using System.Text.Json;

public enum FileOperationKind
{
    Rename = 0,
    Move = 1,
    Delete = 2,
    ProfileUpdate = 3,
    Cleanup = 4
}

public sealed class FileOperationRecord
{
    public Guid Id { get; set; }
    public FileOperationKind Kind { get; set; }
    public Guid? ProjectId { get; set; }
    public string SourcePath { get; set; } = string.Empty;
    public string? DestinationPath { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UndoneAt { get; set; }
    public bool IsUndoable { get; set; }
    public string DetailsJson { get; set; } = "{}";

    public string KindLabel => Kind switch
    {
        FileOperationKind.Rename => "重命名",
        FileOperationKind.Move => "移动",
        FileOperationKind.Delete => "删除",
        FileOperationKind.ProfileUpdate => "资料修改",
        FileOperationKind.Cleanup => "清理缺失记录",
        _ => "未知"
    };

    public bool IsMetadataOperation =>
        Kind is FileOperationKind.ProfileUpdate or FileOperationKind.Cleanup;

    public bool CanUndo => IsUndoable && UndoneAt is null;
}

public sealed class ProfileOperationSnapshot
{
    public string BeforeJson { get; set; } = string.Empty;
    public string AfterJson { get; set; } = string.Empty;
}

public static class ProjectProfileOperationComparer
{
    public static string BuildEditableSnapshot(ProjectProfile profile) =>
        JsonSerializer.Serialize(new
        {
            ManualDescription = profile.ManualDescription.Trim(),
            ManualFunctionDescription = profile.ManualFunctionDescription.Trim(),
            ProgressPercent = Math.Clamp(profile.ProgressPercent, 0, 100),
            ProgressNote = profile.ProgressNote.Trim(),
            profile.ManualProgressOverride,
            Category = profile.Category.Trim(),
            Tags = profile.Tags
                .Select(tag => tag.Trim())
                .Where(tag => tag.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            profile.IsFavorite,
            profile.LifecycleStage,
            profile.Priority,
            Owner = profile.Owner.Trim(),
            ProjectUrl = profile.ProjectUrl.Trim()
        });

    public static bool Matches(ProjectProfile profile, string snapshotJson)
    {
        var current = BuildEditableSnapshot(profile);
        if (string.Equals(current, snapshotJson, StringComparison.Ordinal))
        {
            return true;
        }

        try
        {
            var expected = JsonSerializer.Deserialize<ProjectProfile>(snapshotJson);
            return expected is not null &&
                   string.Equals(
                       current,
                       BuildEditableSnapshot(expected),
                       StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }
}
