using System.Text.Json;
using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Logging;

namespace ProjectAtlas.Infrastructure.Data;

public sealed class DataDirectoryService : IDataDirectoryService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _bootstrapDirectory;
    private readonly string _bootstrapConfigPath;

    public DataDirectoryService()
        : this(AppPaths.DefaultApplicationDirectory)
    {
    }

    public DataDirectoryService(string bootstrapDirectory)
    {
        _bootstrapDirectory = AppPaths.NormalizePath(bootstrapDirectory);
        _bootstrapConfigPath = Path.Combine(_bootstrapDirectory, "data-location.json");
    }

    public string DefaultDataDirectory => _bootstrapDirectory;

    public string GetActiveDataDirectory()
    {
        var config = ReadConfig();
        if (!string.IsNullOrWhiteSpace(config.ActiveDataDirectory))
        {
            return AppPaths.NormalizePath(config.ActiveDataDirectory);
        }

        return _bootstrapDirectory;
    }

    public string? GetPendingDataDirectory()
    {
        var pending = ReadConfig().PendingDataDirectory;
        return string.IsNullOrWhiteSpace(pending) ? null : AppPaths.NormalizePath(pending);
    }

    public string? GetPendingRestoreBackupPath()
    {
        var pending = ReadConfig().PendingRestoreBackupPath;
        return string.IsNullOrWhiteSpace(pending) ? null : AppPaths.NormalizePath(pending);
    }

    public async Task<DataDirectoryStartupResult> ApplyPendingOperationsAsync(
        CancellationToken cancellationToken = default)
    {
        var config = ReadConfig();
        var active = string.IsNullOrWhiteSpace(config.ActiveDataDirectory)
            ? _bootstrapDirectory
            : AppPaths.NormalizePath(config.ActiveDataDirectory);
        string? notice = null;

        if (!string.IsNullOrWhiteSpace(config.PendingRestoreBackupPath))
        {
            var backupPath = AppPaths.NormalizePath(config.PendingRestoreBackupPath);
            var result = await RestoreFromBackupAsync(active, backupPath, cancellationToken);
            notice = result.Message;
            config.PendingRestoreBackupPath = null;
            WriteConfig(config);
        }

        if (!string.IsNullOrWhiteSpace(config.PendingDataDirectory))
        {
            var target = AppPaths.NormalizePath(config.PendingDataDirectory);
            var result = await SwitchDataDirectoryAsync(
                active,
                target,
                config.PendingUseExistingDatabase,
                cancellationToken);
            if (result.Succeeded)
            {
                active = target;
                config.ActiveDataDirectory = target;
                notice = result.Message;
            }
            else
            {
                notice = result.Message;
            }

            config.PendingDataDirectory = null;
            config.PendingUseExistingDatabase = false;
            WriteConfig(config);
        }

        if (!string.Equals(config.ActiveDataDirectory, active, StringComparison.OrdinalIgnoreCase))
        {
            config.ActiveDataDirectory = active;
            WriteConfig(config);
        }

        AppPaths.Initialize(active);
        AppPaths.EnsureDataDirectory();
        return new DataDirectoryStartupResult
        {
            ActiveDataDirectory = active,
            Notice = notice
        };
    }

    public async Task ScheduleDataDirectoryChangeAsync(
        string targetDirectory,
        bool useExistingDatabase,
        IReadOnlyCollection<string> managedRootPaths,
        CancellationToken cancellationToken = default)
    {
        var target = AppPaths.NormalizePath(targetDirectory);
        if (string.Equals(target, GetActiveDataDirectory(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("目标目录已经是当前数据目录。");
        }

        if (managedRootPaths.Any(rootPath => IsSameOrDescendant(target, rootPath)))
        {
            throw new InvalidOperationException(
                "数据目录不能位于已管理的工程根目录或工程目录内，避免在工程目录写入管理文件。");
        }

        if (!useExistingDatabase && File.Exists(Path.Combine(target, "Data", "projectatlas.db")))
        {
            throw new InvalidOperationException(
                "目标目录已有数据库。请选择“使用现有数据库”，或先选择空目录，系统不会覆盖已有数据库。");
        }

        var config = ReadConfig();
        config.PendingDataDirectory = target;
        config.PendingUseExistingDatabase = useExistingDatabase;
        WriteConfig(config);
        await Task.CompletedTask;
    }

    public async Task ScheduleRestoreAsync(
        string backupPath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = AppPaths.NormalizePath(backupPath);
        var validation = await DatabaseCopyUtility.ValidateDatabaseAsync(fullPath, cancellationToken);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException(validation.Message);
        }

        var config = ReadConfig();
        config.PendingRestoreBackupPath = fullPath;
        WriteConfig(config);
    }

    private async Task<(bool Succeeded, string Message)> RestoreFromBackupAsync(
        string activeDataDirectory,
        string backupPath,
        CancellationToken cancellationToken)
    {
        try
        {
            var validation = await DatabaseCopyUtility.ValidateDatabaseAsync(backupPath, cancellationToken);
            if (!validation.IsValid)
            {
                return (false, validation.Message);
            }

            var databasePath = Path.Combine(activeDataDirectory, "Data", "projectatlas.db");
            if (File.Exists(databasePath))
            {
                var safetyBackup = await CreateSafetyBackupAsync(
                    activeDataDirectory,
                    "before-restore",
                    cancellationToken);
                if (!safetyBackup.Succeeded)
                {
                    return (false, $"恢复前安全备份失败：{safetyBackup.Message}");
                }
            }

            await CopyDatabaseAtomicallyAsync(backupPath, databasePath, cancellationToken);
            return (true, "数据库已从备份恢复。");
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Restoring database backup failed.");
            return (false, $"恢复失败：{exception.Message}");
        }
    }

    private async Task<(bool Succeeded, string Message)> SwitchDataDirectoryAsync(
        string activeDataDirectory,
        string targetDirectory,
        bool useExistingDatabase,
        CancellationToken cancellationToken)
    {
        try
        {
            var sourceDatabase = Path.Combine(activeDataDirectory, "Data", "projectatlas.db");
            var targetDatabase = Path.Combine(targetDirectory, "Data", "projectatlas.db");
            var targetHasDatabase = File.Exists(targetDatabase);
            if (targetHasDatabase && !useExistingDatabase)
            {
                return (false, "目标目录已有数据库，已取消切换且未覆盖任何文件。");
            }

            if (!targetHasDatabase && File.Exists(sourceDatabase))
            {
                var sourceValidation = await DatabaseCopyUtility.ValidateDatabaseAsync(
                    sourceDatabase,
                    cancellationToken);
                if (!sourceValidation.IsValid)
                {
                    return (false, $"当前数据库不可用，已取消切换：{sourceValidation.Message}");
                }
            }

            Directory.CreateDirectory(Path.Combine(targetDirectory, "Data"));
            Directory.CreateDirectory(Path.Combine(targetDirectory, "Backups"));
            Directory.CreateDirectory(Path.Combine(targetDirectory, "Secrets"));
            Directory.CreateDirectory(Path.Combine(targetDirectory, "Logs"));

            if (!targetHasDatabase)
            {
                if (!File.Exists(sourceDatabase))
                {
                    return (false, "当前数据库不存在，无法迁移数据目录。");
                }

                await CopyDatabaseAtomicallyAsync(sourceDatabase, targetDatabase, cancellationToken);
            }
            else
            {
                var validation = await DatabaseCopyUtility.ValidateDatabaseAsync(
                    targetDatabase,
                    cancellationToken);
                if (!validation.IsValid)
                {
                    return (false, $"目标数据库不可用：{validation.Message}");
                }
            }

            CopyDirectoryIfPresent(
                Path.Combine(activeDataDirectory, "Secrets"),
                Path.Combine(targetDirectory, "Secrets"));

            return (true, "数据目录已切换，重启后使用新目录。");
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Switching data directory failed.");
            return (false, $"切换数据目录失败：{exception.Message}");
        }
    }

    private static async Task CopyDatabaseAtomicallyAsync(
        string sourceDatabase,
        string destinationDatabase,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(destinationDatabase)!;
        Directory.CreateDirectory(directory);
        var tempPath = Path.Combine(directory, $".restore-{Guid.NewGuid():N}.tmp");
        try
        {
            await DatabaseCopyUtility.BackupDatabaseAsync(
                sourceDatabase,
                tempPath,
                overwrite: true,
                cancellationToken);
            var validation = await DatabaseCopyUtility.ValidateDatabaseAsync(tempPath, cancellationToken);
            if (!validation.IsValid)
            {
                throw new InvalidOperationException(validation.Message);
            }

            SqliteConnection.ClearAllPools();
            DeleteDatabaseSidecars(destinationDatabase);
            File.Move(tempPath, destinationDatabase, overwrite: true);
        }
        finally
        {
            TryDeleteFile(tempPath);
            TryDeleteFile($"{tempPath}-wal");
            TryDeleteFile($"{tempPath}-shm");
        }
    }

    private static async Task<(bool Succeeded, string Message)> CreateSafetyBackupAsync(
        string dataDirectory,
        string reason,
        CancellationToken cancellationToken)
    {
        var sourceDatabase = Path.Combine(dataDirectory, "Data", "projectatlas.db");
        var backupDirectory = Path.Combine(dataDirectory, "Backups");
        Directory.CreateDirectory(backupDirectory);
        var tempPath = Path.Combine(backupDirectory, $".safety-{Guid.NewGuid():N}.tmp");
        try
        {
            await DatabaseCopyUtility.BackupDatabaseAsync(
                sourceDatabase,
                tempPath,
                overwrite: true,
                cancellationToken);
            var validation = await DatabaseCopyUtility.ValidateDatabaseAsync(tempPath, cancellationToken);
            if (!validation.IsValid)
            {
                return (false, validation.Message);
            }

            var finalPath = Path.Combine(
                backupDirectory,
                $"projectatlas-{DateTimeOffset.Now:yyyyMMdd-HHmmss-fff}-{reason}.db");
            File.Move(tempPath, finalPath, overwrite: false);
            return (true, finalPath);
        }
        catch (Exception exception)
        {
            return (false, exception.Message);
        }
        finally
        {
            TryDeleteFile(tempPath);
        }
    }

    private static void CopyDirectoryIfPresent(string sourceDirectory, string destinationDirectory)
    {
        if (!Directory.Exists(sourceDirectory))
        {
            return;
        }

        Directory.CreateDirectory(destinationDirectory);
        foreach (var file in Directory.EnumerateFiles(sourceDirectory))
        {
            var destination = Path.Combine(destinationDirectory, Path.GetFileName(file));
            if (!File.Exists(destination))
            {
                File.Copy(file, destination, overwrite: false);
            }
        }
    }

    private static void DeleteDatabaseSidecars(string databasePath)
    {
        TryDeleteFile($"{databasePath}-wal");
        TryDeleteFile($"{databasePath}-shm");
    }

    private static bool IsSameOrDescendant(string candidatePath, string parentPath)
    {
        var candidate = AppPaths.NormalizePath(candidatePath);
        var parent = AppPaths.NormalizePath(parentPath);
        if (string.Equals(candidate, parent, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return candidate.StartsWith(
            parent + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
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

    private LocationConfig ReadConfig()
    {
        try
        {
            if (File.Exists(_bootstrapConfigPath))
            {
                var json = File.ReadAllText(_bootstrapConfigPath);
                return JsonSerializer.Deserialize<LocationConfig>(json, JsonOptions) ?? new LocationConfig();
            }
        }
        catch
        {
        }

        return new LocationConfig();
    }

    private void WriteConfig(LocationConfig config)
    {
        Directory.CreateDirectory(_bootstrapDirectory);
        var tempPath = $"{_bootstrapConfigPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, JsonSerializer.Serialize(config, JsonOptions));
            File.Move(tempPath, _bootstrapConfigPath, overwrite: true);
        }
        finally
        {
            TryDeleteFile(tempPath);
        }
    }

    private sealed class LocationConfig
    {
        public string? ActiveDataDirectory { get; set; }
        public string? PendingDataDirectory { get; set; }
        public bool PendingUseExistingDatabase { get; set; }
        public string? PendingRestoreBackupPath { get; set; }
    }
}
