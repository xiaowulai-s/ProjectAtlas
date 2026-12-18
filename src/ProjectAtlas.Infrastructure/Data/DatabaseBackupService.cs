using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Logging;

namespace ProjectAtlas.Infrastructure.Data;

public sealed class DatabaseBackupService : IDatabaseBackupService
{
    private readonly string _databasePath;
    private readonly string _backupDirectory;
    private readonly IDataDirectoryService _dataDirectoryService;

    public DatabaseBackupService(
        string databasePath,
        string backupDirectory,
        IDataDirectoryService dataDirectoryService)
    {
        _databasePath = databasePath;
        _backupDirectory = backupDirectory;
        _dataDirectoryService = dataDirectoryService;
    }

    public async Task<BackupPolicy> GetPolicyAsync(
        IProjectRepository repository,
        CancellationToken cancellationToken = default)
    {
        var enabledValue = await repository.GetSettingAsync("backup.autoEnabled", cancellationToken);
        var intervalValue = await repository.GetSettingAsync("backup.intervalHours", cancellationToken);
        var retentionValue = await repository.GetSettingAsync("backup.retentionCount", cancellationToken);

        return new BackupPolicy
        {
            IsAutomaticEnabled = !bool.TryParse(enabledValue, out var enabled) || enabled,
            IntervalHours = int.TryParse(intervalValue, out var interval) && interval is >= 1 and <= 168
                ? interval
                : BackupPolicy.DefaultIntervalHours,
            RetentionCount = int.TryParse(retentionValue, out var retention) && retention is >= 1 and <= 100
                ? retention
                : BackupPolicy.DefaultRetentionCount
        };
    }

    public async Task SavePolicyAsync(
        IProjectRepository repository,
        BackupPolicy policy,
        CancellationToken cancellationToken = default)
    {
        await repository.SaveSettingAsync(
            "backup.autoEnabled",
            policy.IsAutomaticEnabled.ToString(),
            cancellationToken);
        await repository.SaveSettingAsync(
            "backup.intervalHours",
            Math.Clamp(policy.IntervalHours, 1, 168).ToString(),
            cancellationToken);
        await repository.SaveSettingAsync(
            "backup.retentionCount",
            Math.Clamp(policy.RetentionCount, 1, 100).ToString(),
            cancellationToken);
    }

    public async Task<BackupOperationResult> CreateBackupAsync(
        string reason,
        CancellationToken cancellationToken = default)
    {
        return await CreateBackupCoreAsync(reason, BackupPolicy.DefaultRetentionCount, cancellationToken);
    }

    public async Task<BackupOperationResult> CreateBackupAsync(
        string reason,
        int retentionCount,
        CancellationToken cancellationToken = default)
    {
        return await CreateBackupCoreAsync(reason, retentionCount, cancellationToken);
    }

    public async Task<BackupOperationResult?> RunAutomaticBackupIfDueAsync(
        IProjectRepository repository,
        CancellationToken cancellationToken = default)
    {
        var policy = await GetPolicyAsync(repository, cancellationToken);
        if (!policy.IsAutomaticEnabled || !File.Exists(_databasePath))
        {
            return null;
        }

        var lastValue = await repository.GetSettingAsync("backup.lastSuccessUtc", cancellationToken);
        if (DateTimeOffset.TryParse(lastValue, out var lastSuccess) &&
            DateTimeOffset.UtcNow - lastSuccess < TimeSpan.FromHours(policy.IntervalHours))
        {
            return null;
        }

        var result = await CreateBackupCoreAsync("auto", policy.RetentionCount, cancellationToken);
        if (result.Succeeded)
        {
            await repository.SaveSettingAsync(
                "backup.lastSuccessUtc",
                DateTimeOffset.UtcNow.ToString("O"),
                cancellationToken);
        }
        else
        {
            AppLog.Warning($"Automatic database backup failed: {result.Message}");
        }

        return result;
    }

