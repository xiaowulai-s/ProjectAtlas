using System.Collections.ObjectModel;
using System.IO;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.ViewModels;

public sealed class FolderNodeViewModel
{
    public string Name { get; init; } = string.Empty;

    public string RelativePath { get; init; } = string.Empty;

    public bool IsDirectory { get; init; }

    public bool IsIgnored { get; init; }

    public bool IsReparsePoint { get; init; }

    public string SizeDisplay { get; init; } = string.Empty;

    public string IconGlyph => IsDirectory ? "\uE8B7" : "\uE8A5";

    public ObservableCollection<FolderNodeViewModel> Children { get; } = [];

    public static ObservableCollection<FolderNodeViewModel> Build(IReadOnlyList<FolderEntry> entries)
    {
        var roots = new ObservableCollection<FolderNodeViewModel>();
        var directories = new Dictionary<string, FolderNodeViewModel>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries
                     .OrderBy(item => item.Depth)
                     .ThenBy(item => item.IsDirectory ? 0 : 1)
                     .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
        {
            var node = new FolderNodeViewModel
            {
                Name = entry.Name,
                RelativePath = entry.RelativePath,
                IsDirectory = entry.IsDirectory,
                IsIgnored = entry.IsIgnored,
                IsReparsePoint = entry.IsReparsePoint,
                SizeDisplay = entry.IsDirectory ? string.Empty : FormatSize(entry.Size)
            };

            var parentRelativePath = Path.GetDirectoryName(entry.RelativePath);
            if (!string.IsNullOrWhiteSpace(parentRelativePath) &&
                directories.TryGetValue(parentRelativePath, out var parent))
            {
                parent.Children.Add(node);
            }
            else
            {
                roots.Add(node);
            }

            if (entry.IsDirectory && !entry.IsIgnored)
            {
                directories[entry.RelativePath] = node;
            }
        }

        return roots;
    }

    private static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var value = (double)bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:0.#} {units[unit]}";
    }
}
