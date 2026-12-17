using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Core.Abstractions;

public interface IProjectFileOperationCoordinator
{
    Task<FileOperationRecord> RenameProjectAsync(
        ProjectRecord project,
        string newName,
        CancellationToken cancellationToken = default);

    Task<FileOperationRecord> MoveProjectAsync(
        ProjectRecord project,
        string destinationDirectory,
        CancellationToken cancellationToken = default);

    Task<FileOperationRecord> DeleteProjectAsync(
        ProjectRecord project,
        CancellationToken cancellationToken = default);

    Task UndoAsync(
        FileOperationRecord operation,
        CancellationToken cancellationToken = default);
}
