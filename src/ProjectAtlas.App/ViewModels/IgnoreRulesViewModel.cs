using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProjectAtlas.App.Services;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Infrastructure.Logging;

namespace ProjectAtlas.App.ViewModels;

public partial class IgnoreRulesViewModel : ObservableObject
{
    private readonly IProjectRepository _repository;
    private readonly IUserDialogService _dialogs;

    public IgnoreRulesViewModel(
        IProjectRepository repository,
        IUserDialogService dialogs)
    {
        _repository = repository;
        _dialogs = dialogs;
    }

    public event Action? CloseRequested;

    public ObservableCollection<IgnoreRuleItemViewModel> Rules { get; } = [];

    [ObservableProperty]
    private IgnoreRuleItemViewModel? _selectedRule;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusText = "无斜杠规则匹配任意层级同名项；前缀 ! 表示反选包含。";

    public async Task InitializeAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not load ignore rules.");
            _dialogs.ShowError("忽略规则", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task AddRuleAsync()
    {
        var pattern = _dialogs.PromptText(
            "添加忽略规则",
            "可输入目录名、Glob 表达式或根目录相对路径；前缀 ! 表示重新包含。",
            string.Empty);
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _repository.AddIgnoreRuleAsync(pattern.Trim());
            await ReloadAsync();
            StatusText = $"已添加规则：{pattern.Trim()}";
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not add ignore rule.");
            _dialogs.ShowError("添加忽略规则", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ToggleSelectedRuleAsync()
    {
        if (SelectedRule is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var selectedId = SelectedRule.Rule.Id;
            await _repository.SetIgnoreRuleEnabledAsync(
                selectedId,
                !SelectedRule.Rule.IsEnabled);
            await ReloadAsync(selectedId);
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not toggle ignore rule.");
            _dialogs.ShowError("忽略规则", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DeleteSelectedRuleAsync()
    {
        if (SelectedRule is null)
        {
            return;
        }

        if (SelectedRule.Rule.IsBuiltIn)
        {
            _dialogs.ShowError("删除规则", "系统默认规则不能删除，可以将其禁用。");
            return;
        }

        if (!_dialogs.Confirm("删除规则", $"确认删除规则“{SelectedRule.Pattern}”？"))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _repository.DeleteIgnoreRuleAsync(SelectedRule.Rule.Id);
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not delete ignore rule.");
            _dialogs.ShowError("删除规则", exception.Message);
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

    private async Task ReloadAsync(Guid? selectedRuleId = null)
    {
        var roots = await _repository.GetRootsAsync();
        var rootNames = roots.ToDictionary(root => root.Id, root => root.Name);
        var rules = await _repository.GetIgnoreRulesAsync();
        Rules.Clear();
        foreach (var rule in rules)
        {
            Rules.Add(new IgnoreRuleItemViewModel(
                rule,
                rule.RootId is { } rootId && rootNames.TryGetValue(rootId, out var rootName)
                    ? rootName
                    : null));
        }

        SelectedRule = selectedRuleId is null
            ? Rules.FirstOrDefault()
            : Rules.FirstOrDefault(item => item.Rule.Id == selectedRuleId)
              ?? Rules.FirstOrDefault();
    }
}
