using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ProjectAtlas.App.ViewModels;
using ProjectAtlas.App.Views;

namespace ProjectAtlas.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            ShowCommandPalette();
        }
    }

    private void ShowCommandPalette()
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var commands = new List<CommandPaletteItem>
        {
            new("显示总览", () => viewModel.ShowOverviewCommand.Execute(null)),
            new("显示工程树", () => viewModel.ShowTreeCommand.Execute(null)),
            new("显示仪表盘", () => viewModel.ShowDashboardCommand.Execute(null)),
            new("刷新工程", () => viewModel.RefreshCommand.Execute(null)),
            new("导出工程清单", () => viewModel.ExportProjectsCommand.Execute(null)),
            new("打开数据与备份", () => viewModel.OpenSettingsCommand.Execute(null)),
            new("打开忽略规则", () => viewModel.OpenIgnoreRulesCommand.Execute(null)),
            new("显示变更提醒", () => viewModel.ShowAlertsCommand.Execute(null))
        };
        var dialog = new CommandPaletteWindow(commands)
        {
            Owner = this
        };
        if (dialog.ShowDialog() == true)
        {
            dialog.SelectedCommand?.Execute();
        }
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

    private void ProjectList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && sender is ListBox listBox)
        {
            viewModel.UpdateProjectSelection(listBox.SelectedItems.OfType<ProjectItemViewModel>());
        }
    }
}
