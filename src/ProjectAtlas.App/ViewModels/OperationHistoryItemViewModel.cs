using ProjectAtlas.Core.Domain;
using System.IO;

namespace ProjectAtlas.App.ViewModels;

public sealed class OperationHistoryItemViewModel
{
    public OperationHistoryItemViewModel(FileOperationRecord record)
    {
        Record = record;
    }

    public FileOperationRecord Record { get; }

    public string KindLabel => Record.KindLabel;

    public string CreatedAtDisplay => Record.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string ProjectName => Path.GetFileName(Record.SourcePath);

    public string SourcePath => string.IsNullOrWhiteSpace(Record.SourcePath)
        ? Record.DetailsJson
        : Record.SourcePath;

    public string DestinationDisplay => Record.DestinationPath ?? "—";

    public string StatusLabel => Record.UndoneAt is not null
        ? "已撤销"
        : Record.IsUndoable
            ? "可撤销"
            : "不可撤销";

    public bool CanUndo => Record.CanUndo;

    public bool IsMetadataOperation => Record.IsMetadataOperation;
}
