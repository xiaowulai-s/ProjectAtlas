using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Infrastructure.Scanning;

public sealed class ProjectScanner : IProjectScanner
{
    private static readonly string[] MarkerFileNames =
    [
        ".git",
        "package.json",
        "pyproject.toml",
        "Cargo.toml",
        "pom.xml",
        "build.gradle",
        "build.gradle.kts",
        "go.mod",
        "composer.json"
    ];

    private static readonly string[] MarkerFilePatterns =
    [
        "*.sln",
        "*.csproj",
        "*.fsproj",
        "*.vbproj"
    ];

    private readonly ProjectDescriptionExtractor _descriptionExtractor = new();
    private readonly IGitInfoReader _gitInfoReader;

    public ProjectScanner(IGitInfoReader gitInfoReader)
    {
        _gitInfoReader = gitInfoReader;
    }

    public Task<RootScanResult> ScanRootAsync(
        ProjectRoot root,
        IReadOnlyList<IgnoreRule> ignoreRules,
        IProgress<ProjectScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(
            () => ScanRoot(root, ignoreRules, progress, cancellationToken),
            cancellationToken);
    }

    private RootScanResult ScanRoot(
        ProjectRoot root,
        IReadOnlyList<IgnoreRule> ignoreRules,
        IProgress<ProjectScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var result = new RootScanResult
        {
            RootId = root.Id,
            RootPath = root.Path,
            ScannedAt = DateTimeOffset.Now,
            IsAvailable = Directory.Exists(root.Path)
        };

        if (!result.IsAvailable)
        {
            result.ErrorMessage = "Root directory is not available.";
            return result;
        }

        var matcher = new IgnoreMatcher(ignoreRules, root.Id);
        var projectDirectories = EnumerateImmediateDirectories(root.Path, matcher)
            .OrderBy(directory => directory.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var scanner = new ScannerContext(
            root,
            matcher,
            _descriptionExtractor,
            _gitInfoReader,
            progress,
            projectDirectories.Count,
            cancellationToken);

        try
        {
            foreach (var directory in projectDirectories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                scanner.ProcessedProjects++;
                progress?.Report(new ProjectScanProgress(
                    "Scanning projects",
                    scanner.ProcessedProjects,
                    projectDirectories.Count,
                    directory.Name));

                var projectMatcher = new IgnoreMatcher(
                    ignoreRules,
                    root.Id,
                    Path.GetRelativePath(root.Path, directory.FullName));
                result.Projects.Add(scanner.ScanProject(
                    directory.FullName,
                    null,
                    ProjectKind.Project,
                    projectMatcher));
                foreach (var subproject in scanner.DiscoverSubprojects(
                             directory.FullName,
                             directory.FullName,
                             projectMatcher))
                {
                    result.Projects.Add(scanner.ScanProject(
                        subproject.Path,
                        subproject.ParentPath,
                        ProjectKind.Subproject,
                        new IgnoreMatcher(
                            ignoreRules,
                            root.Id,
                            Path.GetRelativePath(root.Path, subproject.Path))));
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            result.IsAvailable = false;
            result.ErrorMessage = exception.Message;
        }

        return result;
    }

    private static IEnumerable<DirectoryInfo> EnumerateImmediateDirectories(
        string directory,
        IgnoreMatcher matcher)
    {
        IEnumerable<string> paths;
        try
        {
            paths = Directory.EnumerateDirectories(directory);
        }
        catch
        {
            yield break;
        }

        foreach (var path in paths)
        {
            var info = new DirectoryInfo(path);
            if (IsHiddenOrSystem(info) || IsReparsePoint(info))
            {
                continue;
            }

            var relativePath = Path.GetRelativePath(directory, path);
            if (matcher.IsIgnored(relativePath, true))
            {
                continue;
            }

            yield return info;
        }
    }

    private sealed class ScannerContext
    {
        private readonly ProjectRoot _root;
        private readonly IgnoreMatcher _matcher;
        private readonly ProjectDescriptionExtractor _descriptionExtractor;
        private readonly IGitInfoReader _gitInfoReader;
        private readonly IProgress<ProjectScanProgress>? _progress;
        private readonly int _totalProjects;
        private readonly CancellationToken _cancellationToken;

        public int ProcessedProjects { get; set; }

        public ScannerContext(
            ProjectRoot root,
            IgnoreMatcher matcher,
            ProjectDescriptionExtractor descriptionExtractor,
            IGitInfoReader gitInfoReader,
            IProgress<ProjectScanProgress>? progress,
            int totalProjects,
            CancellationToken cancellationToken)
        {
            _root = root;
            _matcher = matcher;
            _descriptionExtractor = descriptionExtractor;
            _gitInfoReader = gitInfoReader;
            _progress = progress;
            _totalProjects = totalProjects;
            _cancellationToken = cancellationToken;
        }

        public ProjectScanResult ScanProject(
            string projectPath,
            string? parentPath,
            ProjectKind kind,
            IgnoreMatcher matcher)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var folderEntries = BuildFolderEntries(projectPath, matcher, _cancellationToken);
            var extraction = _descriptionExtractor.Extract(projectPath, folderEntries);

            return new ProjectScanResult
            {
                Name = new DirectoryInfo(projectPath).Name,
                Path = projectPath,
                ParentPath = parentPath,
                Kind = kind,
                Extraction = extraction,
                Git = _gitInfoReader.Read(projectPath),
                FolderEntries = folderEntries,
                FolderCount = folderEntries.Count(entry => entry.IsDirectory),
                FileCount = folderEntries.Count(entry => !entry.IsDirectory)
            };
        }

        public IEnumerable<SubprojectCandidate> DiscoverSubprojects(
            string projectPath,
            string nearestProjectPath,
            IgnoreMatcher matcher)
        {
            foreach (var child in EnumerateImmediateDirectories(projectPath, matcher)
                         .OrderBy(directory => directory.Name, StringComparer.OrdinalIgnoreCase))
            {
                _cancellationToken.ThrowIfCancellationRequested();
                var childContainsMarker = ContainsProjectMarker(child.FullName);
                var nextNearestProject = childContainsMarker ? child.FullName : nearestProjectPath;

                if (childContainsMarker)
                {
                    yield return new SubprojectCandidate(child.FullName, nearestProjectPath);
                }

                foreach (var nested in DiscoverSubprojects(child.FullName, nextNearestProject, matcher))
                {
                    yield return nested;
                }
            }
        }

        private static bool ContainsProjectMarker(string directory)
        {
            foreach (var marker in MarkerFileNames)
            {
                var filePath = Path.Combine(directory, marker);
                if (File.Exists(filePath) || Directory.Exists(filePath))
                {
                    return true;
                }
            }

            foreach (var pattern in MarkerFilePatterns)
            {
                try
                {
                    if (Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).Any())
                    {
                        return true;
                    }
                }
                catch
                {
                    // Ignore inaccessible subdirectories and keep scanning.
                }
            }

            return false;
        }

        private static List<FolderEntry> BuildFolderEntries(
            string projectPath,
            IgnoreMatcher matcher,
            CancellationToken cancellationToken)
        {
            var entries = new List<FolderEntry>();
            AddDirectoryEntries(projectPath, projectPath, matcher, entries, cancellationToken);
            return entries;
        }

        private static void AddDirectoryEntries(
            string projectRoot,
            string currentDirectory,
            IgnoreMatcher matcher,
            List<FolderEntry> entries,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            foreach (var directoryPath in SafeEnumerateDirectories(currentDirectory))
            {
                var directory = new DirectoryInfo(directoryPath);
                if (IsHiddenOrSystem(directory))
                {
                    continue;
                }

                var relativePath = Path.GetRelativePath(projectRoot, directoryPath);
                var depth = relativePath.Count(character => character is '/' or '\\') + 1;
                var ignored = matcher.IsIgnored(relativePath, true);
                var reparsePoint = IsReparsePoint(directory);

                entries.Add(new FolderEntry
                {
                    RelativePath = relativePath,
                    Name = directory.Name,
                    IsDirectory = true,
                    ModifiedAt = TryGetLastWriteTime(directory),
                    IsIgnored = ignored,
                    IsReparsePoint = reparsePoint,
                    Depth = depth
                });

                if (!ignored && !reparsePoint)
                {
                    AddDirectoryEntries(
                        projectRoot,
                        directoryPath,
                        matcher,
                        entries,
                        cancellationToken);
                }
            }

            foreach (var filePath in SafeEnumerateFiles(currentDirectory))
            {
                var file = new FileInfo(filePath);
                if (IsHiddenOrSystem(file))
                {
                    continue;
                }

                var relativePath = Path.GetRelativePath(projectRoot, filePath);
                var depth = relativePath.Count(character => character is '/' or '\\') + 1;
                var ignored = matcher.IsIgnored(relativePath, false);
                entries.Add(new FolderEntry
                {
                    RelativePath = relativePath,
                    Name = file.Name,
                    IsDirectory = false,
                    Size = TryGetLength(file),
                    ModifiedAt = TryGetLastWriteTime(file),
                    IsIgnored = ignored,
                    IsReparsePoint = IsReparsePoint(file),
                    Depth = depth
                });
            }
        }

        private static IEnumerable<string> SafeEnumerateDirectories(string directory)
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

        private static IEnumerable<string> SafeEnumerateFiles(string directory)
        {
            try
            {
                return Directory.EnumerateFiles(directory)
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch
            {
                return [];
            }
        }
    }

    private sealed record SubprojectCandidate(string Path, string ParentPath);

    private static bool IsHiddenOrSystem(FileSystemInfo info)
    {
        try
        {
            return info.Attributes.HasFlag(FileAttributes.Hidden) ||
                   info.Attributes.HasFlag(FileAttributes.System);
        }
        catch
        {
            return true;
        }
    }

    private static bool IsReparsePoint(FileSystemInfo info)
    {
        try
        {
            return info.Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch
        {
            return true;
        }
    }

    private static DateTimeOffset? TryGetLastWriteTime(FileSystemInfo info)
    {
        try
        {
            return new DateTimeOffset(info.LastWriteTime);
        }
        catch
        {
            return null;
        }
    }

    private static long TryGetLength(FileInfo info)
    {
        try
        {
            return info.Length;
        }
        catch
        {
            return 0;
        }
    }
}
