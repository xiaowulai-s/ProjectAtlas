using System.Windows;
using ProjectAtlas.App.Views;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.Services;

public sealed class BatchMetadataDialogService : IBatchMetadataDialogService
{
    public BatchMetadataDialogResult? ShowDialog(int projectCount)
    {
        var dialog = new BatchMetadataDialog(projectCount)
        {
            Owner = Application.Current.MainWindow
        };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }
}
