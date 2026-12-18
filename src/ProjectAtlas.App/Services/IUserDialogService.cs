namespace ProjectAtlas.App.Services;

public interface IUserDialogService
{
    string? PickFolder(string title, string? initialDirectory = null);

    string? PickExecutable(string title);

    string? PickBackupFile(string title, string? initialDirectory = null);

    string? PickSaveFile(string title, string filter, string defaultFileName);

    string? PromptText(string title, string message, string initialValue);

    string? PromptSecret(string title, string message, string initialValue);

    DeleteProjectMode? ChooseDeleteMode(string projectName, string path);

    bool Confirm(string title, string message);

    UnsavedChangesChoice? ConfirmUnsavedChanges(string projectName);

    IReadOnlySet<string>? SelectNewProjects(
        string rootName,
        IReadOnlyList<NewProjectCandidate> candidates);

    void ShowError(string title, string message);
}

public enum DeleteProjectMode
{
    RecycleBin,
    RemoveRecordOnly
}

public enum UnsavedChangesChoice
{
    Save,
    Discard,
    Cancel
}
