using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using ProjectAtlas.App.ViewModels;
using ProjectAtlas.App.Views;

namespace ProjectAtlas.App.Services;

public sealed class OperationHistoryDialogService : IOperationHistoryDialogService
{
    private readonly IServiceProvider _serviceProvider;

    public OperationHistoryDialogService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public void ShowDialog()
    {
        var viewModel = _serviceProvider.GetRequiredService<OperationHistoryViewModel>();
        var window = new OperationHistoryWindow
        {
            Owner = Application.Current.MainWindow,
            DataContext = viewModel
        };
        viewModel.CloseRequested += window.Close;
        window.ShowDialog();
    }
}
