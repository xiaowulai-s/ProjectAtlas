using CommunityToolkit.Mvvm.ComponentModel;

namespace ProjectAtlas.App.ViewModels;

public partial class NewProjectSelectionItem : ObservableObject
{
    public NewProjectSelectionItem(
        string name,
        string path,
        bool isSubproject,
        bool isSelected)
    {
        Name = name;
        Path = path;
        IsSubproject = isSubproject;
        _isSelected = isSelected;
    }

    public string Name { get; }

    public string Path { get; }

    public bool IsSubproject { get; }

    public string KindLabel => IsSubproject ? "子工程" : "主工程";

    [ObservableProperty]
    private bool _isSelected;
}
