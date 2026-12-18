using System.Windows.Media;

namespace ProjectAtlas.App.Services;

public interface IProjectIconService
{
    ImageSource DefaultIcon { get; }

    ImageSource GetProjectIcon(string projectPath);
}
