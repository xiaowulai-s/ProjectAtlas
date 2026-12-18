using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.Services;

public interface IBatchMetadataDialogService
{
    BatchMetadataDialogResult? ShowDialog(int projectCount);
}
