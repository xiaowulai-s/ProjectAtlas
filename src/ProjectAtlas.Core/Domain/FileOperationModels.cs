namespace ProjectAtlas.Core.Domain;

public enum FileOperationKind
{
    Rename = 0,
    Move = 1,
    Delete = 2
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
        _ => "未知"
    };

    public bool CanUndo => IsUndoable && UndoneAt is null;
}
