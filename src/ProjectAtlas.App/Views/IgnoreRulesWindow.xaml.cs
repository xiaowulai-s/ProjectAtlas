using System.Windows;
using ProjectAtlas.App.ViewModels;

namespace ProjectAtlas.App.Views;

public partial class IgnoreRulesWindow : Window
{
    public IgnoreRulesWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is IgnoreRulesViewModel viewModel)
            {
                await viewModel.InitializeAsync();
            }
        };
    }
}
