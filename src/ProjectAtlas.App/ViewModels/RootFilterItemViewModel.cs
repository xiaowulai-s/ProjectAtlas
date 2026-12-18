using CommunityToolkit.Mvvm.ComponentModel;

namespace ProjectAtlas.App.ViewModels;

public sealed class RootFilterItemViewModel : ObservableObject
{
    public RootFilterItemViewModel(
        Guid? rootId,
        string name,
        string path,
        string subtitle,
        bool isAvailable,
        int projectCount)
    {
        RootId = rootId;
        Name = name;
        Path = path;
        Subtitle = subtitle;
        IsAvailable = isAvailable;
        ProjectCount = projectCount;
    }

    public Guid? RootId { get; }

    public string Name { get; }

    public string Path { get; }

    public bool HasPath => !string.IsNullOrWhiteSpace(Path);

    public string PathDisplay => Path;

    public string Subtitle { get; private set; }

    public bool IsAvailable { get; private set; }

    public int ProjectCount { get; private set; }

    public string CountDisplay => $"{ProjectCount} 个项目";

    public bool IsAll => RootId is null;

    public bool CanRemove => !IsAll;

    public void UpdateStatus(bool isAvailable, string subtitle, int projectCount)
    {
        IsAvailable = isAvailable;
        Subtitle = subtitle;
        ProjectCount = projectCount;
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(ProjectCount));
        OnPropertyChanged(nameof(CountDisplay));
    }
}
