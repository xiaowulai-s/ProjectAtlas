using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.ComponentModel;
using ProjectAtlas.App.ViewModels;
using ProjectAtlas.App.Views;

namespace ProjectAtlas.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
        SizeChanged += OnWindowSizeChanged;
        Closing += OnClosing;
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => ApplyViewModelWindowSize();
    }

    private bool _isCloseConfirmed;
    private MainViewModel? _viewModel;

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_isCloseConfirmed || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (!viewModel.HasUnsavedChanges)
        {
            e.Cancel = true;
            try
            {
                await viewModel.SaveWindowSizeAsync();
            }
            finally
            {
                _isCloseConfirmed = true;
                Close();
            }

            return;
        }

        e.Cancel = true;
        if (await viewModel.ConfirmCanCloseAsync())
        {
            _isCloseConfirmed = true;
            Close();
        }
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.WindowWidth = ActualWidth;
            viewModel.WindowHeight = ActualHeight;
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as MainViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            ApplyViewModelWindowSize();
        }
    }

    private void OnViewModelPropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.WindowWidth) or nameof(MainViewModel.WindowHeight))
        {
            ApplyViewModelWindowSize();
        }
    }

    private void ApplyViewModelWindowSize()
    {
        if (_viewModel is null)
        {
            return;
        }

        if (Math.Abs(Width - _viewModel.WindowWidth) > 0.5)
        {
            Width = _viewModel.WindowWidth;
        }

        if (Math.Abs(Height - _viewModel.WindowHeight) > 0.5)
        {
            Height = _viewModel.WindowHeight;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            ShowCommandPalette();
            return;
        }

        if (e.Key == Key.Escape && DataContext is MainViewModel escapeViewModel)
        {
            if (escapeViewModel.IsTreeView)
            {
                escapeViewModel.ShowOverviewCommand.Execute(null);
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.Enter &&
            Keyboard.Modifiers == ModifierKeys.None &&
            DataContext is MainViewModel enterViewModel &&
            enterViewModel.SelectedProject is not null)
        {
            var target = FindVisualChild<TextBox>(Keyboard.FocusedElement as DependencyObject);
            if (target is null)
            {
                enterViewModel.ShowOverviewCommand.Execute(null);
                e.Handled = true;
            }
        }
    }

    private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject
    {
        if (parent is null)
        {
            return null;
        }

        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, index);
            if (child is T match)
            {
                return match;
            }

            var nested = FindVisualChild<T>(child);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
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
