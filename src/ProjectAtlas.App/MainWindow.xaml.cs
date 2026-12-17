using System.Windows;
using ProjectAtlas.App.ViewModels;

namespace ProjectAtlas.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void ProjectTree_SelectedItemChanged(
        object sender,
        RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.SelectProjectFromTree(e.NewValue as ProjectTreeNodeViewModel);
        }
    }

    private void FolderTree_SelectedItemChanged(
        object sender,
        RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.SelectFolderFromTree(e.NewValue as FolderNodeViewModel);
        }
    }
}
