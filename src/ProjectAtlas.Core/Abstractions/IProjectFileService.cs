namespace ProjectAtlas.Core.Abstractions;

public interface IProjectFileService
{
    Task<string> RenameAsync(
        string sourcePath,
        string newName,
        CancellationToken cancellationToken = default);

    Task<string> MoveAsync(
        string sourcePath,
        string destinationDirectory,
        CancellationToken cancellationToken = default);

    Task DeleteToRecycleBinAsync(
        string sourcePath,
        CancellationToken cancellationToken = default);

    Task RestoreFromRecycleBinAsync(
        string originalPath,
        CancellationToken cancellationToken = default);
}
