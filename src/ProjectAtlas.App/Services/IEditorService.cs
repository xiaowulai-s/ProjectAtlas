namespace ProjectAtlas.App.Services;

public sealed record DetectedEditor(string Name, string ExecutablePath);

public interface IEditorService
{
    IReadOnlyList<DetectedEditor> DetectEditors();

    DetectedEditor CreateCustomEditor(string executablePath);

    void Open(string projectPath, DetectedEditor editor);
}
