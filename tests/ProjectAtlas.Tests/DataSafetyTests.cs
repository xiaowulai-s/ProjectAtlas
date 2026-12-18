using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Data;

namespace ProjectAtlas.Tests;

public sealed class DataSafetyTests
{
    [Fact]
    public async Task Backs_up_and_restores_wal_database_with_repository_data()
    {
        using var directory = new TestDirectory();
        var dataRoot = directory.CreateDirectory("data");
        var databasePath = Path.Combine(dataRoot, "Data", "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        await repository.SaveSettingAsync("sample", "value-before-backup");

        var dataDirectoryService = new DataDirectoryService(dataRoot);
        var backupService = new DatabaseBackupService(
            databasePath,
            Path.Combine(dataRoot, "Backups"),
            dataDirectoryService);

        var backup = await backupService.CreateBackupAsync("manual");
        Assert.True(backup.Succeeded, backup.Message);
        Assert.True(File.Exists(backup.BackupPath));

        await repository.SaveSettingAsync("sample", "value-after-backup");
        SqliteConnection.ClearAllPools();

        var restore = await backupService.RestoreBackupAsync(backup.BackupPath!);
        Assert.True(restore.Succeeded, restore.Message);

        var startup = await dataDirectoryService.ApplyPendingOperationsAsync();
        Assert.Contains("恢复", startup.Notice);
        var restoredRepository = new SqliteProjectRepository(databasePath);
        await restoredRepository.InitializeAsync();
        Assert.Equal("value-before-backup", await restoredRepository.GetSettingAsync("sample"));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Backup_policy_persists_defaults_and_validates_inputs()
    {
        using var directory = new TestDirectory();
        var dataRoot = directory.CreateDirectory("data");
        var databasePath = Path.Combine(dataRoot, "Data", "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var dataDirectoryService = new DataDirectoryService(dataRoot);
        var backupService = new DatabaseBackupService(
            databasePath,
            Path.Combine(dataRoot, "Backups"),
            dataDirectoryService);

        var defaults = await backupService.GetPolicyAsync(repository);
        Assert.True(defaults.IsAutomaticEnabled);
        Assert.Equal(BackupPolicy.DefaultIntervalHours, defaults.IntervalHours);
        Assert.Equal(BackupPolicy.DefaultRetentionCount, defaults.RetentionCount);

        await backupService.SavePolicyAsync(
            repository,
            new BackupPolicy
            {
                IsAutomaticEnabled = false,
                IntervalHours = 999,
                RetentionCount = 0
            });
        var saved = await backupService.GetPolicyAsync(repository);
        Assert.False(saved.IsAutomaticEnabled);
        Assert.Equal(168, saved.IntervalHours);
        Assert.Equal(1, saved.RetentionCount);
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Rejects_corrupt_backup_and_future_schema_backup()
    {
        using var directory = new TestDirectory();
        var dataRoot = directory.CreateDirectory("data");
        var databasePath = Path.Combine(dataRoot, "Data", "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var dataDirectoryService = new DataDirectoryService(dataRoot);
        var backupService = new DatabaseBackupService(
            databasePath,
            Path.Combine(dataRoot, "Backups"),
            dataDirectoryService);

        var corruptPath = directory.CreateFile("corrupt.db", "not a sqlite database");
        var corrupt = await backupService.ValidateBackupAsync(corruptPath);
        Assert.False(corrupt.IsValid);

        var futureDatabasePath = Path.Combine(directory.Path, "future.db");
        var futureRepository = new SqliteProjectRepository(futureDatabasePath);
        await futureRepository.InitializeAsync();
        await futureRepository.SaveSettingAsync("unused", "value");
        SqliteConnection.ClearAllPools();
        await using (var connection = new SqliteConnection(
                         new SqliteConnectionStringBuilder
                         {
                             DataSource = futureDatabasePath,
                             Mode = SqliteOpenMode.ReadWrite,
                             Pooling = false
                         }.ToString()))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                "UPDATE app_meta SET value = '999' WHERE key = 'schema_version';";
            await command.ExecuteNonQueryAsync();
        }

        var future = await backupService.ValidateBackupAsync(futureDatabasePath);
        Assert.False(future.IsValid);
        Assert.Contains("高于", future.Message);
    }

    [Fact]
    public async Task Creates_and_prunes_backups_by_retention_count()
    {
        using var directory = new TestDirectory();
        var dataRoot = directory.CreateDirectory("data");
        var databasePath = Path.Combine(dataRoot, "Data", "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var dataDirectoryService = new DataDirectoryService(dataRoot);
        var backupService = new DatabaseBackupService(
            databasePath,
            Path.Combine(dataRoot, "Backups"),
            dataDirectoryService);

        for (var index = 0; index < 3; index++)
        {
            var result = await backupService.CreateBackupAsync($"test-{index}", retentionCount: 2);
            Assert.True(result.Succeeded, result.Message);
            await Task.Delay(5);
        }

        var backups = await backupService.ListBackupsAsync();
        Assert.Equal(2, backups.Count);
        Assert.DoesNotContain(
            backups,
            item => item.FileName.Contains("test-0", StringComparison.Ordinal));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Switches_to_new_data_directory_on_next_startup()
    {
        using var directory = new TestDirectory();
        var source = directory.CreateDirectory("source");
        var target = directory.CreateDirectory("target");
        var sourceDatabase = Path.Combine(source, "Data", "projectatlas.db");
        var repository = new SqliteProjectRepository(sourceDatabase);
        await repository.InitializeAsync();
        await repository.SaveSettingAsync("source-key", "source-value");
        SqliteConnection.ClearAllPools();

        var service = new DataDirectoryService(source);
        await service.ScheduleDataDirectoryChangeAsync(
            target,
            useExistingDatabase: false,
            managedRootPaths: []);

        var startup = await service.ApplyPendingOperationsAsync();
        Assert.Equal(Path.GetFullPath(target), Path.GetFullPath(startup.ActiveDataDirectory));
        Assert.True(File.Exists(Path.Combine(target, "Data", "projectatlas.db")));

        var targetRepository = new SqliteProjectRepository(
            Path.Combine(target, "Data", "projectatlas.db"));
        await targetRepository.InitializeAsync();
        Assert.Equal("source-value", await targetRepository.GetSettingAsync("source-key"));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Does_not_overwrite_existing_database_when_switching()
    {
        using var directory = new TestDirectory();
        var source = directory.CreateDirectory("source");
        var target = directory.CreateDirectory("target");
        var sourceRepository = new SqliteProjectRepository(
            Path.Combine(source, "Data", "projectatlas.db"));
        await sourceRepository.InitializeAsync();
        await sourceRepository.SaveSettingAsync("which", "source");

        var targetRepository = new SqliteProjectRepository(
            Path.Combine(target, "Data", "projectatlas.db"));
        await targetRepository.InitializeAsync();
        await targetRepository.SaveSettingAsync("which", "target");
        SqliteConnection.ClearAllPools();

        var service = new DataDirectoryService(source);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ScheduleDataDirectoryChangeAsync(
                target,
                useExistingDatabase: false,
                managedRootPaths: []));

        var checkRepository = new SqliteProjectRepository(
            Path.Combine(target, "Data", "projectatlas.db"));
        await checkRepository.InitializeAsync();
        Assert.Equal("target", await checkRepository.GetSettingAsync("which"));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Rejects_data_directory_inside_managed_root()
    {
        using var directory = new TestDirectory();
        var dataRoot = directory.CreateDirectory("data");
        var managedRoot = directory.CreateDirectory("managed");
        var target = Path.Combine(managedRoot, "nested-data");
        var databasePath = Path.Combine(dataRoot, "Data", "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        SqliteConnection.ClearAllPools();

        var service = new DataDirectoryService(dataRoot);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ScheduleDataDirectoryChangeAsync(
                target,
                useExistingDatabase: false,
                managedRootPaths: [managedRoot]));
        Assert.Null(service.GetPendingDataDirectory());
    }

    [Fact]
    public async Task Uses_existing_target_database_without_overwriting_it()
    {
        using var directory = new TestDirectory();
        var source = directory.CreateDirectory("source");
        var target = directory.CreateDirectory("target");
        var sourceRepository = new SqliteProjectRepository(
            Path.Combine(source, "Data", "projectatlas.db"));
        await sourceRepository.InitializeAsync();
        await sourceRepository.SaveSettingAsync("which", "source");

        var targetRepository = new SqliteProjectRepository(
            Path.Combine(target, "Data", "projectatlas.db"));
        await targetRepository.InitializeAsync();
        await targetRepository.SaveSettingAsync("which", "target");
        SqliteConnection.ClearAllPools();

        var service = new DataDirectoryService(source);
        await service.ScheduleDataDirectoryChangeAsync(
            target,
            useExistingDatabase: true,
            managedRootPaths: []);
        var startup = await service.ApplyPendingOperationsAsync();

        Assert.Equal(Path.GetFullPath(target), Path.GetFullPath(startup.ActiveDataDirectory));
        var checkRepository = new SqliteProjectRepository(
            Path.Combine(target, "Data", "projectatlas.db"));
        await checkRepository.InitializeAsync();
        Assert.Equal("target", await checkRepository.GetSettingAsync("which"));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Automatic_backup_runs_once_within_interval()
    {
        using var directory = new TestDirectory();
        var dataRoot = directory.CreateDirectory("data");
        var databasePath = Path.Combine(dataRoot, "Data", "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var dataDirectoryService = new DataDirectoryService(dataRoot);
        var backupService = new DatabaseBackupService(
            databasePath,
            Path.Combine(dataRoot, "Backups"),
            dataDirectoryService);

        var first = await backupService.RunAutomaticBackupIfDueAsync(repository);
        Assert.NotNull(first);
        Assert.True(first!.Succeeded, first.Message);

        var second = await backupService.RunAutomaticBackupIfDueAsync(repository);
        Assert.Null(second);
        Assert.Single(await backupService.ListBackupsAsync());
        SqliteConnection.ClearAllPools();
    }
}
