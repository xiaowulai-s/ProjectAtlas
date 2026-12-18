using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Core.Abstractions;

public interface IDataDirectoryService
{
    string DefaultDataDirectory { get; }

    string GetActiveDataDirectory();

    string? GetPendingDataDirectory();

    string? GetPendingRestoreBackupPath();

    Task<DataDirectoryStartupResult> ApplyPendingOperationsAsync(
        CancellationToken cancellationToken = default);

    Task ScheduleDataDirectoryChangeAsync(
        string targetDirectory,
        bool useExistingDatabase,
        IReadOnlyCollection<string> managedRootPaths,
        CancellationToken cancellationToken = default);

    Task ScheduleRestoreAsync(
        string backupPath,
        CancellationToken cancellationToken = default);
}
