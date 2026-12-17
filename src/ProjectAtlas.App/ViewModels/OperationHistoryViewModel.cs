using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProjectAtlas.App.Services;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Infrastructure.Logging;

namespace ProjectAtlas.App.ViewModels;

public partial class OperationHistoryViewModel : ObservableObject
{
    private readonly IProjectRepository _repository;
    private readonly IProjectFileOperationCoordinator _coordinator;
    private readonly IUserDialogService _dialogs;

    public OperationHistoryViewModel(
        IProjectRepository repository,
        IProjectFileOperationCoordinator coordinator,
        IUserDialogService dialogs)
    {
        _repository = repository;
        _coordinator = coordinator;
        _dialogs = dialogs;
    }

    public event Action? CloseRequested;

    public ObservableCollection<OperationHistoryItemViewModel> Operations { get; } = [];

    [ObservableProperty]
    private OperationHistoryItemViewModel? _selectedOperation;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusText = "最近 90 天或最近 200 次文件操作。";

    public bool HasOperations => Operations.Count > 0;

    public async Task InitializeAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not load operation history.");
            StatusText = "无法读取操作历史。";
            _dialogs.ShowError("操作历史", exception.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UndoSelectedAsync()
    {
        if (SelectedOperation is null || !SelectedOperation.CanUndo)
        {
            return;
        }

        if (!_dialogs.Confirm(
                "撤销文件操作",
                $"确认撤销“{SelectedOperation.KindLabel}”操作？\n\n{SelectedOperation.SourcePath}"))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _coordinator.UndoAsync(SelectedOperation.Record);
            StatusText = "操作已撤销。";
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Could not undo file operation.");
            StatusText = "撤销失败。";
            _dialogs.ShowError("撤销文件操作", exception.Message);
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

    private async Task ReloadAsync()
    {
        var selectedId = SelectedOperation?.Record.Id;
        var operations = await _repository.GetFileOperationsAsync();
        Operations.Clear();
        foreach (var operation in operations)
        {
            Operations.Add(new OperationHistoryItemViewModel(operation));
        }

        OnPropertyChanged(nameof(HasOperations));
        SelectedOperation = selectedId is null
            ? Operations.FirstOrDefault()
            : Operations.FirstOrDefault(item => item.Record.Id == selectedId)
              ?? Operations.FirstOrDefault();
    }
}
