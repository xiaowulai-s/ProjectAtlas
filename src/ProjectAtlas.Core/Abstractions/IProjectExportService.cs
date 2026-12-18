using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Core.Abstractions;

public interface IProjectExportService
{
    string Export(
        IReadOnlyList<ProjectRecord> projects,
        ProjectExportOptions options);

    void WriteFile(
        string destinationPath,
        string content);
}
