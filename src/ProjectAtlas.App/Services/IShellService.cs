namespace ProjectAtlas.App.Services;

public interface IShellService
{
    void OpenFolder(string path);

    void RevealFolder(string path);

    void OpenUrl(string url);
}
