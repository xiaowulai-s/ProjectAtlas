using System.Runtime.InteropServices;
using System.IO;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ProjectAtlas.App.Services;

public sealed class ProjectIconService : IProjectIconService
{
    private static readonly string[] PreferredExecutableNames =
    [
        "ProjectAtlas.exe",
        "app.exe",
        "main.exe",
        "server.exe"
    ];

    private readonly ImageSource _fallbackIcon;
    private readonly ConcurrentDictionary<string, ImageSource> _cache =
        new(StringComparer.OrdinalIgnoreCase);

    public ProjectIconService()
    {
        _fallbackIcon = LoadApplicationIcon();
    }

    public ImageSource DefaultIcon => _fallbackIcon;

    public ImageSource GetProjectIcon(string projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            return _fallbackIcon;
        }

        var normalizedPath = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(projectPath));
        return _cache.GetOrAdd(normalizedPath, LoadProjectIcon);
    }

    private ImageSource LoadProjectIcon(string projectPath)
    {
        var executable = FindProjectExecutable(projectPath);
        if (executable is not null)
        {
            var icon = TryLoadIcon(executable);
            if (icon is not null)
            {
                return icon;
            }
        }

        return _fallbackIcon;
    }

    private static string? FindProjectExecutable(string projectPath)
    {
        if (!Directory.Exists(projectPath))
        {
            return null;
        }

        try
        {
            var candidates = new List<string>();
            var directories = new Stack<(string Path, int Depth)>();
            directories.Push((projectPath, 0));
            var visitedDirectories = 0;
            const int maxDepth = 2;
            const int maxDirectories = 80;

            while (directories.Count > 0 && visitedDirectories < maxDirectories)
            {
                var (currentDirectory, depth) = directories.Pop();
                visitedDirectories++;
                try
                {
                    candidates.AddRange(Directory.EnumerateFiles(
                        currentDirectory,
                        "*.exe",
                        SearchOption.TopDirectoryOnly));
                }
                catch
                {
                    // Ignore inaccessible directories and keep looking in bounded scope.
                }

                if (depth >= maxDepth)
                {
                    continue;
                }

                foreach (var child in EnumerateChildDirectories(currentDirectory))
                {
                    if (!IsIgnoredDirectoryName(Path.GetFileName(child)))
                    {
                        directories.Push((child, depth + 1));
                    }
                }
            }

            return candidates
                .Where(path => !IsIgnoredPath(path))
                .OrderBy(path => GetExecutablePriority(Path.GetFileName(path)))
                .ThenBy(path => path.Length)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static int GetExecutablePriority(string fileName)
    {
        var index = Array.FindIndex(
            PreferredExecutableNames,
            name => string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index : PreferredExecutableNames.Length;
    }

    private static IEnumerable<string> EnumerateChildDirectories(string directory)
    {
        try
        {
            return Directory.EnumerateDirectories(directory)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static bool IsIgnoredDirectoryName(string? name) =>
        string.IsNullOrWhiteSpace(name) ||
        name.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith('.') ||
        name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("venv", StringComparison.OrdinalIgnoreCase) ||
        name.Equals(".venv", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("__pycache__", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("packages", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("site-packages", StringComparison.OrdinalIgnoreCase) ||
        name.Equals(".legacy-backup", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("samples", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("examples", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("tests", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("test", StringComparison.OrdinalIgnoreCase);

    private static bool IsIgnoredPath(string path) =>
        path.Contains(@"\node_modules\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\.git\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\target\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\dist\", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(@"\build\", StringComparison.OrdinalIgnoreCase);

    private static ImageSource? TryLoadIcon(string executablePath)
    {
        var handle = ExtractIcon(IntPtr.Zero, executablePath, 0);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(32, 32));
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static ImageSource LoadApplicationIcon()
    {
        try
        {
            var image = new BitmapImage(new Uri(
                "pack://application:,,,/ProjectAtlas;component/Assets/projectatlas-app-icon-32.png",
                UriKind.Absolute));
            image.Freeze();
            return image;
        }
        catch
        {
            return new DrawingImage();
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr ExtractIcon(IntPtr hInst, string lpszExeFileName, int nIconIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
