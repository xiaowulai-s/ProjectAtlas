using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using ProjectAtlas.App.ViewModels;
using ProjectAtlas.App.Views;

namespace ProjectAtlas.App.Services;

public sealed class IgnoreRulesDialogService : IIgnoreRulesDialogService
{
    private readonly IServiceProvider _serviceProvider;

    public IgnoreRulesDialogService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public void ShowDialog()
    {
        var viewModel = _serviceProvider.GetRequiredService<IgnoreRulesViewModel>();
        var window = new IgnoreRulesWindow
        {
            Owner = Application.Current.MainWindow,
            DataContext = viewModel
        };
        viewModel.CloseRequested += window.Close;
        window.ShowDialog();
    }
}
