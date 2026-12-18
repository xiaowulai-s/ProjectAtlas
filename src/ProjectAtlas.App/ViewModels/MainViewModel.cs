using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProjectAtlas.App.Services;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Logging;

namespace ProjectAtlas.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly IProjectRepository _repository;
    private readonly IProjectScanner _scanner;
    private readonly IEditorService _editorService;
    private readonly IProjectFileOperationCoordinator _fileCoordinator;
    private readonly IOperationHistoryDialogService _historyDialogService;
    private readonly IIgnoreRulesDialogService _ignoreRulesDialogService;
    private readonly ISettingsDialogService _settingsDialogService;
    private readonly IBatchMetadataDialogService _batchMetadataDialogService;
    private readonly IGitHubService _gitHubService;
    private readonly ISecretStore _secretStore;
    private readonly IUserDialogService _dialogs;
    private readonly IShellService _shell;
    private readonly IDatabaseBackupService _backupService;
    private readonly IProjectIconService _projectIconService;
    private readonly IProjectExportService _projectExportService;
    private readonly IExportDialogService _exportDialogService;
    private readonly Dictionary<Guid, ProjectItemViewModel> _projectItems = [];
    private List<ProjectRoot> _roots = [];
    private List<IgnoreRule> _ignoreRules = [];
    private bool _initialized;
    private bool _suppressFilter;
    private bool _suppressEditTracking;
    private bool _isChangingSelection;
    private bool _isRebuildingProjects;
    private string _editSnapshot = string.Empty;
    private ProjectItemViewModel? _selectedProject;

    public MainViewModel(
        IProjectRepository repository,
        IProjectScanner scanner,
        IEditorService editorService,
        IProjectFileOperationCoordinator fileCoordinator,
        IOperationHistoryDialogService historyDialogService,
        IIgnoreRulesDialogService ignoreRulesDialogService,
        ISettingsDialogService settingsDialogService,
        IBatchMetadataDialogService batchMetadataDialogService,
        IGitHubService gitHubService,
        ISecretStore secretStore,
        IUserDialogService dialogs,
        IShellService shell,
        IDatabaseBackupService backupService,
        IProjectIconService projectIconService,
        IProjectExportService projectExportService,
        IExportDialogService exportDialogService)
    {
        _repository = repository;
        _scanner = scanner;
        _editorService = editorService;
        _fileCoordinator = fileCoordinator;
        _historyDialogService = historyDialogService;
        _ignoreRulesDialogService = ignoreRulesDialogService;
        _settingsDialogService = settingsDialogService;
        _batchMetadataDialogService = batchMetadataDialogService;
        _gitHubService = gitHubService;
        _secretStore = secretStore;
        _dialogs = dialogs;
        _shell = shell;
        _backupService = backupService;
        _projectIconService = projectIconService;
        _projectExportService = projectExportService;
        _exportDialogService = exportDialogService;
    }

    public ObservableCollection<ProjectItemViewModel> Projects { get; } = [];

    public ObservableCollection<ProjectItemViewModel> SelectedProjects { get; } = [];

    public ObservableCollection<ProjectTreeNodeViewModel> ProjectTreeRoots { get; } = [];

    public ObservableCollection<FolderNodeViewModel> FolderTree { get; } = [];

    public ObservableCollection<RootFilterItemViewModel> RootFilters { get; } = [];

    public ObservableCollection<DetectedEditor> Editors { get; } = [];

    [ObservableProperty]
    private ProjectDashboardSnapshot _dashboard = new();

    [ObservableProperty]
    private IReadOnlyList<ProjectAlert> _alerts = [];

    public int AlertCount => Alerts.Count;

    public bool HasAlerts => Alerts.Count > 0;

    public IReadOnlyList<DashboardItem> DashboardStages => Dashboard.StageDistribution;

    public IReadOnlyList<DashboardItem> DashboardPriorities => Dashboard.PriorityDistribution;

    public IReadOnlyList<DashboardItem> DashboardCategories => Dashboard.CategoryDistribution;

    public IReadOnlyList<DashboardItem> DashboardTechStacks => Dashboard.TechStackDistribution;

    public IReadOnlyList<DashboardItem> DashboardLanguages => Dashboard.GitHubLanguageDistribution;

    public IReadOnlyList<DashboardItem> DashboardRoots => Dashboard.RootDistribution;

    public IReadOnlyList<ProjectRecord> DashboardMissingItems => Dashboard.MissingItems;

    public string DashboardAverageProgressDisplay => $"{Dashboard.AverageProgress:0.#}%";

    partial void OnDashboardChanged(ProjectDashboardSnapshot value)
    {
        OnPropertyChanged(nameof(DashboardStages));
        OnPropertyChanged(nameof(DashboardPriorities));
        OnPropertyChanged(nameof(DashboardCategories));
        OnPropertyChanged(nameof(DashboardTechStacks));
        OnPropertyChanged(nameof(DashboardLanguages));
        OnPropertyChanged(nameof(DashboardRoots));
        OnPropertyChanged(nameof(DashboardMissingItems));
        OnPropertyChanged(nameof(DashboardAverageProgressDisplay));
    }

    public IReadOnlyList<ProjectOptionItem> LifecycleStageOptions =>
        ProjectMetadataLabels.LifecycleStages;

    public IReadOnlyList<ProjectOptionItem> PriorityOptions =>
        ProjectMetadataLabels.Priorities;

    public IReadOnlyList<ProjectOptionItem> StageFilterOptions =>
        ProjectMetadataLabels.StageFilters;

    public IReadOnlyList<ProjectOptionItem> PriorityFilterOptions =>
        ProjectMetadataLabels.PriorityFilters;

    public IReadOnlyList<ProjectOptionItem> GitFilterOptions =>
        ProjectMetadataLabels.GitFilters;

    [ObservableProperty]
    private string _searchText = string.Empty;

    public bool IsSearchEmpty => string.IsNullOrWhiteSpace(SearchText);

    [ObservableProperty]
    private bool _isOverviewView = true;

    [ObservableProperty]
    private bool _isDashboardView;

    [ObservableProperty]
    private bool _isCompactDensity;

    public bool IsTreeView
    {
        get => !IsOverviewView && !IsDashboardView;
        set
        {
            if (value)
            {
                IsDashboardView = false;
                IsOverviewView = false;
            }

            OnPropertyChanged();
        }
    }

    public string DensityLabel => IsCompactDensity ? "紧凑" : "舒适";

    [ObservableProperty]
    private double _windowWidth = 1520;

    [ObservableProperty]
    private double _windowHeight = 940;

    partial void OnIsOverviewViewChanged(bool value)
    {
        if (value)
        {
            IsDashboardView = false;
        }

        OnPropertyChanged(nameof(IsTreeView));
    }

    partial void OnIsDashboardViewChanged(bool value)
    {
        if (value)
        {
            IsOverviewView = false;
        }

        OnPropertyChanged(nameof(IsTreeView));
    }

    partial void OnIsCompactDensityChanged(bool value)
    {
        OnPropertyChanged(nameof(DensityLabel));
    }

    [ObservableProperty]
    private bool _isBusy;

    public string ScanStatusLabel => IsBusy ? "后台扫描中…" : string.Empty;

    public bool IsEmptyState => !IsBusy && !HasProjects;

    [ObservableProperty]
    private string _statusText = "就绪";

    [ObservableProperty]
    private string _scanProgressText = string.Empty;

    public ProjectItemViewModel? SelectedProject
    {
        get => _selectedProject;
        set
        {
            if (ReferenceEquals(_selectedProject, value))
            {
                return;
            }

            if (_isRebuildingProjects)
            {
                RefreshSelectedProjectBinding();
                return;
            }

            if (!TryConfirmLeavingProject(value))
            {
                OnPropertyChanged();
                return;
            }

            ApplySelectedProject(value);
        }
    }

    [ObservableProperty]
    private RootFilterItemViewModel? _selectedRootFilter;

    [ObservableProperty]
    private bool _hasProjects;

    [ObservableProperty]
    private bool _hasSelection;

    public int SelectedProjectCount => SelectedProjects.Count;

    public bool HasMultipleSelection => SelectedProjects.Count > 1;

    public bool HasAnySelection => SelectedProjects.Count > 0;

    public string SelectionSummary => SelectedProjects.Count == 0
        ? "选择工程后可执行批量操作"
        : $"已选择 {SelectedProjects.Count} 个工程";

    [ObservableProperty]
    private int _totalProjectCount;

    [ObservableProperty]
    private int _rootCount;

    [ObservableProperty]
    private int _onlineProjectCount;

    [ObservableProperty]
    private int _pendingUpdateCount;

    [ObservableProperty]
    private int _missingProjectCount;

    [ObservableProperty]
    private string _averageProgressDisplay = "0%";

    [ObservableProperty]
    private string _editManualDescription = string.Empty;

    [ObservableProperty]
    private string _editManualFunctionDescription = string.Empty;

    [ObservableProperty]
    private double _editProgress;

    [ObservableProperty]
    private string _editProgressNote = string.Empty;

    [ObservableProperty]
    private bool _editManualProgressOverride = true;

    [ObservableProperty]
    private string _selectedSuggestedProgressDisplay = "—";

    [ObservableProperty]
    private string _selectedProgressSignalSummary = "尚无自动信号";

    [ObservableProperty]
    private string _editCategory = string.Empty;

    [ObservableProperty]
    private string _editTags = string.Empty;

    [ObservableProperty]
    private bool _editIsFavorite;

    [ObservableProperty]
    private ProjectOptionItem _editLifecycleStage = ProjectMetadataLabels.LifecycleStages[0];

    [ObservableProperty]
    private ProjectOptionItem _editPriority = ProjectMetadataLabels.Priorities[1];

    [ObservableProperty]
    private string _editOwner = string.Empty;

    [ObservableProperty]
    private string _editProjectUrl = string.Empty;

    [ObservableProperty]
    private bool _showFavoritesOnly;

    [ObservableProperty]
    private string _activeMetricFilter = "all";

    public bool IsAllMetricFilter => ActiveMetricFilter == "all";

    public bool IsOnlineMetricFilter => ActiveMetricFilter == "online";

    public bool IsMissingMetricFilter => ActiveMetricFilter == "missing";

    public bool IsPendingMetricFilter => ActiveMetricFilter == "pending";

    public bool HasMetricFilter => ActiveMetricFilter != "all";

    public string ActiveMetricFilterLabel => ActiveMetricFilter switch
    {
        "online" => "在线工程",
        "missing" => "路径缺失",
        "pending" => "待确认摘要",
        _ => "全部工程"
    };

    [ObservableProperty]
    private ProjectOptionItem _selectedStageFilter = ProjectMetadataLabels.StageFilters[0];

    [ObservableProperty]
    private ProjectOptionItem _selectedPriorityFilter = ProjectMetadataLabels.PriorityFilters[0];

    [ObservableProperty]
    private ProjectOptionItem _selectedGitFilter = ProjectMetadataLabels.GitFilters[0];

    [ObservableProperty]
    private string _selectedCategoryFilter = string.Empty;

    [ObservableProperty]
    private string _selectedTagFilter = string.Empty;

    public IReadOnlyList<string> CategoryFilterOptions =>
        _projectItems.Values
            .Select(item => item.Category)
            .Where(category => !string.IsNullOrWhiteSpace(category))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(category => category, StringComparer.OrdinalIgnoreCase)
            .Prepend("全部分类")
            .ToList();

    public IReadOnlyList<string> TagFilterOptions =>
        _projectItems.Values
            .SelectMany(item => item.Record.Profile.Tags)
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase)
            .Prepend("全部标签")
            .ToList();

    [ObservableProperty]
    private bool _hasPendingAutoSummary;

    [ObservableProperty]
    private DetectedEditor? _selectedEditor;

    [ObservableProperty]
    private bool _showExcludedProjects;

    [ObservableProperty]
    private FolderNodeViewModel? _selectedFolderNode;

    public bool CanReincludeFolder => SelectedFolderNode?.IsIgnored == true;

    [ObservableProperty]
    private bool _isGitHubSyncing;

    public string SelectedProjectPath => SelectedProject?.Path ?? string.Empty;

    public bool HasUnsavedChanges => SelectedProject is not null &&
        !string.Equals(_editSnapshot, BuildEditSnapshot(), StringComparison.Ordinal);

    private string BuildEditSnapshot() => string.Join(
        "\u001F",
        EditManualDescription,
        EditManualFunctionDescription,
        EditProgress.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
        EditProgressNote,
        EditManualProgressOverride,
        EditCategory,
        EditTags,
        EditIsFavorite,
        EditLifecycleStage?.Value,
        EditPriority?.Value,
        EditOwner,
        EditProjectUrl);

    private sealed record EditValues(
        string ManualDescription,
        string ManualFunctionDescription,
        double Progress,
        string ProgressNote,
        bool ManualProgressOverride,
        string Category,
        string Tags,
        bool IsFavorite,
        ProjectOptionItem LifecycleStage,
        ProjectOptionItem Priority,
        string Owner,
        string ProjectUrl);

    private EditValues CaptureEditValues() =>
        new(
            EditManualDescription,
            EditManualFunctionDescription,
            EditProgress,
            EditProgressNote,
            EditManualProgressOverride,
            EditCategory,
            EditTags,
            EditIsFavorite,
            EditLifecycleStage,
            EditPriority,
            EditOwner,
            EditProjectUrl);

    private void RestoreEditValues(EditValues values)
    {
        _suppressEditTracking = true;
        try
        {
            EditManualDescription = values.ManualDescription;
            EditManualFunctionDescription = values.ManualFunctionDescription;
            EditProgress = values.Progress;
            EditProgressNote = values.ProgressNote;
            EditManualProgressOverride = values.ManualProgressOverride;
            EditCategory = values.Category;
            EditTags = values.Tags;
            EditIsFavorite = values.IsFavorite;
            EditLifecycleStage = values.LifecycleStage;
            EditPriority = values.Priority;
            EditOwner = values.Owner;
            EditProjectUrl = values.ProjectUrl;
        }
        finally
        {
            _suppressEditTracking = false;
        }
    }

    partial void OnEditManualDescriptionChanged(string value) => NotifyEditStateChanged();

    partial void OnEditManualFunctionDescriptionChanged(string value) => NotifyEditStateChanged();

    partial void OnEditProgressChanged(double value) => NotifyEditStateChanged();

    partial void OnEditProgressNoteChanged(string value) => NotifyEditStateChanged();

    partial void OnEditManualProgressOverrideChanged(bool value) => NotifyEditStateChanged();

    partial void OnEditCategoryChanged(string value) => NotifyEditStateChanged();

    partial void OnEditTagsChanged(string value) => NotifyEditStateChanged();

    partial void OnEditIsFavoriteChanged(bool value) => NotifyEditStateChanged();

    partial void OnEditLifecycleStageChanged(ProjectOptionItem value) => NotifyEditStateChanged();

    partial void OnEditPriorityChanged(ProjectOptionItem value) => NotifyEditStateChanged();

    partial void OnEditOwnerChanged(string value) => NotifyEditStateChanged();

    partial void OnEditProjectUrlChanged(string value) => NotifyEditStateChanged();

    private void MarkEditStateClean()
    {
        _editSnapshot = BuildEditSnapshot();
        OnPropertyChanged(nameof(HasUnsavedChanges));
    }

    private void NotifyEditStateChanged()
    {
        if (!_suppressEditTracking)
        {
            OnPropertyChanged(nameof(HasUnsavedChanges));
        }
    }

    private bool TryConfirmLeavingProject(ProjectItemViewModel? next)
    {
        if (_suppressEditTracking ||
            !HasUnsavedChanges ||
            ReferenceEquals(_selectedProject, next))
        {
            return true;
        }

        if (_isChangingSelection)
        {
            return false;
        }

        var current = _selectedProject
                      ?? throw new InvalidOperationException("No project is selected.");
        var choice = _dialogs.ConfirmUnsavedChanges(current.Name);
        if (choice is null)
        {
            RefreshSelectedProjectBinding();
            return false;
        }

        if (choice == UnsavedChangesChoice.Save)
        {
            _ = SaveProfileAndSwitchAsync(current, next);
            return false;
        }

        return true;
    }

    private async Task SaveProfileAndSwitchAsync(
        ProjectItemViewModel current,
        ProjectItemViewModel? next)
    {
        if (_isChangingSelection)
        {
            return;
        }

        _isChangingSelection = true;
        try
        {
            if (!await SaveProfileCoreAsync(current, updateUi: false))
            {
                return;
            }

            _suppressEditTracking = true;
            try
            {
                ApplySelectedProject(next);
            }
            finally
            {
                _suppressEditTracking = false;
            }
        }
        finally
        {
            _isChangingSelection = false;
            RefreshSelectedProjectBinding();
        }
    }

    private void RefreshSelectedProjectBinding()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            OnPropertyChanged(nameof(SelectedProject));
            return;
        }

        dispatcher.BeginInvoke(
            new Action(() => OnPropertyChanged(nameof(SelectedProject))));
    }

    public async Task<bool> ConfirmCanCloseAsync()
    {
        if (!HasUnsavedChanges || _selectedProject is null)
        {
            return true;
        }

        var choice = _dialogs.ConfirmUnsavedChanges(_selectedProject.Name);
        if (choice is null)
        {
            return false;
        }

        if (choice == UnsavedChangesChoice.Discard)
        {
            return true;
        }

        if (!await SaveProfileCoreAsync(_selectedProject, updateUi: true))
        {
            return false;
        }

        return true;
    }

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(IsSearchEmpty));
        ApplyFilter();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmptyState));
        OnPropertyChanged(nameof(ScanStatusLabel));
    }

    partial void OnHasProjectsChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmptyState));
    }

    partial void OnSelectedRootFilterChanged(RootFilterItemViewModel? value)
    {
        ApplyFilter();
    }

    partial void OnShowExcludedProjectsChanged(bool value)
    {
        ApplyFilter();
        UpdateStats();
    }

    partial void OnShowFavoritesOnlyChanged(bool value)
    {
        ApplyFilter();
    }

    partial void OnActiveMetricFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsAllMetricFilter));
        OnPropertyChanged(nameof(IsOnlineMetricFilter));
        OnPropertyChanged(nameof(IsMissingMetricFilter));
        OnPropertyChanged(nameof(IsPendingMetricFilter));
        OnPropertyChanged(nameof(HasMetricFilter));
        OnPropertyChanged(nameof(ActiveMetricFilterLabel));
        ApplyFilter();
    }

    [RelayCommand]
    private void SelectAllMetricFilter() => ActiveMetricFilter = "all";

    [RelayCommand]
    private void SelectOnlineMetricFilter() => ActiveMetricFilter = "online";

    [RelayCommand]
    private void SelectMissingMetricFilter() => ActiveMetricFilter = "missing";

    [RelayCommand]
    private void SelectPendingMetricFilter() => ActiveMetricFilter = "pending";

    [RelayCommand]
    private void ClearMetricFilter() => ActiveMetricFilter = "all";

    [RelayCommand]
    private async Task ClearMissingProjectsAsync()
    {
        var missing = _projectItems.Values
            .Where(item => item.Record.IsMissing)
            .Select(item => item.Id)
            .ToList();
        if (missing.Count == 0)
        {
            StatusText = "没有可清理的缺失记录。";
            return;
        }

        if (!_dialogs.Confirm(
                "清理缺失记录",
                $"将移除 {missing.Count} 条路径已不存在的管理记录，不会删除任何磁盘文件。是否继续？"))
        {
            return;
        }

        try
        {
            var missingSnapshot = missing
                .Select(id => _projectItems.TryGetValue(id, out var item)
                    ? System.Text.Json.JsonSerializer.Serialize(item.Record)
                    : string.Empty)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();
            foreach (var projectId in missing)
            {
                await _repository.RemoveProjectTreeAsync(projectId);
            }

            await _repository.AddFileOperationAsync(new FileOperationRecord
            {
                Id = Guid.NewGuid(),
                Kind = FileOperationKind.Cleanup,
                ProjectId = null,
                SourcePath = string.Join(";", missing.Select(id => id.ToString("N"))),
                CreatedAt = DateTimeOffset.Now,
                IsUndoable = false,
                DetailsJson = System.Text.Json.JsonSerializer.Serialize(missingSnapshot)
            });

            ActiveMetricFilter = "all";
            await LoadDataAsync();
            StatusText = $"已清理 {missing.Count} 条缺失记录。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not clear missing project records.");
            _dialogs.ShowError("清理缺失记录", exception.Message);
        }
    }

    partial void OnSelectedStageFilterChanged(ProjectOptionItem value)
    {
        ApplyFilter();
    }

    partial void OnSelectedPriorityFilterChanged(ProjectOptionItem value)
    {
        ApplyFilter();
    }

    partial void OnSelectedGitFilterChanged(ProjectOptionItem value)
    {
        ApplyFilter();
    }

    partial void OnSelectedCategoryFilterChanged(string value)
    {
        ApplyFilter();
    }

    partial void OnSelectedTagFilterChanged(string value)
    {
        ApplyFilter();
    }

    partial void OnSelectedFolderNodeChanged(FolderNodeViewModel? value)
    {
        OnPropertyChanged(nameof(CanReincludeFolder));
    }

    public void UpdateProjectSelection(IEnumerable<ProjectItemViewModel> items)
    {
        SelectedProjects.Clear();
        foreach (var item in items.DistinctBy(item => item.Id))
        {
            SelectedProjects.Add(item);
        }

        OnPropertyChanged(nameof(SelectedProjectCount));
        OnPropertyChanged(nameof(HasMultipleSelection));
        OnPropertyChanged(nameof(HasAnySelection));
        OnPropertyChanged(nameof(SelectionSummary));
    }

    private void ApplySelectedProject(ProjectItemViewModel? value)
    {
        _selectedProject = value;
        HasSelection = value is not null;
        OnPropertyChanged(nameof(SelectedProject));
        OnPropertyChanged(nameof(SelectedProjectPath));
        OnPropertyChanged(nameof(HasUnsavedChanges));

        if (value is null)
        {
            EditManualDescription = string.Empty;
            EditManualFunctionDescription = string.Empty;
            EditProgress = 0;
            EditProgressNote = string.Empty;
            EditManualProgressOverride = true;
            SelectedSuggestedProgressDisplay = "—";
            SelectedProgressSignalSummary = "尚无自动信号";
            EditCategory = string.Empty;
            EditTags = string.Empty;
            EditIsFavorite = false;
            EditLifecycleStage = ProjectMetadataLabels.LifecycleStages[0];
            EditPriority = ProjectMetadataLabels.Priorities[1];
            EditOwner = string.Empty;
            EditProjectUrl = string.Empty;
            HasPendingAutoSummary = false;
            SelectedFolderNode = null;
            FolderTree.Clear();
            MarkEditStateClean();
            return;
        }

        EditManualDescription = value.Record.Profile.ManualDescription;
        EditManualFunctionDescription = value.Record.Profile.ManualFunctionDescription;
        EditProgress = value.Record.Profile.ProgressPercent;
        EditProgressNote = value.Record.Profile.ProgressNote;
        EditManualProgressOverride = value.Record.Profile.ManualProgressOverride;
        SelectedSuggestedProgressDisplay = value.SuggestedProgressDisplay;
        SelectedProgressSignalSummary = value.ProgressSignalSummary;
        EditCategory = value.Record.Profile.Category;
        EditTags = string.Join(", ", value.Record.Profile.Tags);
        EditIsFavorite = value.Record.Profile.IsFavorite;
        EditLifecycleStage = ProjectMetadataLabels.LifecycleStages
            .FirstOrDefault(option => option.Value == value.Record.Profile.LifecycleStage.ToString())
            ?? ProjectMetadataLabels.LifecycleStages[0];
        EditPriority = ProjectMetadataLabels.Priorities
            .FirstOrDefault(option => option.Value == value.Record.Profile.Priority.ToString())
            ?? ProjectMetadataLabels.Priorities[1];
        EditOwner = value.Record.Profile.Owner;
        EditProjectUrl = value.Record.Profile.ProjectUrl;
        HasPendingAutoSummary = value.HasPendingAutoSummary;
        SelectedFolderNode = null;
        _ = LoadFolderTreeAsync(value.Record.Id);
        MarkEditStateClean();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        IsBusy = true;
        StatusText = "正在加载工作区...";

        try
        {
            await _repository.InitializeAsync(cancellationToken);
            var automaticBackup = await _backupService.RunAutomaticBackupIfDueAsync(
                _repository,
                cancellationToken);
            if (automaticBackup is { Succeeded: false })
            {
                AppLog.Warning($"Automatic backup failed: {automaticBackup.Message}");
                StatusText = automaticBackup.Message;
            }
            _ignoreRules = (await _repository.GetIgnoreRulesAsync(cancellationToken)).ToList();
            await LoadEditorsAsync(cancellationToken);
            await LoadWorkspacePreferencesAsync(cancellationToken);
            await LoadDataAsync(cancellationToken);

            if (_roots.Count > 0)
            {
                IsBusy = false;
                StatusText = "已加载本地缓存，正在后台扫描工程变化…";
                _ = RunStartupBackgroundTasksAsync(cancellationToken);
            }
            else
            {
                StatusText = "添加根目录以开始建立工程索引。";
            }
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Startup failed.");
            StatusText = "启动失败。";
            _dialogs.ShowError("Project Atlas", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RunStartupBackgroundTasksAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ScanAllRootsAsync(cancellationToken, forceFullScan: false);
            await SyncAllGitHubAsync(onlyLanguages: false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Background startup tasks failed.");
            StatusText = "后台扫描失败，已保留当前缓存。";
        }
    }

    [RelayCommand]
    private async Task AddRootAsync()
    {
        var folder = _dialogs.PickFolder("添加工程根目录");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _repository.AddRootAsync(folder, null);
            await LoadDataAsync();
            await ScanAllRootsAsync(forceFullScan: true);
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not add root.");
            StatusText = "无法添加根目录。";
            _dialogs.ShowError("添加工程根目录", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await ScanAllRootsAsync(forceFullScan: true);
        await SyncAllGitHubAsync(onlyLanguages: false);
    }

    [RelayCommand]
    private async Task RemoveRootAsync()
    {
        if (SelectedRootFilter?.RootId is not { } rootId)
        {
            return;
        }

        if (!_dialogs.Confirm(
                "移除根目录",
                $"仅移除“{SelectedRootFilter.Name}”的管理记录和工程资料，不会删除磁盘上的任何文件。是否继续？"))
        {
            return;
        }

        try
        {
            await _repository.RemoveRootAsync(rootId);
            await LoadDataAsync();
            StatusText = "根目录已从管理中移除。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not remove root.");
            StatusText = "无法移除根目录。";
            _dialogs.ShowError("移除根目录", exception.Message);
        }
    }

    [RelayCommand]
    private void ShowOverview()
    {
        IsDashboardView = false;
        IsOverviewView = true;
    }

    [RelayCommand]
    private void ShowTree()
    {
        IsDashboardView = false;
        IsOverviewView = false;
    }

    [RelayCommand]
    private void ShowDashboard()
    {
        IsOverviewView = false;
        IsDashboardView = true;
    }

    [RelayCommand]
    private void DashboardSelectStage(string? stage)
    {
        SelectedStageFilter = ProjectMetadataLabels.StageFilters
            .FirstOrDefault(item => item.Value == stage)
            ?? ProjectMetadataLabels.StageFilters[0];
        ShowOverview();
    }

    [RelayCommand]
    private void DashboardSelectPriority(string? priority)
    {
        SelectedPriorityFilter = ProjectMetadataLabels.PriorityFilters
            .FirstOrDefault(item => item.Value == priority)
            ?? ProjectMetadataLabels.PriorityFilters[0];
        ShowOverview();
    }

    [RelayCommand]
    private void DashboardSearch(string? query)
    {
        SearchText = query ?? string.Empty;
        ShowOverview();
    }

    [RelayCommand]
    private void DashboardShowMissing()
    {
        ActiveMetricFilter = "missing";
        ShowOverview();
    }

    [RelayCommand]
    private void ShowAlerts()
    {
        ActiveMetricFilter = "all";
        ShowOverview();
    }

    [RelayCommand]
    private async Task ToggleDensityAsync()
    {
        IsCompactDensity = !IsCompactDensity;
        await _repository.SaveSettingAsync(
            "workspace.density",
            IsCompactDensity ? "compact" : "comfortable");
    }

    public async Task SaveWindowSizeAsync()
    {
        await _repository.SaveSettingAsync("workspace.windowWidth", WindowWidth.ToString("0"));
        await _repository.SaveSettingAsync("workspace.windowHeight", WindowHeight.ToString("0"));
    }

    [RelayCommand]
    private void OpenAlert(ProjectAlert? alert)
    {
        if (alert is null)
        {
            return;
        }

        SearchText = alert.FilterQuery;
        ShowOverview();
    }

    [RelayCommand]
    private async Task AddProjectLinkAsync()
    {
        if (SelectedProject is null || _projectItems.Count < 2)
        {
            return;
        }

        var targetName = _dialogs.PromptText(
            "添加关联工程",
            "输入目标工程名称（支持部分匹配）。",
            string.Empty);
        if (string.IsNullOrWhiteSpace(targetName))
        {
            return;
        }

        var target = _projectItems.Values
            .FirstOrDefault(item =>
                item.Id != SelectedProject.Id &&
                item.Name.Contains(targetName.Trim(), StringComparison.OrdinalIgnoreCase));
        if (target is null)
        {
            _dialogs.ShowError("关联工程", "未找到匹配的目标工程。");
            return;
        }

        var linkTypeText = _dialogs.PromptText(
            "关联类型",
            "输入：相关 / 依赖 / 共享库",
            "相关");
        if (linkTypeText is null)
        {
            return;
        }

        var linkType = linkTypeText.Trim() switch
        {
            "依赖" => ProjectLinkType.DependsOn,
            "共享库" => ProjectLinkType.SharedLibrary,
            _ => ProjectLinkType.Related
        };
        await _repository.AddProjectLinkAsync(new ProjectLink
        {
            Id = Guid.NewGuid(),
            SourceProjectId = SelectedProject.Id,
            TargetProjectId = target.Id,
            Type = linkType,
            Note = target.Name,
            CreatedAt = DateTimeOffset.Now
        });
        var sourceId = SelectedProject.Id;
        await LoadDataAsync(selectProjectId: sourceId);
        StatusText = $"已关联工程：{target.Name}";
    }

    [RelayCommand]
    private async Task RemoveProjectLinkAsync(ProjectLink? link)
    {
        link ??= SelectedProject?.Links.FirstOrDefault();
        if (link is null)
        {
            return;
        }

        await _repository.RemoveProjectLinkAsync(link.Id);
        var selectedId = SelectedProject?.Id;
        await LoadDataAsync(selectProjectId: selectedId);
        StatusText = "已移除关联工程。";
    }

    [RelayCommand]
    private async Task GenerateAiSummaryAsync()
    {
        if (SelectedProject is null)
        {
            return;
        }

        var enabled = await _repository.GetSettingAsync("ai.summary.enabled");
        if (!string.Equals(enabled, "true", StringComparison.OrdinalIgnoreCase))
        {
            _dialogs.ShowError(
                "AI 语义摘要",
                "AI 语义摘要默认关闭。请先在“数据与备份”设置中明确开启后再使用。");
            return;
        }

        var project = SelectedProject;
        var summary = $"离线摘要：{project.Name}，基于 README/配置/目录结构生成；未发送任何源码到外部服务。";
        await _repository.SaveAiSummaryAsync(new ProjectAiSummary
        {
            ProjectId = project.Id,
            Summary = summary,
            Model = "local-placeholder",
            SourceScope = project.SourceFilesDisplay,
            GeneratedAt = DateTimeOffset.Now
        });
        await LoadDataAsync(selectProjectId: project.Id);
        StatusText = "已生成本地 AI 语义摘要占位结果。";
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (SelectedProject is null)
        {
            return;
        }

        try
        {
            _shell.OpenFolder(SelectedProject.Path);
        }
        catch (Exception exception)
        {
            _dialogs.ShowError("打开目录", exception.Message);
        }
    }

    [RelayCommand]
    private void OpenGitRemote()
    {
        if (SelectedProject is null || !SelectedProject.CanOpenGitRemote)
        {
            return;
        }

        try
        {
            _shell.OpenUrl(SelectedProject.Record.Git!.RemoteUrl);
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not open Git remote.");
            _dialogs.ShowError("打开远程仓库", exception.Message);
        }
    }

    [RelayCommand]
    private void OpenProjectUrl()
    {
        if (SelectedProject is null || !SelectedProject.CanOpenProjectUrl)
        {
            return;
        }

        try
        {
            _shell.OpenUrl(SelectedProject.ProjectUrl);
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not open project URL.");
            _dialogs.ShowError("打开项目链接", exception.Message);
        }
    }

    [RelayCommand]
    private void RevealFolder()
    {
        if (SelectedProject is null)
        {
            return;
        }

        try
        {
            _shell.RevealFolder(SelectedProject.Path);
        }
        catch (Exception exception)
        {
            _dialogs.ShowError("定位目录", exception.Message);
        }
    }

    [RelayCommand]
    private void OpenInEditor()
    {
        if (SelectedProject is null || SelectedEditor is null)
        {
            return;
        }

        try
        {
            _editorService.Open(SelectedProject.Path, SelectedEditor);
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not open editor.");
            _dialogs.ShowError("打开编辑器", exception.Message);
        }
    }

    [RelayCommand]
    private async Task ChooseEditorAsync()
    {
        var executablePath = _dialogs.PickExecutable("选择编辑器可执行文件");
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return;
        }

        try
        {
            var editor = _editorService.CreateCustomEditor(executablePath);
            var existing = Editors.FirstOrDefault(item =>
                string.Equals(
                    item.ExecutablePath,
                    editor.ExecutablePath,
                    StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                Editors.Remove(existing);
            }

            Editors.Add(editor);
            SelectedEditor = editor;
            await _repository.SaveSettingAsync("editor.customPath", editor.ExecutablePath);
            StatusText = "已保存自定义编辑器。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not save custom editor.");
            _dialogs.ShowError("自定义编辑器", exception.Message);
        }
    }

    [RelayCommand]
    private async Task SaveProfileAsync()
    {
        if (_selectedProject is null)
        {
            return;
        }

        await SaveProfileCoreAsync(_selectedProject, updateUi: true);
    }

    private async Task<bool> SaveProfileCoreAsync(
        ProjectItemViewModel project,
        bool updateUi)
    {
        try
        {
            var profile = project.Record.Profile;
            var beforeJson = System.Text.Json.JsonSerializer.Serialize(profile);
            var beforeComparableJson = ProjectProfileOperationComparer.BuildEditableSnapshot(profile);
            profile.ManualDescription = EditManualDescription.Trim();
            profile.ManualFunctionDescription = EditManualFunctionDescription.Trim();
            profile.ProgressPercent = Math.Clamp((int)Math.Round(EditProgress), 0, 100);
            profile.ProgressNote = EditProgressNote.Trim();
            profile.ManualProgressOverride = EditManualProgressOverride;
            profile.Category = EditCategory.Trim();
            profile.Tags = EditTags
                .Split([',', '，', ';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase)
                .ToList();
            profile.IsFavorite = EditIsFavorite;
            profile.LifecycleStage = Enum.TryParse<ProjectLifecycleStage>(
                EditLifecycleStage.Value,
                out var stage)
                ? stage
                : ProjectLifecycleStage.Planning;
            profile.Priority = Enum.TryParse<ProjectPriority>(
                EditPriority.Value,
                out var priority)
                ? priority
                : ProjectPriority.Medium;
            profile.Owner = EditOwner.Trim();
            profile.ProjectUrl = NormalizeProjectUrl(EditProjectUrl);

            var afterComparableJson = ProjectProfileOperationComparer.BuildEditableSnapshot(profile);
            if (string.Equals(beforeComparableJson, afterComparableJson, StringComparison.Ordinal))
            {
                if (updateUi)
                {
                    MarkEditStateClean();
                    StatusText = $"{project.Name} 没有需要保存的资料修改。";
                }

                return true;
            }

            await _repository.SaveProfileAsync(profile);
            await _repository.AddFileOperationAsync(new FileOperationRecord
            {
                Id = Guid.NewGuid(),
                Kind = FileOperationKind.ProfileUpdate,
                ProjectId = project.Id,
                SourcePath = project.Path,
                DestinationPath = null,
                CreatedAt = DateTimeOffset.Now,
                IsUndoable = true,
                DetailsJson = System.Text.Json.JsonSerializer.Serialize(new ProfileOperationSnapshot
                {
                    BeforeJson = beforeJson,
                    AfterJson = System.Text.Json.JsonSerializer.Serialize(profile)
                })
            });
            project.RefreshAll();
            UpdateStats();
            ApplyFilter();
            if (updateUi)
            {
                MarkEditStateClean();
                StatusText = $"已保存 {project.Name}。";
            }

            return true;
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not save project details.");
            if (updateUi)
            {
                StatusText = "无法保存工程资料。";
            }

            _dialogs.ShowError("保存工程资料", exception.Message);
            return false;
        }
    }

    private static string NormalizeProjectUrl(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return trimmed;
        }

        if (trimmed.Contains(' ') ||
            trimmed.Contains('\\') ||
            !trimmed.Contains('.'))
        {
            return trimmed;
        }

        return Uri.TryCreate("https://" + trimmed, UriKind.Absolute, out var prefixed) &&
               (prefixed.Scheme == Uri.UriSchemeHttp || prefixed.Scheme == Uri.UriSchemeHttps)
            ? prefixed.AbsoluteUri
            : trimmed;
    }

    [RelayCommand]
    private async Task ApplySuggestedProgressAsync()
    {
        if (SelectedProject is null || !SelectedProject.HasProgressSignal)
        {
            return;
        }

        var project = SelectedProject;
        var before = System.Text.Json.JsonSerializer.Serialize(project.Record.Profile);
        project.Record.Profile.ProgressPercent = project.SuggestedProgress;
        project.Record.Profile.ManualProgressOverride = true;
        EditProgress = project.SuggestedProgress;
        EditManualProgressOverride = true;
        await _repository.SaveProfileAsync(project.Record.Profile);
        await _repository.AddFileOperationAsync(new FileOperationRecord
        {
            Id = Guid.NewGuid(),
            Kind = FileOperationKind.ProfileUpdate,
            ProjectId = project.Id,
            SourcePath = project.Path,
            CreatedAt = DateTimeOffset.Now,
            IsUndoable = true,
            DetailsJson = System.Text.Json.JsonSerializer.Serialize(new ProfileOperationSnapshot
            {
                BeforeJson = before,
                AfterJson = System.Text.Json.JsonSerializer.Serialize(project.Record.Profile)
            })
        });
        project.RefreshAll();
        UpdateStats();
        ApplyFilter();
        MarkEditStateClean();
        StatusText = $"已采用自动建议进度：{project.SuggestedProgress}%。";
    }

    [RelayCommand]
    private async Task ApplyAutoSummaryAsync()
    {
        if (SelectedProject is null || !SelectedProject.HasPendingAutoSummary)
        {
            return;
        }

        try
        {
            var selectedId = SelectedProject.Id;
            await _repository.ApplyPendingAutoSummaryAsync(selectedId);
            await LoadDataAsync(selectProjectId: selectedId);
            StatusText = "自动摘要已更新。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not update auto summary.");
            StatusText = "无法更新自动摘要。";
            _dialogs.ShowError("更新自动摘要", exception.Message);
        }
    }

    public void SelectProjectFromTree(ProjectTreeNodeViewModel? node)
    {
        if (node?.Project is not null)
        {
            SelectedProject = node.Project;
        }
    }

    public void SelectFolderFromTree(FolderNodeViewModel? node)
    {
        SelectedFolderNode = node;
    }

    [RelayCommand]
    private async Task ToggleProjectExcludedAsync()
    {
        if (SelectedProject is null)
        {
            return;
        }

        try
        {
            var projectId = SelectedProject.Id;
            var newValue = !SelectedProject.Record.IsExcluded;
            await _repository.SetProjectExcludedAsync(projectId, newValue);
            await LoadDataAsync(selectProjectId: newValue && !ShowExcludedProjects ? null : projectId);
            StatusText = newValue ? "工程已排除。" : "工程已恢复。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not change project exclusion.");
            _dialogs.ShowError("工程排除设置", exception.Message);
        }
    }

    [RelayCommand]
    private async Task ExcludeSelectedAsync()
    {
        var ids = SelectedProjects.Select(item => item.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        if (!_dialogs.Confirm(
                "批量排除",
                $"确认从索引中排除 {ids.Count} 个选中工程？工程资料会保留，可稍后恢复。"))
        {
            return;
        }

        try
        {
            await _repository.SetProjectsExcludedAsync(ids, true);
            await LoadDataAsync();
            StatusText = $"已排除 {ids.Count} 个工程。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not exclude selected projects.");
            _dialogs.ShowError("批量排除", exception.Message);
        }
    }

    [RelayCommand]
    private async Task RestoreSelectedAsync()
    {
        var ids = SelectedProjects.Select(item => item.Id).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        try
        {
            await _repository.SetProjectsExcludedAsync(ids, false);
            await LoadDataAsync();
            StatusText = $"已恢复 {ids.Count} 个工程。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not restore selected projects.");
            _dialogs.ShowError("批量恢复", exception.Message);
        }
    }

    [RelayCommand]
    private async Task EditSelectedMetadataAsync()
    {
        if (SelectedProjects.Count == 0)
        {
            return;
        }

        var result = _batchMetadataDialogService.ShowDialog(SelectedProjects.Count);
        if (result is null)
        {
            return;
        }

        try
        {
            var tags = result.Tags
                .Split([',', '，', ';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            await _repository.UpdateProjectMetadataBatchAsync(new ProjectBatchUpdate
            {
                ProjectIds = SelectedProjects.Select(item => item.Id).ToList(),
                IsFavorite = result.UpdateFavorite ? result.IsFavorite : null,
                LifecycleStage = result.UpdateLifecycleStage ? result.LifecycleStage : null,
                Priority = result.UpdatePriority ? result.Priority : null,
                ReplaceTags = result.ReplaceTags,
                Tags = tags
            });
            await LoadDataAsync();
            StatusText = "已更新选中工程的属性。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not update selected project metadata.");
            _dialogs.ShowError("批量编辑属性", exception.Message);
        }
    }

    [RelayCommand]
    private async Task RefreshSelectedAsync()
    {
        if (SelectedProjects.Count == 0)
        {
            return;
        }

        var rootIds = SelectedProjects
            .Select(item => item.Record.RootId)
            .Distinct()
            .ToList();
        var roots = _roots.Where(root => rootIds.Contains(root.Id)).ToList();
        if (roots.Count == 0)
        {
            return;
        }

        var selectedCount = SelectedProjects.Count;
        IsBusy = true;
        try
        {
            _ignoreRules = (await _repository.GetIgnoreRulesAsync()).ToList();
            foreach (var root in roots)
            {
                StatusText = $"正在刷新 {root.Name}...";
                var progress = new Progress<ProjectScanProgress>(item =>
                {
                    ScanProgressText = string.IsNullOrWhiteSpace(item.CurrentProject)
                        ? $"{root.Name}: {item.Stage}"
                        : $"{root.Name}: {item.Processed}/{item.Total} · {item.CurrentProject}";
                });
                var scanResult = await _scanner.ScanRootAsync(root, _ignoreRules, progress);
                await _repository.SaveScanAsync(scanResult);
            }

            await LoadDataAsync();
            StatusText = $"已刷新 {roots.Count} 个根目录（覆盖选中的 {selectedCount} 个工程）。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not refresh selected projects.");
            _dialogs.ShowError("批量刷新", exception.Message);
        }
        finally
        {
            IsBusy = false;
            ScanProgressText = string.Empty;
        }
    }

    [RelayCommand]
    private void ClearProjectSelection()
    {
        SelectedProjects.Clear();
        OnPropertyChanged(nameof(SelectedProjectCount));
        OnPropertyChanged(nameof(HasMultipleSelection));
        OnPropertyChanged(nameof(HasAnySelection));
        OnPropertyChanged(nameof(SelectionSummary));
    }

    [RelayCommand]
    private async Task RenameProjectAsync()
    {
        if (SelectedProject is null)
        {
            return;
        }

        var project = SelectedProject.Record;
        var newName = _dialogs.PromptText(
            "重命名工程",
            "请输入新的文件夹名称。",
            project.Name);
        if (string.IsNullOrWhiteSpace(newName) ||
            string.Equals(newName, project.Name, StringComparison.Ordinal))
        {
            return;
        }

        var parentPath = Path.GetDirectoryName(project.Path) ?? project.RootPath;
        if (!_dialogs.Confirm(
                "确认重命名",
                $"原路径：{project.Path}\n新路径：{Path.Combine(parentPath, newName)}\n\n是否继续？"))
        {
            return;
        }

        try
        {
            await _fileCoordinator.RenameProjectAsync(project, newName);
            await LoadDataAsync(selectProjectId: project.Id);
            StatusText = $"已重命名工程：{newName}";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not rename project.");
            StatusText = "重命名失败。";
            _dialogs.ShowError("重命名工程", exception.Message);
        }
    }

    [RelayCommand]
    private async Task MoveProjectAsync()
    {
        if (SelectedProject is null)
        {
            return;
        }

        var project = SelectedProject.Record;
        var initialDirectory = Path.GetDirectoryName(project.Path) ?? project.RootPath;
        var destination = _dialogs.PickFolder("选择工程移动目标目录", initialDirectory);
        if (string.IsNullOrWhiteSpace(destination))
        {
            return;
        }

        var destinationRoot = _roots
            .Where(root => IsSameOrDescendant(root.Path, destination))
            .OrderByDescending(root => root.Path.Length)
            .FirstOrDefault();
        if (destinationRoot is null)
        {
            _dialogs.ShowError(
                "移动工程",
                "目标目录必须位于某个已管理的根目录内。");
            return;
        }

        var destinationPath = Path.Combine(destination, project.Name);
        if (!_dialogs.Confirm(
                "确认移动",
                $"原路径：{project.Path}\n新路径：{destinationPath}\n\n是否继续？"))
        {
            return;
        }

        try
        {
            await _fileCoordinator.MoveProjectAsync(project, destination);
            await LoadDataAsync(selectProjectId: project.Id);
            StatusText = $"已移动工程：{destinationPath}";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not move project.");
            StatusText = "移动失败。";
            _dialogs.ShowError("移动工程", exception.Message);
        }
    }

    [RelayCommand]
    private async Task DeleteProjectAsync()
    {
        if (SelectedProject is null)
        {
            return;
        }

        var project = SelectedProject.Record;
        var mode = _dialogs.ChooseDeleteMode(project.Name, project.Path);
        if (mode is null)
        {
            return;
        }

        var confirmationMessage = mode == DeleteProjectMode.RecycleBin
            ? $"该操作会把以下工程移入 Windows 回收站：\n\n{project.Path}\n\n之后可从操作历史中撤销。是否继续？"
            : $"该操作仅删除 Project Atlas 中的管理记录，磁盘文件不会改变：\n\n{project.Path}\n\n是否继续？";
        if (!_dialogs.Confirm("二次确认", confirmationMessage))
        {
            return;
        }

        try
        {
            if (mode == DeleteProjectMode.RecycleBin)
            {
                await _fileCoordinator.DeleteProjectAsync(project);
                StatusText = $"已将工程移入回收站：{project.Name}";
            }
            else
            {
                await _repository.RemoveProjectTreeAsync(project.Id);
                StatusText = $"已移除管理记录：{project.Name}";
            }

            await LoadDataAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not delete project.");
            StatusText = "删除工程失败。";
            _dialogs.ShowError("删除工程", exception.Message);
        }
    }

    [RelayCommand]
    private async Task OpenOperationHistoryAsync()
    {
        _historyDialogService.ShowDialog();
        await LoadDataAsync();
        StatusText = "操作历史已刷新。";
    }

    [RelayCommand]
    private async Task OpenIgnoreRulesAsync()
    {
        _ignoreRulesDialogService.ShowDialog();
        _ignoreRules = (await _repository.GetIgnoreRulesAsync()).ToList();
        await ScanAllRootsAsync(forceFullScan: true);
    }

    [RelayCommand]
    private void OpenSettings()
    {
        _settingsDialogService.ShowDialog();
    }

    [RelayCommand]
    private void ExportProjects()
    {
        var options = _exportDialogService.ShowDialog();
        if (options is null)
        {
            return;
        }

        var extension = options.Format switch
        {
            ProjectExportFormat.Csv => ".csv",
            ProjectExportFormat.Json => ".json",
            _ => ".md"
        };
        var filter = options.Format switch
        {
            ProjectExportFormat.Csv => "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
            ProjectExportFormat.Json => "JSON files (*.json)|*.json|All files (*.*)|*.*",
            _ => "Markdown files (*.md)|*.md|All files (*.*)|*.*"
        };
        var path = _dialogs.PickSaveFile(
            "导出工程清单",
            filter,
            $"ProjectAtlas-projects-{DateTime.Now:yyyyMMdd}{extension}");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var source = Projects.Count > 0 ? Projects.Select(item => item.Record).ToList() : _projectItems.Values.Select(item => item.Record).ToList();
            var content = _projectExportService.Export(
                source,
                new ProjectExportOptions
                {
                    Format = options.Format,
                    IncludeExcluded = options.IncludeExcluded,
                    IncludeMissing = options.IncludeMissing
                });
            _projectExportService.WriteFile(path, content);
            StatusText = $"工程清单已导出：{path}";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not export project list.");
            _dialogs.ShowError("导出工程清单", exception.Message);
        }
    }

    [RelayCommand]
    private async Task ReincludeFolderAsync()
    {
        if (SelectedProject is null ||
            SelectedFolderNode is not { IsIgnored: true } folder)
        {
            return;
        }

        var project = SelectedProject.Record;
        var projectRelative = Path
            .GetRelativePath(project.RootPath, project.Path)
            .Replace('\\', '/')
            .Trim('/');
        var folderRelative = folder.RelativePath
            .Replace('\\', '/')
            .Trim('/');
        var rootRelative = string.IsNullOrWhiteSpace(projectRelative)
            ? folderRelative
            : $"{projectRelative}/{folderRelative}";

        try
        {
            await _repository.AddIgnoreRuleAsync($"!{rootRelative}", project.RootId);
            _ignoreRules = (await _repository.GetIgnoreRulesAsync()).ToList();
            await ScanAllRootsAsync(forceFullScan: true);
            StatusText = $"已包含目录：{folderRelative}";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not include ignored folder.");
            StatusText = "包含目录失败。";
            _dialogs.ShowError("包含忽略目录", exception.Message);
        }
    }

    private async Task LoadDataAsync(
        CancellationToken cancellationToken = default,
        Guid? selectProjectId = null,
        bool preserveCurrentEdit = false)
    {
        var previousRootId = SelectedRootFilter?.RootId;
        var activeProject = _selectedProject;
        var previousProjectId = selectProjectId ?? activeProject?.Id;
        var previousSelectedIds = SelectedProjects.Select(item => item.Id).ToHashSet();
        var preserveUnsavedEdit = activeProject is not null &&
                                  HasUnsavedChanges &&
                                  (selectProjectId is null || preserveCurrentEdit);
        var editSnapshot = preserveUnsavedEdit ? BuildEditSnapshot() : null;
        var editValues = preserveUnsavedEdit ? CaptureEditValues() : null;
        var roots = await _repository.GetRootsAsync(cancellationToken);
        var projects = await _repository.GetProjectsAsync(cancellationToken);

        _roots = roots.ToList();
        _projectItems.Clear();
        var loadedItems = new List<ProjectItemViewModel>();
        foreach (var project in projects)
        {
            var item = new ProjectItemViewModel(project)
            {
                IconSource = _projectIconService.DefaultIcon
            };
            _projectItems[project.Id] = item;
            loadedItems.Add(item);
        }
        _ = LoadProjectIconsAsync(loadedItems);
        OnPropertyChanged(nameof(CategoryFilterOptions));
        OnPropertyChanged(nameof(TagFilterOptions));

        SelectedProjects.Clear();
        foreach (var selectedId in previousSelectedIds)
        {
            if (_projectItems.TryGetValue(selectedId, out var selectedItem))
            {
                SelectedProjects.Add(selectedItem);
            }
        }
        OnPropertyChanged(nameof(SelectedProjectCount));
        OnPropertyChanged(nameof(HasMultipleSelection));
        OnPropertyChanged(nameof(HasAnySelection));
        OnPropertyChanged(nameof(SelectionSummary));

        _suppressFilter = true;
        RootFilters.Clear();
        RootFilters.Add(new RootFilterItemViewModel(
            null,
            "全部工程",
            string.Empty,
            "全部根目录",
            true,
            projects.Count(project => !project.IsExcluded && !project.IsMissing)));

        foreach (var root in _roots)
        {
            var rootProjects = projects.Count(project =>
                project.RootId == root.Id && !project.IsExcluded && !project.IsMissing);
            RootFilters.Add(new RootFilterItemViewModel(
                root.Id,
                root.Name,
                root.Path,
                root.IsAvailable ? "在线" : "离线",
                root.IsAvailable,
                rootProjects));
        }

        SelectedRootFilter = RootFilters.FirstOrDefault(item => item.RootId == previousRootId)
                             ?? RootFilters.FirstOrDefault();
        _suppressFilter = false;

        UpdateStats();
        ApplyFilter();

        if (previousProjectId is { } projectId &&
            _projectItems.TryGetValue(projectId, out var projectItem))
        {
            _suppressEditTracking = true;
            try
            {
                SelectedProject = projectItem;
            }
            finally
            {
                _suppressEditTracking = false;
            }

            if (preserveUnsavedEdit && editValues is not null)
            {
                RestoreEditValues(editValues);
                _editSnapshot = editSnapshot ?? string.Empty;
                OnPropertyChanged(nameof(HasUnsavedChanges));
            }
        }
        else
        {
            _suppressEditTracking = true;
            try
            {
                SelectedProject = null;
            }
            finally
            {
                _suppressEditTracking = false;
            }
        }

        if (SelectedProject is null && SelectedProjects.Count > 0)
        {
            _suppressEditTracking = true;
            try
            {
                SelectedProject = SelectedProjects[0];
            }
            finally
            {
                _suppressEditTracking = false;
            }
        }

        if (previousProjectId is { } visibleProjectId &&
            SelectedProject?.Id != visibleProjectId &&
            _projectItems.TryGetValue(visibleProjectId, out var visibleProject) &&
            Projects.Any(item => item.Id == visibleProjectId))
        {
            _suppressEditTracking = true;
            try
            {
                SelectedProject = visibleProject;
            }
            finally
            {
                _suppressEditTracking = false;
            }
        }
    }

    private void ApplyFilter()
    {
        if (_suppressFilter)
        {
            return;
        }

        var query = SearchText.Trim();
        var rootId = SelectedRootFilter?.RootId;
        var filtered = _projectItems.Values
            .Where(item => rootId is null || item.Record.RootId == rootId)
            .Where(item => ShowExcludedProjects || !item.Record.IsExcluded)
            .Where(item => MatchesMetricFilter(item))
            .Where(item => !ShowFavoritesOnly || item.IsFavorite)
            .Where(item => MatchesStageFilter(item))
            .Where(item => MatchesPriorityFilter(item))
            .Where(item => MatchesGitFilter(item))
            .Where(item => MatchesCategoryFilter(item))
            .Where(item => MatchesTagFilter(item))
            .Where(item => MatchesSearch(item, query))
            .OrderBy(item => item.RootName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Record.Kind)
            .ThenBy(item => item.Breadcrumb, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _isRebuildingProjects = true;
        try
        {
            Projects.Clear();
            foreach (var item in filtered)
            {
                Projects.Add(item);
            }
        }
        finally
        {
            _isRebuildingProjects = false;
        }

        var filteredIds = filtered.Select(item => item.Id).ToHashSet();
        for (var index = SelectedProjects.Count - 1; index >= 0; index--)
        {
            if (!filteredIds.Contains(SelectedProjects[index].Id))
            {
                SelectedProjects.RemoveAt(index);
            }
        }
        OnPropertyChanged(nameof(SelectedProjectCount));
        OnPropertyChanged(nameof(HasMultipleSelection));
        OnPropertyChanged(nameof(HasAnySelection));
        OnPropertyChanged(nameof(SelectionSummary));

        HasProjects = filtered.Count > 0;
        if (SelectedProject is not null &&
            !filtered.Any(item => item.Id == SelectedProject.Id) &&
            !HasUnsavedChanges)
        {
            _suppressEditTracking = true;
            try
            {
                SelectedProject = null;
            }
            finally
            {
                _suppressEditTracking = false;
            }
        }

        RebuildTree(filtered);
        StatusText = filtered.Count == 0
            ? "当前筛选条件下没有工程。"
            : $"显示 {filtered.Count} / {_projectItems.Count} 个工程。";
    }

    private async Task LoadProjectIconsAsync(
        IReadOnlyList<ProjectItemViewModel> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        var results = await Task.Run(() => items
            .Select(item => (
                Item: item,
                Icon: _projectIconService.GetProjectIcon(item.Path)))
            .ToList());
        foreach (var (item, icon) in results)
        {
            if (_projectItems.TryGetValue(item.Id, out var current) &&
                ReferenceEquals(current, item))
            {
                item.IconSource = icon;
            }
        }
    }

    private static bool MatchesSearch(ProjectItemViewModel item, string query)
    {
        if (query.Length == 0)
        {
            return true;
        }

        return item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               item.Path.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               item.TechStackDisplay.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               item.Description.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               item.FunctionDescription.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               item.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               item.TagsDisplay.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               item.Owner.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               item.ProjectUrl.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private bool MatchesStageFilter(ProjectItemViewModel item) =>
        string.IsNullOrWhiteSpace(SelectedStageFilter.Value) ||
        string.Equals(
            item.LifecycleStage.ToString(),
            SelectedStageFilter.Value,
            StringComparison.OrdinalIgnoreCase);

    private bool MatchesPriorityFilter(ProjectItemViewModel item) =>
        string.IsNullOrWhiteSpace(SelectedPriorityFilter.Value) ||
        string.Equals(
            item.Priority.ToString(),
            SelectedPriorityFilter.Value,
            StringComparison.OrdinalIgnoreCase);

    private bool MatchesGitFilter(ProjectItemViewModel item)
    {
        return SelectedGitFilter.Value switch
        {
            "repository" => item.Record.Git?.IsRepository == true,
            "dirty" => item.Record.Git is { IsRepository: true, IsDirty: true },
            "not-repository" => item.Record.Git?.IsRepository != true,
            _ => true
        };
    }

    private bool MatchesCategoryFilter(ProjectItemViewModel item) =>
        string.IsNullOrWhiteSpace(SelectedCategoryFilter) ||
        SelectedCategoryFilter == "全部分类" ||
        string.Equals(item.Category, SelectedCategoryFilter, StringComparison.OrdinalIgnoreCase);

    private bool MatchesTagFilter(ProjectItemViewModel item) =>
        string.IsNullOrWhiteSpace(SelectedTagFilter) ||
        SelectedTagFilter == "全部标签" ||
        item.Record.Profile.Tags.Contains(SelectedTagFilter, StringComparer.OrdinalIgnoreCase);

    private bool MatchesMetricFilter(ProjectItemViewModel item) => ActiveMetricFilter switch
    {
        _ => ProjectViewFilter.MatchesMetric(item.Record, ActiveMetricFilter)
    };

    private void RebuildTree(IReadOnlyList<ProjectItemViewModel> visibleProjects)
    {
        ProjectTreeRoots.Clear();
        var visibleIds = visibleProjects.Select(item => item.Id).ToHashSet();
        var byParent = visibleProjects
            .Where(item => item.Record.ParentId is not null)
            .GroupBy(item => item.Record.ParentId!.Value)
            .ToDictionary(group => group.Key, group => group.ToList());

        foreach (var root in _roots)
        {
            var rootProjectCount = visibleProjects.Count(item => item.Record.RootId == root.Id);
            var rootNode = new ProjectTreeNodeViewModel(
                root.Name,
                root.IsAvailable
                    ? $"{rootProjectCount} 个项目"
                    : "离线 / 路径不可用");

            var topLevel = visibleProjects
                .Where(item => item.Record.RootId == root.Id)
                .Where(item => item.Record.ParentId is null || !visibleIds.Contains(item.Record.ParentId.Value))
                .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var item in topLevel)
            {
                rootNode.Children.Add(CreateTreeNode(item, byParent, visibleIds, []));
            }

            ProjectTreeRoots.Add(rootNode);
        }
    }

    private static ProjectTreeNodeViewModel CreateTreeNode(
        ProjectItemViewModel item,
        IReadOnlyDictionary<Guid, List<ProjectItemViewModel>> byParent,
        IReadOnlySet<Guid> visibleIds,
        HashSet<Guid> visited)
    {
        var node = new ProjectTreeNodeViewModel(
            item.Name,
            $"{item.KindLabel} · {item.Path}",
            item);
        if (!visited.Add(item.Id))
        {
            return node;
        }

        if (byParent.TryGetValue(item.Id, out var children))
        {
            foreach (var child in children.OrderBy(value => value.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (visibleIds.Contains(child.Id))
                {
                    node.Children.Add(CreateTreeNode(child, byParent, visibleIds, visited));
                }
            }
        }

        return node;
    }

    private async Task ScanAllRootsAsync(
        CancellationToken cancellationToken = default,
        bool forceFullScan = true)
    {
        if (_roots.Count == 0)
        {
            return;
        }

        IsBusy = true;
        var addedProjects = 0;
        var excludedNewProjects = 0;
        var missingProjects = 0;
        var pendingUpdates = 0;
        var errorCount = 0;
        var skippedRoots = 0;
        var reusedProjects = 0;
        var scannedProjects = 0;

        try
        {
            _ignoreRules = (await _repository.GetIgnoreRulesAsync(cancellationToken)).ToList();

            foreach (var root in _roots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                StatusText = $"正在扫描 {root.Name}...";
                var knownItems = _projectItems.Values
                    .Where(item => item.Record.RootId == root.Id)
                    .ToList();
                var knownPaths = knownItems
                    .Select(item => item.Path)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var previousRootAvailable = _roots
                    .FirstOrDefault(item => item.Id == root.Id)?.IsAvailable ?? true;

                var progress = new Progress<ProjectScanProgress>(item =>
                {
                    ScanProgressText = string.IsNullOrWhiteSpace(item.CurrentProject)
                        ? $"{root.Name}: {item.Stage}"
                        : $"{root.Name}: {item.Processed}/{item.Total} · {item.CurrentProject}";
                });

                var cachedSignatures = forceFullScan
                    ? null
                    : await _repository.GetProjectScanSignaturesAsync(
                        root.Id,
                        cancellationToken);
                var scanResult = await _scanner.ScanRootAsync(
                    root,
                    _ignoreRules,
                    cachedSignatures,
                    forceFullScan,
                    progress,
                    cancellationToken);

                var newProjects = scanResult.Projects
                    .Where(project => !knownPaths.Contains(project.Path))
                    .ToList();
                if (newProjects.Count > 0)
                {
                    var selectedPaths = _dialogs.SelectNewProjects(
                        root.Name,
                        newProjects.Select(project => new NewProjectCandidate(
                                project.Name,
                                project.Path,
                                project.Kind == ProjectKind.Subproject,
                                project.ParentPath))
                            .ToList());

                    if (selectedPaths is null)
                    {
                        skippedRoots++;
                        continue;
                    }

                    selectedPaths = EnsureParentSelections(selectedPaths, newProjects);
                    foreach (var project in newProjects)
                    {
                        project.IsExcluded = !selectedPaths.Contains(project.Path);
                        if (project.IsExcluded)
                        {
                            excludedNewProjects++;
                        }
                    }
                }

                var discoveredPaths = scanResult.Projects
                    .Select(project => project.Path)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var missingCandidates = knownItems
                    .Count(item => !item.Record.IsMissing &&
                                   !discoveredPaths.Contains(item.Path));
                var previouslyMissing = knownItems
                    .Count(item => item.Record.IsMissing &&
                                   discoveredPaths.Contains(item.Path));
                var previouslyExcluded = knownItems
                    .Where(item => item.Record.IsExcluded &&
                                   discoveredPaths.Contains(item.Path))
                    .ToDictionary(item => item.Path, StringComparer.OrdinalIgnoreCase);
                var exclusionChanges = scanResult.Projects
                    .Count(project =>
                        previouslyExcluded.TryGetValue(project.Path, out var existing) &&
                        !existing.Record.IsExcluded &&
                        !project.IsExcluded);
                var currentRootCount = knownItems
                    .Count(item => !item.Record.IsMissing && !item.Record.IsExcluded);
                var projectedCount = scanResult.Projects
                    .Count(project => !project.IsExcluded);
                var acceptedNewCount = newProjects.Count(project => !project.IsExcluded);
                var countChanged =
                    projectedCount != currentRootCount + acceptedNewCount;
                var rootStateChanged = previousRootAvailable != scanResult.IsAvailable;
                var hasNonAdditiveChanges =
                    missingCandidates > 0 ||
                    previouslyMissing > 0 ||
                    exclusionChanges > 0 ||
                    countChanged ||
                    rootStateChanged ||
                    !scanResult.IsAvailable;
                if (hasNonAdditiveChanges &&
                    !_dialogs.Confirm(
                        "确认扫描差异",
                        $"根目录：{root.Name}\n" +
                        $"新增：{newProjects.Count}\n" +
                        $"缺失：{missingCandidates}\n" +
                        $"从缺失恢复：{previouslyMissing}\n" +
                        $"排除状态变化：{exclusionChanges}\n" +
                        $"当前工程：{currentRootCount}\n" +
                        $"扫描后工程：{projectedCount}\n" +
                        $"根目录状态：{(previousRootAvailable ? "在线" : "离线")} → " +
                        $"{(scanResult.IsAvailable ? "在线" : "离线")}\n\n" +
                        "是否应用本次扫描变化？"))
                {
                    skippedRoots++;
                    continue;
                }

                var saveResult = await _repository.SaveScanAsync(scanResult, cancellationToken);

                addedProjects += saveResult.AddedProjects;
                missingProjects += saveResult.MissingProjects;
                pendingUpdates += saveResult.PendingDescriptionUpdates;
                reusedProjects += scanResult.ReusedProjects;
                scannedProjects += scanResult.ScannedProjects;
                if (!scanResult.IsAvailable)
                {
                    errorCount++;
                }
            }

            await LoadDataAsync(cancellationToken);
            StatusText = errorCount == 0
                ? $"{(forceFullScan ? "完整扫描" : "增量扫描")}完成 · 新增 {addedProjects} 个工程" +
                  (excludedNewProjects > 0 ? $"（排除 {excludedNewProjects} 个）" : string.Empty) +
                  (skippedRoots > 0 ? $" · 跳过 {skippedRoots} 个根目录" : string.Empty) +
                  (reusedProjects > 0 ? $" · 复用 {reusedProjects} 个未变化工程" : string.Empty) +
                  (scannedProjects > 0 ? $" · 更新 {scannedProjects} 个工程" : string.Empty) +
                  $" · {pendingUpdates} 个摘要待确认。"
                : $"扫描完成，{errorCount} 个根目录不可用。";
            ScanProgressText = missingProjects > 0
                ? $"{missingProjects} 个工程路径已标记缺失。"
                : string.Empty;
        }
        catch (OperationCanceledException)
        {
            StatusText = "扫描已取消。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Project scan failed.");
            StatusText = "扫描失败。";
            ScanProgressText = string.Empty;
            _dialogs.ShowError("扫描工程", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SyncSelectedGitHubAsync()
    {
        if (SelectedProject is null)
        {
            return;
        }

        await SyncGitHubProjectAsync(SelectedProject, force: true, onlyLanguages: false);
    }

    [RelayCommand]
    private async Task ConfigureGitHubTokenAsync()
    {
        var current = _secretStore.Get("github.token");
        var value = _dialogs.PromptSecret(
            "GitHub Token",
            "输入只读 GitHub Personal Access Token 可提高 API 限额并访问私有仓库。留空或输入 - 表示清除已保存 Token。",
            current ?? string.Empty);
        if (value is null)
        {
            return;
        }

        try
        {
            if (value == "-")
            {
                _secretStore.Delete("github.token");
                StatusText = "GitHub Token 已清除。";
            }
            else if (string.IsNullOrWhiteSpace(value))
            {
                _secretStore.Delete("github.token");
                StatusText = "GitHub Token 已清除。";
            }
            else
            {
                _secretStore.Save("github.token", value.Trim());
                StatusText = "GitHub Token 已通过 DPAPI 加密保存。";
            }
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not save GitHub token.");
            _dialogs.ShowError("GitHub Token", exception.Message);
        }
    }

    private async Task SyncAllGitHubAsync(bool onlyLanguages)
    {
        var candidates = _projectItems.Values
            .Where(item =>
                !item.IsExcluded &&
                item.Record.Git is { IsRepository: true } git &&
                _gitHubService.ParseRepository(git.RemoteUrl) is not null &&
                (item.Record.GitHub is null ||
                 item.Record.GitHub.FetchedAt < DateTimeOffset.Now.AddHours(-24) ||
                 (onlyLanguages && item.Record.GitHub.MetadataFetchedAt is null) ||
                 !onlyLanguages && item.Record.GitHub.MetadataFetchedAt is null))
            .ToList();

        var succeeded = 0;
        var failed = 0;
        foreach (var project in candidates)
        {
            var result = await SyncGitHubProjectAsync(project, force: false, onlyLanguages);
            if (result)
            {
                succeeded++;
            }
            else
            {
                failed++;
            }
        }

        if (candidates.Count > 0)
        {
            StatusText = failed == 0
                ? $"GitHub 同步完成：{succeeded} 个仓库。"
                : $"GitHub 同步完成：成功 {succeeded} 个，失败 {failed} 个。";
        }
    }

    private async Task<bool> SyncGitHubProjectAsync(
        ProjectItemViewModel project,
        bool force,
        bool onlyLanguages = false)
    {
        var remoteUrl = project.Record.Git?.RemoteUrl;
        var repository = _gitHubService.ParseRepository(remoteUrl);
        if (repository is null)
        {
            if (force)
            {
                _dialogs.ShowError(
                    "同步 GitHub",
                    "当前工程的 Git 远程地址不是 GitHub 仓库，无法读取语言分布。");
            }

            return false;
        }

        if (!force &&
            project.Record.GitHub is { FetchedAt: var fetchedAt } &&
            fetchedAt > DateTimeOffset.Now.AddHours(-24) &&
            (onlyLanguages || project.Record.GitHub.MetadataFetchedAt is not null))
        {
            return true;
        }

        IsGitHubSyncing = true;
        StatusText = $"正在同步 GitHub：{repository.FullName}...";
        try
        {
            var cache = onlyLanguages
                ? await _gitHubService.FetchLanguagesAsync(
                    project.Id,
                    repository,
                    project.Record.GitHub)
                : await _gitHubService.FetchRepositoryAsync(
                    project.Id,
                    repository,
                    project.Record.GitHub);
            await _repository.SaveGitHubCacheAsync(cache);
            await LoadDataAsync(selectProjectId: project.Id);
            StatusText = $"GitHub 已同步：{repository.FullName}";
            return true;
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, $"GitHub sync failed for {repository.FullName}.");
            var failedCache = project.Record.GitHub ?? new GitHubRepositoryCache
            {
                ProjectId = project.Id,
                RepositoryFullName = repository.FullName,
                RepositoryUrl = repository.CanonicalUrl
            };
            failedCache.LastError = exception.Message;
            await _repository.SaveGitHubCacheAsync(failedCache);
            await LoadDataAsync(selectProjectId: project.Id);
            StatusText = $"GitHub 同步失败：{repository.FullName}";
            if (force)
            {
                _dialogs.ShowError("同步 GitHub", exception.Message);
            }

            return false;
        }
        finally
        {
            IsGitHubSyncing = false;
        }
    }

    private async Task LoadFolderTreeAsync(Guid projectId)
    {
        try
        {
            var entries = await _repository.GetFolderSnapshotAsync(projectId);
            if (SelectedProject?.Id != projectId)
            {
                return;
            }

            var nodes = FolderNodeViewModel.Build(entries);
            FolderTree.Clear();
            foreach (var node in nodes)
            {
                FolderTree.Add(node);
            }

            SelectedFolderNode = null;
        }
        catch
        {
            SelectedFolderNode = null;
            FolderTree.Clear();
        }
    }

    private void UpdateStats()
    {
        var counts = ProjectViewFilter.CalculateCounts(
            _projectItems.Values.Select(item => item.Record));
        TotalProjectCount = counts.Total;
        RootCount = _roots.Count;
        OnlineProjectCount = counts.Online;
        PendingUpdateCount = counts.Pending;
        MissingProjectCount = counts.Missing;
        Dashboard = ProjectDashboardCalculator.Calculate(
            _projectItems.Values.Select(item => item.Record));
        Alerts = ProjectAlertCalculator.Calculate(
            _projectItems.Values.Select(item => item.Record));
        OnPropertyChanged(nameof(AlertCount));
        OnPropertyChanged(nameof(HasAlerts));
        var visibleProjects = _projectItems.Values
            .Where(item => !item.IsExcluded && !item.Record.IsMissing)
            .ToList();
        AverageProgressDisplay = visibleProjects.Count == 0
            ? "0%"
            : $"{Math.Round(visibleProjects.Average(item => item.ProgressPercent)):0}%";
    }

    private async Task LoadEditorsAsync(CancellationToken cancellationToken)
    {
        var selectedPath = SelectedEditor?.ExecutablePath;
        Editors.Clear();
        foreach (var editor in _editorService.DetectEditors())
        {
            Editors.Add(editor);
        }

        try
        {
            var customPath = await _repository.GetSettingAsync("editor.customPath", cancellationToken);
            if (!string.IsNullOrWhiteSpace(customPath) &&
                File.Exists(customPath) &&
                Editors.All(editor =>
                    !string.Equals(
                        editor.ExecutablePath,
                        customPath,
                        StringComparison.OrdinalIgnoreCase)))
            {
                Editors.Add(_editorService.CreateCustomEditor(customPath));
            }
        }
        catch
        {
            // An unavailable custom editor must not block startup.
        }

        SelectedEditor = Editors.FirstOrDefault(editor =>
                             string.Equals(
                                 editor.ExecutablePath,
                                 selectedPath,
                                 StringComparison.OrdinalIgnoreCase))
                         ?? Editors.FirstOrDefault();
    }

    private async Task LoadWorkspacePreferencesAsync(CancellationToken cancellationToken)
    {
        var density = await _repository.GetSettingAsync("workspace.density", cancellationToken);
        IsCompactDensity = string.Equals(density, "compact", StringComparison.OrdinalIgnoreCase);
        var startupView = await _repository.GetSettingAsync("workspace.startupView", cancellationToken);
        var savedWidth = await _repository.GetSettingAsync("workspace.windowWidth", cancellationToken);
        var savedHeight = await _repository.GetSettingAsync("workspace.windowHeight", cancellationToken);
        if (double.TryParse(savedWidth, out var width))
        {
            WindowWidth = Math.Clamp(width, 1180, 2560);
        }

        if (double.TryParse(savedHeight, out var height))
        {
            WindowHeight = Math.Clamp(height, 720, 1600);
        }
        switch (startupView?.Trim().ToLowerInvariant())
        {
            case "tree":
                IsOverviewView = false;
                IsDashboardView = false;
                break;
            case "dashboard":
                IsOverviewView = false;
                IsDashboardView = true;
                break;
            default:
                IsOverviewView = true;
                IsDashboardView = false;
                break;
        }
    }

    private static HashSet<string> EnsureParentSelections(
        IReadOnlySet<string> selectedPaths,
        IReadOnlyList<ProjectScanResult> newProjects)
    {
        var result = selectedPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var newPaths = newProjects
            .Select(project => project.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var project in newProjects
                     .OrderBy(item => item.Path.Count(character => character is '\\' or '/')))
        {
            if (project.ParentPath is not null &&
                newPaths.Contains(project.ParentPath) &&
                !result.Contains(project.ParentPath))
            {
                result.Remove(project.Path);
            }
        }

        return result;
    }

    private static bool PathEquals(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrDescendant(string ancestor, string candidate)
    {
        var normalizedAncestor = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ancestor));
        var normalizedCandidate = Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate));
        return PathEquals(normalizedAncestor, normalizedCandidate) ||
               normalizedCandidate.StartsWith(
                   normalizedAncestor + Path.DirectorySeparatorChar,
                   StringComparison.OrdinalIgnoreCase);
    }
}