    public async Task<IReadOnlyList<BackupFileInfo>> ListBackupsAsync(
        CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        if (!Directory.Exists(_backupDirectory))
        {
            return [];
        }

        var backups = new DirectoryInfo(_backupDirectory)
            .EnumerateFiles("*.db", SearchOption.TopDirectoryOnly)
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file => new BackupFileInfo
            {
                Path = file.FullName,
                FileName = file.Name,
                SizeBytes = file.Length,
                CreatedAt = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero)
            })
            .ToList();
        return backups;
    }

    public async Task<BackupValidationResult> ValidateBackupAsync(
        string backupPath,
        CancellationToken cancellationToken = default)
    {
        var result = await DatabaseCopyUtility.ValidateDatabaseAsync(backupPath, cancellationToken);
        return result.IsValid
            ? BackupValidationResult.Success(result.SchemaVersion)
            : BackupValidationResult.Failure(result.Message);
    }

    public async Task<BackupOperationResult> RestoreBackupAsync(
        string backupPath,
        CancellationToken cancellationToken = default)
    {
        var validation = await ValidateBackupAsync(backupPath, cancellationToken);
        if (!validation.IsValid)
        {
            return new BackupOperationResult
            {
                Succeeded = false,
                Message = validation.Message,
                Backups = await ListBackupsAsync(cancellationToken)
            };
        }

        await _dataDirectoryService.ScheduleRestoreAsync(backupPath, cancellationToken);
        return new BackupOperationResult
        {
            Succeeded = true,
            BackupPath = backupPath,
            Message = "已安排恢复，重启 Project Atlas 后生效。",
            Backups = await ListBackupsAsync(cancellationToken)
        };
    }

    private async Task<BackupOperationResult> CreateBackupCoreAsync(
        string reason,
        int retentionCount,
        CancellationToken cancellationToken)
    {
        var tempPath = Path.Combine(_backupDirectory, $".backup-{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(_backupDirectory);
            if (File.Exists(_databasePath))
            {
                var sourceValidation = await ValidateBackupAsync(_databasePath, cancellationToken);
                if (!sourceValidation.IsValid)
                {
                    throw new InvalidOperationException(
                        $"当前数据库无法备份：{sourceValidation.Message}");
                }
            }

            await DatabaseCopyUtility.BackupDatabaseAsync(
                _databasePath,
                tempPath,
                overwrite: true,
                cancellationToken);
            var validation = await ValidateBackupAsync(tempPath, cancellationToken);
            if (!validation.IsValid)
            {
                throw new InvalidOperationException(validation.Message);
            }

            var safeReason = new string(reason
                .Where(character => char.IsLetterOrDigit(character) || character is '-' or '_')
                .ToArray());
            if (string.IsNullOrWhiteSpace(safeReason))
            {
                safeReason = "manual";
            }

            var fileName = $"projectatlas-{DateTimeOffset.Now:yyyyMMdd-HHmmss-fff}-{safeReason}.db";
            var finalPath = Path.Combine(_backupDirectory, fileName);
            File.Move(tempPath, finalPath, overwrite: false);
            PruneBackups(retentionCount);

            return new BackupOperationResult
            {
                Succeeded = true,
                BackupPath = finalPath,
                Message = $"备份已创建：{fileName}",
                Backups = await ListBackupsAsync(cancellationToken)
            };
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Database backup failed.");
            TryDeleteFile(tempPath);
            return new BackupOperationResult
            {
                Succeeded = false,
                Message = $"备份失败：{exception.Message}",
                Backups = await ListBackupsAsync(cancellationToken)
            };
        }
    }

    private void PruneBackups(int retentionCount)
    {
        if (!Directory.Exists(_backupDirectory))
        {
            return;
        }

        var keep = Math.Clamp(retentionCount, 1, 100);
        foreach (var file in new DirectoryInfo(_backupDirectory)
                     .EnumerateFiles("projectatlas-*.db", SearchOption.TopDirectoryOnly)
                     .OrderByDescending(file => file.LastWriteTimeUtc)
                     .Skip(keep))
        {
            TryDeleteFile(file.FullName);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }
}
