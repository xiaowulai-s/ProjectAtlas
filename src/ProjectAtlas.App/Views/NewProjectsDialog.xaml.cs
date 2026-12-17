using System.Collections.ObjectModel;
using System.Windows;
using ProjectAtlas.App.Services;
using ProjectAtlas.App.ViewModels;

namespace ProjectAtlas.App.Views;

public partial class NewProjectsDialog : Window
{
    private bool _updatingSelectAll;

    public NewProjectsDialog(string rootName, IReadOnlyList<NewProjectCandidate> candidates)
    {
        InitializeComponent();
        RootNameText.Text = $"{rootName} · 发现 {candidates.Count} 个新工程";
        Items = new ObservableCollection<NewProjectSelectionItem>(
            candidates.Select(candidate => new NewProjectSelectionItem(
                candidate.Name,
                candidate.Path,
                candidate.IsSubproject,
                true)));
        DataContext = this;

        foreach (var item in Items)
        {
            item.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(NewProjectSelectionItem.IsSelected))
                {
                    UpdateCounts();
                }
            };
        }

        _updatingSelectAll = true;
        SelectAllCheckBox.IsChecked = true;
        _updatingSelectAll = false;
        UpdateCounts();
    }

    public ObservableCollection<NewProjectSelectionItem> Items { get; }

    public IReadOnlySet<string> SelectedPaths =>
        Items
            .Where(item => item.IsSelected)
            .Select(item => item.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private void SelectAllCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_updatingSelectAll)
        {
            return;
        }

        var selected = SelectAllCheckBox.IsChecked == true;
        foreach (var item in Items)
        {
            item.IsSelected = selected;
        }

        UpdateCounts();
    }

    private void UpdateCounts()
    {
        var selectedCount = Items.Count(item => item.IsSelected);
        CountText.Text = $"已选择 {selectedCount} / {Items.Count} 个工程";
        _updatingSelectAll = true;
        SelectAllCheckBox.IsChecked = selectedCount == Items.Count;
        _updatingSelectAll = false;
    }

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
