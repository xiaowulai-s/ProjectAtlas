using System.Text.RegularExpressions;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Infrastructure.Scanning;

public sealed class ProgressSignalScanner
{
    private static readonly HashSet<string> SourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".fs", ".vb", ".py", ".js", ".jsx", ".ts", ".tsx", ".vue", ".svelte",
        ".java", ".kt", ".kts", ".go", ".rs", ".c", ".h", ".cpp", ".hpp", ".tsx",
        ".html", ".css", ".scss", ".sql", ".sh", ".ps1", ".bat", ".cmd", ".md"
    };

    private static readonly string[] IgnoredDirectories =
    [
        ".git", "node_modules", "venv", ".venv", "__pycache__", "build", "dist",
        "bin", "obj", "target", ".idea", ".vs", ".next", ".nuxt", "coverage",
        ".cache", "cache", ".pytest_cache", ".mypy_cache", "packages", "site-packages",
        ".legacy-backup", "samples", "examples", "tests", "test"
    ];

    private static readonly Regex TodoRegex = new(
        @"\bTODO\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex FixmeRegex = new(
        @"\bFIXME\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] IgnoredDirectoryPrefixes =
    [
        ".", "node_modules", "venv", "dist", "build", "out", "coverage",
        "__pycache__", "bin", "obj", "target"
    ];

    public (int TodoCount, int FixmeCount) ScanTodoCounts(string projectPath)
    {
        if (!Directory.Exists(projectPath))
        {
            return (0, 0);
        }

        var todo = 0;
        var fixme = 0;
        var filesScanned = 0;
        var directories = new Stack<(string Path, int Depth)>();
        directories.Push((projectPath, 0));

        while (directories.Count > 0 && filesScanned < 120)
        {
            var (current, depth) = directories.Pop();
            try
            {
                foreach (var file in Directory.EnumerateFiles(current)
                             .Where(IsSourceFile)
                             .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                {
                    if (filesScanned >= 120)
                    {
                        break;
                    }

                    filesScanned++;
                    try
                    {
                        var info = new FileInfo(file);
                        if (info.Length > 512 * 1024)
                        {
                            continue;
                        }

                        var text = File.ReadAllText(file);
                        todo += TodoRegex.Matches(text).Count;
                        fixme += FixmeRegex.Matches(text).Count;
                    }
                    catch
                    {
                        // Ignore unreadable files.
                    }
                }

                if (depth >= 4)
                {
                    continue;
                }

                foreach (var directory in Directory.EnumerateDirectories(current))
                {
                    var name = Path.GetFileName(directory);
                    if (!IgnoredDirectories.Contains(name, StringComparer.OrdinalIgnoreCase) &&
                        !IgnoredDirectoryPrefixes.Any(prefix =>
                            name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                    {
                        directories.Push((directory, depth + 1));
                    }
                }
            }
            catch
            {
                // Ignore inaccessible directories.
            }
        }

        return (todo, fixme);
    }

    private static bool IsSourceFile(string path) =>
        SourceExtensions.Contains(Path.GetExtension(path));
}
