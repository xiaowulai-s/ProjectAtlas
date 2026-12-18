using System.Windows;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.Views;

public partial class ExportProjectsDialog : Window
{
    public ExportProjectsDialog()
    {
        InitializeComponent();
    }

    public ProjectExportDialogResult Result { get; private set; } = new();

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        Result = new ProjectExportDialogResult
        {
            Format = JsonRadio.IsChecked == true
                ? ProjectExportFormat.Json
                : CsvRadio.IsChecked == true
                    ? ProjectExportFormat.Csv
                    : ProjectExportFormat.Markdown,
            IncludeExcluded = IncludeExcludedCheckBox.IsChecked == true,
            IncludeMissing = IncludeMissingCheckBox.IsChecked == true
        };
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
