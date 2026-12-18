using System.Security.Cryptography;
using System.Text;

namespace ProjectAtlas.Infrastructure.Scanning;

public static class ProjectScanSignature
{
    private static readonly string[] MarkerNames =
    [
        ".git",
        "package.json",
        "pyproject.toml",
        "Cargo.toml",
        "pom.xml",
        "build.gradle",
        "build.gradle.kts",
        "go.mod",
        "composer.json",
        "README.md",
        "README.txt"
    ];

    private static readonly string[] MarkerExtensions =
    [
        ".sln",
        ".csproj",
        ".fsproj",
        ".vbproj"
    ];

    public static string Compute(string projectPath)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, projectPath);

        try
        {
            var root = new DirectoryInfo(projectPath);
            if (!root.Exists)
            {
                Append(hash, "missing");
                return Convert.ToHexString(hash.GetHashAndReset());
            }

            Append(hash, root.LastWriteTimeUtc.Ticks.ToString());
            var gitPath = Path.Combine(projectPath, ".git");
            Append(hash, Directory.Exists(gitPath) ? "git" : File.Exists(gitPath) ? "git-file" : "no-git");
            foreach (var directory in Directory
                         .EnumerateDirectories(projectPath)
                         .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                var info = new DirectoryInfo(directory);
                if (IsIgnoredDirectory(info.Name))
                {
                    continue;
                }

                Append(hash, "D");
                Append(hash, info.Name);
                Append(hash, info.LastWriteTimeUtc.Ticks.ToString());
            }

            foreach (var file in Directory
                         .EnumerateFiles(projectPath)
                         .Where(path => IsSignatureFile(Path.GetFileName(path)))
                         .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                var info = new FileInfo(file);
                Append(hash, "F");
                Append(hash, info.Name);
                Append(hash, info.Length.ToString());
                Append(hash, info.LastWriteTimeUtc.Ticks.ToString());
            }

            if (Directory.Exists(gitPath))
            {
                var gitDirectory = gitPath;
                foreach (var gitFile in new[] { "HEAD", "index" })
                {
                    var path = Path.Combine(gitDirectory, gitFile);
                    if (!File.Exists(path))
                    {
                        continue;
                    }

                    var info = new FileInfo(path);
                    Append(hash, "G");
                    Append(hash, gitFile);
                    Append(hash, info.Length.ToString());
                    Append(hash, info.LastWriteTimeUtc.Ticks.ToString());
                }
            }
        }
        catch
        {
            Append(hash, "unreadable");
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static bool IsSignatureFile(string fileName)
    {
        if (MarkerNames.Contains(fileName, StringComparer.OrdinalIgnoreCase) ||
            fileName.StartsWith("README", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return MarkerExtensions.Contains(
            Path.GetExtension(fileName),
            StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsIgnoredDirectory(string name) =>
        name.StartsWith('.') ||
        name is ".git" or "node_modules" or "venv" or ".venv" or "__pycache__" or
            "build" or "dist" or "bin" or "obj" or "target" or ".idea" or ".vs" or
            ".next" or ".nuxt" or "coverage" or ".cache" or "cache" or
            ".pytest_cache" or ".mypy_cache" or "packages" or "site-packages" or
            ".legacy-backup" or "samples" or "sample" or "examples" or "example" or
            "demos" or "demo" or "tests" or "test";

    private static void Append(IncrementalHash hash, string value)
    {
        hash.AppendData(Encoding.UTF8.GetBytes(value));
        hash.AppendData([0]);
    }
}
