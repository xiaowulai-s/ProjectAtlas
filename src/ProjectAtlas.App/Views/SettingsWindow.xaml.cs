using System.Windows;
using ProjectAtlas.App.ViewModels;

namespace ProjectAtlas.App.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is SettingsViewModel viewModel)
            {
                await viewModel.InitializeAsync();
            }
        };
    }
}
