using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Core.Abstractions;

public interface IDatabaseBackupService
{
    Task<BackupPolicy> GetPolicyAsync(
        IProjectRepository repository,
        CancellationToken cancellationToken = default);

    Task SavePolicyAsync(
        IProjectRepository repository,
        BackupPolicy policy,
        CancellationToken cancellationToken = default);

    Task<BackupOperationResult> CreateBackupAsync(
        string reason,
        CancellationToken cancellationToken = default);

    Task<BackupOperationResult> CreateBackupAsync(
        string reason,
        int retentionCount,
        CancellationToken cancellationToken = default);

    Task<BackupOperationResult?> RunAutomaticBackupIfDueAsync(
        IProjectRepository repository,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BackupFileInfo>> ListBackupsAsync(
        CancellationToken cancellationToken = default);

    Task<BackupValidationResult> ValidateBackupAsync(
        string backupPath,
        CancellationToken cancellationToken = default);

    Task<BackupOperationResult> RestoreBackupAsync(
        string backupPath,
        CancellationToken cancellationToken = default);
}
