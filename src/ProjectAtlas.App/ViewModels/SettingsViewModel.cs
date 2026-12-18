using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProjectAtlas.App.Services;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure;
using ProjectAtlas.Infrastructure.Logging;

namespace ProjectAtlas.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IProjectRepository _repository;
    private readonly IDatabaseBackupService _backupService;
    private readonly IDataDirectoryService _dataDirectoryService;
    private readonly IUserDialogService _dialogs;

    public SettingsViewModel(
        IProjectRepository repository,
        IDatabaseBackupService backupService,
        IDataDirectoryService dataDirectoryService,
        IUserDialogService dialogs)
    {
        _repository = repository;
        _backupService = backupService;
        _dataDirectoryService = dataDirectoryService;
        _dialogs = dialogs;
    }

    public event Action? CloseRequested;

    public ObservableCollection<BackupFileInfo> Backups { get; } = [];

    [ObservableProperty]
    private string _currentDataDirectory = string.Empty;

    [ObservableProperty]
    private bool _isAutomaticBackupEnabled = true;

    [ObservableProperty]
    private bool _isAiSummaryEnabled;

    [ObservableProperty]
    private string _startupView = "overview";

    [ObservableProperty]
    private int _backupIntervalHours = BackupPolicy.DefaultIntervalHours;

    [ObservableProperty]
    private int _backupRetentionCount = BackupPolicy.DefaultRetentionCount;

    [ObservableProperty]
    private BackupFileInfo? _selectedBackup;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusText = "备份使用 SQLite 在线备份，不会直接复制正在写入的数据库。";

    public bool HasBackups => Backups.Count > 0;

    public bool HasPendingChanges { get; private set; }

    public string PendingChangesDisplay
    {
        get
        {
            var pendingDirectory = _dataDirectoryService.GetPendingDataDirectory();
            var pendingRestore = _dataDirectoryService.GetPendingRestoreBackupPath();
            if (!string.IsNullOrWhiteSpace(pendingDirectory))
            {
                return $"下次启动将切换到：{pendingDirectory}";
            }

            if (!string.IsNullOrWhiteSpace(pendingRestore))
            {
                return $"下次启动将恢复备份：{pendingRestore}";
            }

            return "当前没有等待在下次启动执行的操作。";
        }
    }

    public async Task InitializeAsync()
    {
        IsBusy = true;
        try
        {
            CurrentDataDirectory = AppPaths.ApplicationDirectory;
            var policy = await _backupService.GetPolicyAsync(_repository);
            IsAiSummaryEnabled = string.Equals(
                await _repository.GetSettingAsync("ai.summary.enabled"),
                "true",
                StringComparison.OrdinalIgnoreCase);
            StartupView = await _repository.GetSettingAsync("workspace.startupView") ?? "overview";
            IsAutomaticBackupEnabled = policy.IsAutomaticEnabled;
            BackupIntervalHours = policy.IntervalHours;
            BackupRetentionCount = policy.RetentionCount;
            await ReloadBackupsAsync();
            HasPendingChanges =
                !string.IsNullOrWhiteSpace(_dataDirectoryService.GetPendingDataDirectory()) ||
                !string.IsNullOrWhiteSpace(_dataDirectoryService.GetPendingRestoreBackupPath());
            OnPropertyChanged(nameof(HasPendingChanges));
            OnPropertyChanged(nameof(PendingChangesDisplay));
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not load settings.");
            _dialogs.ShowError("设置", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveBackupPolicyAsync()
    {
        IsBusy = true;
        try
        {
            await _backupService.SavePolicyAsync(
                _repository,
                new BackupPolicy
                {
                    IsAutomaticEnabled = IsAutomaticBackupEnabled,
                    IntervalHours = Math.Clamp(BackupIntervalHours, 1, 168),
                    RetentionCount = Math.Clamp(BackupRetentionCount, 1, 100)
                });
            BackupIntervalHours = Math.Clamp(BackupIntervalHours, 1, 168);
            BackupRetentionCount = Math.Clamp(BackupRetentionCount, 1, 100);
            StatusText = "备份策略已保存。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not save backup policy.");
            _dialogs.ShowError("备份设置", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveAiSettingsAsync()
    {
        await _repository.SaveSettingAsync(
            "ai.summary.enabled",
            IsAiSummaryEnabled ? "true" : "false");
        StatusText = IsAiSummaryEnabled ? "AI 语义摘要已启用。" : "AI 语义摘要已关闭。";
    }

    [RelayCommand]
    private async Task SaveWorkspaceSettingsAsync()
    {
        await _repository.SaveSettingAsync("workspace.startupView", StartupView);
        StatusText = "工作台启动视图已保存。";
    }

    [RelayCommand]
    private async Task CreateBackupNowAsync()
    {
        IsBusy = true;
        try
        {
            var policy = await _backupService.GetPolicyAsync(_repository);
            var result = await _backupService.CreateBackupAsync("manual", policy.RetentionCount);
            StatusText = result.Message;
            if (!result.Succeeded)
            {
                _dialogs.ShowError("立即备份", result.Message);
            }

            await ReloadBackupsAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not create backup.");
            _dialogs.ShowError("立即备份", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RestoreSelectedBackupAsync()
    {
        if (SelectedBackup is null)
        {
            return;
        }

        if (!_dialogs.Confirm(
                "恢复数据库备份",
                $"确认使用以下备份恢复数据库？\n\n{SelectedBackup.FileName}\n\n" +
                "当前数据库会先创建安全备份，恢复将在下次启动时生效。"))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _backupService.RestoreBackupAsync(SelectedBackup.Path);
            StatusText = result.Message;
            if (!result.Succeeded)
            {
                _dialogs.ShowError("恢复备份", result.Message);
            }

            RefreshPendingState();
            OnPropertyChanged(nameof(PendingChangesDisplay));
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not schedule backup restore.");
            _dialogs.ShowError("恢复备份", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void PickRestoreFile()
    {
        var backupDirectory = Path.Combine(AppPaths.ApplicationDirectory, "Backups");
        var path = _dialogs.PickBackupFile("选择数据库备份", backupDirectory);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var existing = Backups.FirstOrDefault(item =>
            string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            SelectedBackup = existing;
            return;
        }

        var info = new FileInfo(path);
        if (!info.Exists)
        {
            return;
        }

        var backup = new BackupFileInfo
        {
            Path = info.FullName,
            FileName = info.Name,
            SizeBytes = info.Length,
            CreatedAt = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)
        };
        Backups.Insert(0, backup);
        OnPropertyChanged(nameof(HasBackups));
        SelectedBackup = backup;
    }

    [RelayCommand]
    private async Task ChangeDataDirectoryAsync()
    {
        var selected = _dialogs.PickFolder("选择 Project Atlas 数据目录", CurrentDataDirectory);
        if (string.IsNullOrWhiteSpace(selected))
        {
            return;
        }

        var target = AppPaths.NormalizePath(selected);
        if (string.Equals(target, AppPaths.ApplicationDirectory, StringComparison.OrdinalIgnoreCase))
        {
            _dialogs.ShowError("数据目录", "目标目录已经是当前数据目录。");
            return;
        }

        var targetDatabase = Path.Combine(target, "Data", "projectatlas.db");
        var targetHasDatabase = File.Exists(targetDatabase);
        if (targetHasDatabase &&
            !_dialogs.Confirm(
                "使用现有数据目录",
                "目标目录已存在 Project Atlas 数据库。\n\n" +
                "继续将使用该数据库，绝不会覆盖目标数据库。是否继续？"))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var roots = await _repository.GetRootsAsync();
            await _dataDirectoryService.ScheduleDataDirectoryChangeAsync(
                target,
                useExistingDatabase: targetHasDatabase,
                roots.Select(root => root.Path).ToList());
            StatusText = "数据目录切换已安排，重启 Project Atlas 后生效。";
            RefreshPendingState();
            OnPropertyChanged(nameof(PendingChangesDisplay));
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not schedule data directory change.");
            _dialogs.ShowError("数据目录", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Close()
    {
        CloseRequested?.Invoke();
    }

    private async Task ReloadBackupsAsync()
    {
        var selectedPath = SelectedBackup?.Path;
        var backups = await _backupService.ListBackupsAsync();
        Backups.Clear();
        foreach (var backup in backups)
        {
            Backups.Add(backup);
        }

        OnPropertyChanged(nameof(HasBackups));
        SelectedBackup = selectedPath is null
            ? Backups.FirstOrDefault()
            : Backups.FirstOrDefault(item =>
                  string.Equals(item.Path, selectedPath, StringComparison.OrdinalIgnoreCase))
              ?? Backups.FirstOrDefault();
    }

    private void RefreshPendingState()
    {
        HasPendingChanges =
            !string.IsNullOrWhiteSpace(_dataDirectoryService.GetPendingDataDirectory()) ||
            !string.IsNullOrWhiteSpace(_dataDirectoryService.GetPendingRestoreBackupPath());
        OnPropertyChanged(nameof(HasPendingChanges));
    }
}
