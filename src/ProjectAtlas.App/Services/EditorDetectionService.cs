using System.Diagnostics;
using System.IO;

namespace ProjectAtlas.App.Services;

public sealed class EditorDetectionService : IEditorService
{
    private static readonly (string Name, string RelativePath)[] KnownEditors =
    [
        ("Visual Studio Code", @"Programs\Microsoft VS Code\Code.exe"),
        ("Cursor", @"Programs\cursor\Cursor.exe"),
        ("Notepad++", @"Notepad++\notepad++.exe"),
        ("Sublime Text", @"Sublime Text\sublime_text.exe")
    ];

    public IReadOnlyList<DetectedEditor> DetectEditors()
    {
        var results = new List<DetectedEditor>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        foreach (var (name, relativePath) in KnownEditors)
        {
            var bases = new[] { localAppData, programFiles };
            foreach (var basePath in bases)
            {
                AddIfExists(results, seen, name, Path.Combine(basePath, relativePath));
            }
        }

        foreach (var executableName in new[]
                 {
                     "code.exe",
                     "code-insiders.exe",
                     "cursor.exe",
                     "devenv.exe",
                     "rider64.exe",
                     "pycharm64.exe",
                     "idea64.exe",
                     "webstorm64.exe",
                     "notepad++.exe"
                 })
        {
            var path = FindOnPath(executableName);
            if (path is not null)
            {
                AddIfExists(results, seen, Path.GetFileNameWithoutExtension(path), path);
            }
        }

        var visualStudio = FindVisualStudio();
        if (visualStudio is not null)
        {
            AddIfExists(results, seen, "Visual Studio", visualStudio);
        }

        return results
            .OrderBy(editor => editor.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public DetectedEditor CreateCustomEditor(string executablePath)
    {
        var fullPath = Path.GetFullPath(executablePath.Trim().Trim('"'));
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Editor executable was not found.", fullPath);
        }

        return new DetectedEditor(
            $"{Path.GetFileNameWithoutExtension(fullPath)} (custom)",
            fullPath);
    }

    public void Open(string projectPath, DetectedEditor editor)
    {
        if (!Directory.Exists(projectPath))
        {
            throw new DirectoryNotFoundException($"Directory does not exist: {projectPath}");
        }

        if (!File.Exists(editor.ExecutablePath))
        {
            throw new FileNotFoundException("Editor executable was not found.", editor.ExecutablePath);
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = editor.ExecutablePath,
            Arguments = $"\"{projectPath}\"",
            WorkingDirectory = Path.GetDirectoryName(projectPath) ?? projectPath,
            UseShellExecute = false
        });
    }

    private static void AddIfExists(
        ICollection<DetectedEditor> editors,
        ISet<string> seen,
        string name,
        string path)
    {
        if (!File.Exists(path) || !seen.Add(Path.GetFullPath(path)))
        {
            return;
        }

        editors.Add(new DetectedEditor(name, Path.GetFullPath(path)));
    }

    private static string? FindOnPath(string executableName)
    {
        var pathValue = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathValue))
        {
            return null;
        }

        foreach (var directory in pathValue.Split(Path.PathSeparator))
        {
            try
            {
                var candidate = Path.Combine(directory.Trim(), executableName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch
            {
                // Ignore malformed PATH entries.
            }
        }

        return null;
    }

    private static string? FindVisualStudio()
    {
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var vswhere = Path.Combine(programFilesX86, "Microsoft Visual Studio", "Installer", "vswhere.exe");
        if (!File.Exists(vswhere))
        {
            return null;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = vswhere,
                Arguments = "-latest -products * -property productPath",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(3000);
            return File.Exists(output) ? output : null;
        }
        catch
        {
            return null;
        }
    }
}
