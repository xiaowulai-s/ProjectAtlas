using System.Windows;
using ProjectAtlas.App.Services;

namespace ProjectAtlas.App.Views;

public partial class DeleteProjectDialog : Window
{
    public DeleteProjectDialog(string projectName, string path)
    {
        InitializeComponent();
        ProjectText.Text = $"{projectName} · {path}";
    }

    public DeleteProjectMode SelectedMode =>
        RemoveRecordOption.IsChecked == true
            ? DeleteProjectMode.RemoveRecordOnly
            : DeleteProjectMode.RecycleBin;

    private void ContinueButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
