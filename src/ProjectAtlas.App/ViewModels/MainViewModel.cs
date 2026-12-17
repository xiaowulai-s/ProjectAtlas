using System.Collections.ObjectModel;
using System.IO;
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
    private readonly IGitHubService _gitHubService;
    private readonly ISecretStore _secretStore;
    private readonly IUserDialogService _dialogs;
    private readonly IShellService _shell;
    private readonly Dictionary<Guid, ProjectItemViewModel> _projectItems = [];
    private List<ProjectRoot> _roots = [];
    private List<IgnoreRule> _ignoreRules = [];
    private bool _initialized;
    private bool _suppressFilter;

    public MainViewModel(
        IProjectRepository repository,
        IProjectScanner scanner,
        IEditorService editorService,
        IProjectFileOperationCoordinator fileCoordinator,
        IOperationHistoryDialogService historyDialogService,
        IIgnoreRulesDialogService ignoreRulesDialogService,
        IGitHubService gitHubService,
        ISecretStore secretStore,
        IUserDialogService dialogs,
        IShellService shell)
    {
        _repository = repository;
        _scanner = scanner;
        _editorService = editorService;
        _fileCoordinator = fileCoordinator;
        _historyDialogService = historyDialogService;
        _ignoreRulesDialogService = ignoreRulesDialogService;
        _gitHubService = gitHubService;
        _secretStore = secretStore;
        _dialogs = dialogs;
        _shell = shell;
    }

    public ObservableCollection<ProjectItemViewModel> Projects { get; } = [];

    public ObservableCollection<ProjectTreeNodeViewModel> ProjectTreeRoots { get; } = [];

    public ObservableCollection<FolderNodeViewModel> FolderTree { get; } = [];

    public ObservableCollection<RootFilterItemViewModel> RootFilters { get; } = [];

    public ObservableCollection<DetectedEditor> Editors { get; } = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

    public bool IsSearchEmpty => string.IsNullOrWhiteSpace(SearchText);

    [ObservableProperty]
    private bool _isOverviewView = true;

    [ObservableProperty]
    private bool _isBusy;

    public bool IsEmptyState => !IsBusy && !HasProjects;

    [ObservableProperty]
    private string _statusText = "就绪";

    [ObservableProperty]
    private string _scanProgressText = string.Empty;

    [ObservableProperty]
    private ProjectItemViewModel? _selectedProject;

    [ObservableProperty]
    private RootFilterItemViewModel? _selectedRootFilter;

    [ObservableProperty]
    private bool _hasProjects;

    [ObservableProperty]
    private bool _hasSelection;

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

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(IsSearchEmpty));
        ApplyFilter();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmptyState));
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

    partial void OnSelectedFolderNodeChanged(FolderNodeViewModel? value)
    {
        OnPropertyChanged(nameof(CanReincludeFolder));
    }

    partial void OnSelectedProjectChanged(ProjectItemViewModel? value)
    {
        HasSelection = value is not null;
        OnPropertyChanged(nameof(SelectedProjectPath));

        if (value is null)
        {
            EditManualDescription = string.Empty;
            EditManualFunctionDescription = string.Empty;
            EditProgress = 0;
            EditProgressNote = string.Empty;
            HasPendingAutoSummary = false;
            SelectedFolderNode = null;
            FolderTree.Clear();
            return;
        }

        EditManualDescription = value.Record.Profile.ManualDescription;
        EditManualFunctionDescription = value.Record.Profile.ManualFunctionDescription;
        EditProgress = value.Record.Profile.ProgressPercent;
        EditProgressNote = value.Record.Profile.ProgressNote;
        HasPendingAutoSummary = value.HasPendingAutoSummary;
        SelectedFolderNode = null;
        _ = LoadFolderTreeAsync(value.Record.Id);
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
            _ignoreRules = (await _repository.GetIgnoreRulesAsync(cancellationToken)).ToList();
            await LoadEditorsAsync(cancellationToken);
            await LoadDataAsync(cancellationToken);

            if (_roots.Count > 0)
            {
                await ScanAllRootsAsync(cancellationToken);
                _ = SyncAllGitHubAsync(onlyLanguages: true);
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
            await ScanAllRootsAsync();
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
        await ScanAllRootsAsync();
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
        IsOverviewView = true;
    }

    [RelayCommand]
    private void ShowTree()
    {
        IsOverviewView = false;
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
        if (SelectedProject is null)
        {
            return;
        }

        try
        {
            var profile = SelectedProject.Record.Profile;
            profile.ManualDescription = EditManualDescription.Trim();
            profile.ManualFunctionDescription = EditManualFunctionDescription.Trim();
            profile.ProgressPercent = Math.Clamp((int)Math.Round(EditProgress), 0, 100);
            profile.ProgressNote = EditProgressNote.Trim();

            await _repository.SaveProfileAsync(profile);
            SelectedProject.RefreshAll();
            UpdateStats();
            StatusText = $"已保存 {SelectedProject.Name}。";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not save project details.");
            StatusText = "无法保存工程资料。";
            _dialogs.ShowError("保存工程资料", exception.Message);
        }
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
        await ScanAllRootsAsync();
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
            await ScanAllRootsAsync();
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
        Guid? selectProjectId = null)
    {
        var previousRootId = SelectedRootFilter?.RootId;
        var previousProjectId = selectProjectId ?? SelectedProject?.Id;
        var roots = await _repository.GetRootsAsync(cancellationToken);
        var projects = await _repository.GetProjectsAsync(cancellationToken);

        _roots = roots.ToList();
        _projectItems.Clear();
        foreach (var project in projects)
        {
            _projectItems[project.Id] = new ProjectItemViewModel(project);
        }

        _suppressFilter = true;
        RootFilters.Clear();
        RootFilters.Add(new RootFilterItemViewModel(
            null,
            "全部工程",
            "全部根目录",
            true,
            projects.Count(project => !project.IsExcluded)));

        foreach (var root in _roots)
        {
            var rootProjects = projects.Count(project =>
                project.RootId == root.Id && !project.IsExcluded);
            RootFilters.Add(new RootFilterItemViewModel(
                root.Id,
                root.Name,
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
            SelectedProject = projectItem;
        }
        else
        {
            SelectedProject = null;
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
            .Where(item => MatchesSearch(item, query))
            .OrderBy(item => item.RootName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Record.Kind)
            .ThenBy(item => item.Breadcrumb, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Projects.Clear();
        foreach (var item in filtered)
        {
            Projects.Add(item);
        }

        HasProjects = filtered.Count > 0;
        if (SelectedProject is not null &&
            !filtered.Any(item => item.Id == SelectedProject.Id))
        {
            SelectedProject = null;
        }

        RebuildTree(filtered);
        StatusText = filtered.Count == 0
            ? "当前筛选条件下没有工程。"
            : $"显示 {filtered.Count} / {_projectItems.Count} 个工程。";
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
               item.FunctionDescription.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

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
        var node = new ProjectTreeNodeViewModel(item.Name, item.KindLabel, item);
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

    private async Task ScanAllRootsAsync(CancellationToken cancellationToken = default)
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

        try
        {
            _ignoreRules = (await _repository.GetIgnoreRulesAsync(cancellationToken)).ToList();

            foreach (var root in _roots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                StatusText = $"正在扫描 {root.Name}...";
                var knownPaths = _projectItems.Values
                    .Where(item => item.Record.RootId == root.Id)
                    .Select(item => item.Path)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var progress = new Progress<ProjectScanProgress>(item =>
                {
                    ScanProgressText = string.IsNullOrWhiteSpace(item.CurrentProject)
                        ? $"{root.Name}: {item.Stage}"
                        : $"{root.Name}: {item.Processed}/{item.Total} · {item.CurrentProject}";
                });

                var scanResult = await _scanner.ScanRootAsync(
                    root,
                    _ignoreRules,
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

                var saveResult = await _repository.SaveScanAsync(scanResult, cancellationToken);

                addedProjects += saveResult.AddedProjects;
                missingProjects += saveResult.MissingProjects;
                pendingUpdates += saveResult.PendingDescriptionUpdates;
                if (!scanResult.IsAvailable)
                {
                    errorCount++;
                }
            }

            await LoadDataAsync(cancellationToken);
            StatusText = errorCount == 0
                ? $"扫描完成 · 新增 {addedProjects} 个工程" +
                  (excludedNewProjects > 0 ? $"（排除 {excludedNewProjects} 个）" : string.Empty) +
                  (skippedRoots > 0 ? $" · 跳过 {skippedRoots} 个根目录" : string.Empty) +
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
                 item.Record.GitHub.FetchedAt < DateTimeOffset.Now.AddHours(-24)))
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
            fetchedAt > DateTimeOffset.Now.AddHours(-24))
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
        var activeProjects = _projectItems.Values
            .Where(item => !item.IsExcluded)
            .ToList();

        TotalProjectCount = activeProjects.Count;
        RootCount = _roots.Count;
        OnlineProjectCount = activeProjects.Count(item => item.IsAvailable);
        PendingUpdateCount = activeProjects.Count(item => item.HasPendingAutoSummary);
        MissingProjectCount = activeProjects.Count(item => !item.IsAvailable);
        AverageProgressDisplay = activeProjects.Count == 0
            ? "0%"
            : $"{Math.Round(activeProjects.Average(item => item.ProgressPercent)):0}%";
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
