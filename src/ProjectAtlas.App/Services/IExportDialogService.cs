using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.Services;

public interface IExportDialogService
{
    ProjectExportDialogResult? ShowDialog();
}
