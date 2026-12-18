using System.Windows;
using ProjectAtlas.App.Views;
using Microsoft.Win32;

namespace ProjectAtlas.App.Services;

public sealed class WpfUserDialogService : IUserDialogService
{
    public string? PickFolder(string title, string? initialDirectory = null)
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            Multiselect = false,
            InitialDirectory = initialDirectory ?? string.Empty
        };

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public string? PickExecutable(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "Executable files (*.exe)|*.exe|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickBackupFile(string title, string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "SQLite backups (*.db)|*.db|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
            InitialDirectory = initialDirectory ?? string.Empty
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickSaveFile(string title, string filter, string defaultFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = defaultFileName,
            OverwritePrompt = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PromptText(string title, string message, string initialValue)
    {
        var dialog = new TextPromptDialog(title, message, initialValue)
        {
            Owner = Application.Current.MainWindow
        };

        return dialog.ShowDialog() == true ? dialog.Value.Trim() : null;
    }

    public string? PromptSecret(string title, string message, string initialValue)
    {
        var dialog = new TextPromptDialog(title, message, initialValue, isSecret: true)
        {
            Owner = Application.Current.MainWindow
        };

        return dialog.ShowDialog() == true ? dialog.Value.Trim() : null;
    }

    public DeleteProjectMode? ChooseDeleteMode(string projectName, string path)
    {
        var dialog = new DeleteProjectDialog(projectName, path)
        {
            Owner = Application.Current.MainWindow
        };

        return dialog.ShowDialog() == true ? dialog.SelectedMode : null;
    }

    public bool Confirm(string title, string message)
    {
        return MessageBox.Show(
            message,
            title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    public UnsavedChangesChoice? ConfirmUnsavedChanges(string projectName)
    {
        var result = MessageBox.Show(
            $"“{projectName}”有未保存的修改。\n\n是否保存后继续？",
            "未保存的修改",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);
        return result switch
        {
            MessageBoxResult.Yes => UnsavedChangesChoice.Save,
            MessageBoxResult.No => UnsavedChangesChoice.Discard,
            _ => null
        };
    }

    public IReadOnlySet<string>? SelectNewProjects(
        string rootName,
        IReadOnlyList<NewProjectCandidate> candidates)
    {
        var dialog = new NewProjectsDialog(rootName, candidates)
        {
            Owner = Application.Current.MainWindow
        };

        return dialog.ShowDialog() == true ? dialog.SelectedPaths : null;
    }

    public void ShowError(string title, string message)
    {
        MessageBox.Show(
            message,
            title,
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
