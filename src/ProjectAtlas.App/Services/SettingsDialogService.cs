using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using ProjectAtlas.App.ViewModels;
using ProjectAtlas.App.Views;

namespace ProjectAtlas.App.Services;

public sealed class SettingsDialogService : ISettingsDialogService
{
    private readonly IServiceProvider _serviceProvider;

    public SettingsDialogService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public void ShowDialog()
    {
        var viewModel = _serviceProvider.GetRequiredService<SettingsViewModel>();
        var window = new SettingsWindow
        {
            Owner = Application.Current.MainWindow,
            DataContext = viewModel
        };
        viewModel.CloseRequested += window.Close;
        window.ShowDialog();
    }
}
