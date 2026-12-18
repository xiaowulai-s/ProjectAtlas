using System.Windows;
using ProjectAtlas.App.ViewModels;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.Views;

public partial class BatchMetadataDialog : Window
{
    public BatchMetadataDialog(int projectCount)
    {
        InitializeComponent();
        CountText.Text = $"将修改 {projectCount} 个选中的工程";
        StageComboBox.ItemsSource = ProjectMetadataLabels.LifecycleStages;
        StageComboBox.SelectedValue = nameof(ProjectLifecycleStage.Planning);
        PriorityComboBox.ItemsSource = ProjectMetadataLabels.Priorities;
        PriorityComboBox.SelectedValue = nameof(ProjectPriority.Medium);
    }

    public BatchMetadataDialogResult Result { get; private set; } = new();

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        Result = new BatchMetadataDialogResult
        {
            UpdateFavorite = UpdateFavoriteCheckBox.IsChecked == true,
            IsFavorite = FavoriteCheckBox.IsChecked == true,
            UpdateLifecycleStage = UpdateStageCheckBox.IsChecked == true,
            LifecycleStage = Enum.TryParse<ProjectLifecycleStage>(
                StageComboBox.SelectedValue?.ToString(),
                out var stage)
                ? stage
                : ProjectLifecycleStage.Planning,
            UpdatePriority = UpdatePriorityCheckBox.IsChecked == true,
            Priority = Enum.TryParse<ProjectPriority>(
                PriorityComboBox.SelectedValue?.ToString(),
                out var priority)
                ? priority
                : ProjectPriority.Medium,
            ReplaceTags = ReplaceTagsCheckBox.IsChecked == true,
            Tags = TagsTextBox.Text.Trim()
        };
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
