using System.Collections.ObjectModel;

namespace ProjectAtlas.App.ViewModels;

public sealed class ProjectTreeNodeViewModel
{
    public ProjectTreeNodeViewModel(
        string name,
        string subtitle,
        ProjectItemViewModel? project = null)
    {
        Name = name;
        Subtitle = subtitle;
        Project = project;
    }

    public string Name { get; }

    public string Subtitle { get; }

    public ProjectItemViewModel? Project { get; }

    public ObservableCollection<ProjectTreeNodeViewModel> Children { get; } = [];

    public bool IsRoot => Project is null;

    public string IconGlyph => IsRoot ? "\uE8B7" : "\uE7B8";

    public bool IsExpanded { get; set; } = true;
}
