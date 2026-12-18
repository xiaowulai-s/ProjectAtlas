using System.Windows;
using ProjectAtlas.App.Views;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.Services;

public sealed class ExportDialogService : IExportDialogService
{
    public ProjectExportDialogResult? ShowDialog()
    {
        var dialog = new ExportProjectsDialog
        {
            Owner = Application.Current.MainWindow
        };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }
}
