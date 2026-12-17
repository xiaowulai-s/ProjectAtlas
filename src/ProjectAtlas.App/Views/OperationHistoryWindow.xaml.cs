using System.Windows;
using ProjectAtlas.App.ViewModels;

namespace ProjectAtlas.App.Views;

public partial class OperationHistoryWindow : Window
{
    public OperationHistoryWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (DataContext is OperationHistoryViewModel viewModel)
            {
                await viewModel.InitializeAsync();
            }
        };
    }
}
