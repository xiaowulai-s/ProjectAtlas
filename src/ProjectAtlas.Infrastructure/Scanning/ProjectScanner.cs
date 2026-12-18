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
        "composer.json",
        "requirements.txt",
        "environment.yml",
        "Dockerfile",
        "docker-compose.yml",
        "docker-compose.yaml",
        "Makefile"
    ];

    private static readonly string[] MarkerFilePatterns =
    [
        "*.sln",
        "*.csproj",
        "*.fsproj",
        "*.vbproj"
    ];

    private const int MaxSubprojectDepth = 1;

    private static readonly HashSet<string> NonProjectDirectoryNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "docs", "doc", "documentation", "storage", "logs", "log", "tmp", "temp",
            "artifacts", "public", "static", "assets", "resources", "config", "configs",
            "scripts", "tools", "workspace", "workspaces", "examples", "example", "samples",
            "sample", "demos", "demo", "tests", "test", "fixtures", "mocks", "benchmarks",
            "packages", "site-packages", "node_modules", "vendor", "third_party", "third-party",
            "dist", "build", "out", "target", "bin", "obj", "coverage", "cache", "caches",
            "src", "source", "sources", "apps", "backend", "frontend", "server", "client",
            "web", "api", "ui", "shared", "common", "core", "infrastructure", "domain",
            "migrations", "database", "data", "models", "services", "controllers", "routes",
            "components", "pages", "views", "styles", "themes", "locales", "i18n",
            "templates", "plugins", "extensions", "features", "layouts", "hooks",
            "utils", "helpers", "lib", "libs", "include", "includes", "internal", "cmd",
            "deploy", "deployment", "k8s", "helm", "infra", "infrastructure", "ci", "cd",
            "docker", "images", "media", "uploads", "downloads", "releases", "release",
            "backup", "backups", ".git", ".github", ".vscode", ".idea", ".vs", ".claude",
            ".codex", ".agents", ".cursor", ".pytest_cache", ".mypy_cache", ".ruff_cache",
            ".next", ".nuxt", ".cache", ".turbo", ".venv", "venv", "__pycache__",
            "module"
        };

    private readonly ProjectDescriptionExtractor _descriptionExtractor = new();
    private static readonly ProgressSignalScanner ProgressSignalScanner = new();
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
        return ScanRootAsync(
            root,
            ignoreRules,
            cachedSignatures: null,
            forceFullScan: true,
            progress,
            cancellationToken);
    }

    public Task<RootScanResult> ScanRootAsync(
        ProjectRoot root,
        IReadOnlyList<IgnoreRule> ignoreRules,
        IReadOnlyDictionary<string, string>? cachedSignatures,
        bool forceFullScan,
        IProgress<ProjectScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(
            () => ScanRoot(
                root,
                ignoreRules,
                cachedSignatures,
                forceFullScan,
                progress,
                cancellationToken),
            cancellationToken);
    }

    private RootScanResult ScanRoot(
        ProjectRoot root,
        IReadOnlyList<IgnoreRule> ignoreRules,
        IReadOnlyDictionary<string, string>? cachedSignatures,
        bool forceFullScan,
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
            .Where(directory => IsProjectDirectory(directory.FullName))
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
                    projectMatcher,
                    cachedSignatures,
                    forceFullScan,
                    result));
                foreach (var subproject in scanner.DiscoverSubprojects(
                             directory.FullName,
                             directory.FullName,
                             projectMatcher,
                             0))
                {
                    result.Projects.Add(scanner.ScanProject(
                        subproject.Path,
                        subproject.ParentPath,
                        ProjectKind.Subproject,
                        new IgnoreMatcher(
                            ignoreRules,
                            root.Id,
                            Path.GetRelativePath(root.Path, subproject.Path)),
                        cachedSignatures,
                        forceFullScan,
                        result));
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

    private static bool IsProjectDirectory(string directory)
    {
        if (ScannerContext.ContainsProjectMarker(directory))
        {
            return true;
        }

        try
        {
            return Directory
                .EnumerateFiles(directory, "README*", SearchOption.TopDirectoryOnly)
                .Any();
        }
        catch
        {
            return false;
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
            IgnoreMatcher matcher,
            IReadOnlyDictionary<string, string>? cachedSignatures,
            bool forceFullScan,
            RootScanResult rootResult)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var signature = ProjectScanSignature.Compute(projectPath);
            if (!forceFullScan &&
                cachedSignatures is not null &&
                cachedSignatures.TryGetValue(projectPath, out var cachedSignature) &&
                string.Equals(cachedSignature, signature, StringComparison.Ordinal))
            {
                rootResult.ReusedProjects++;
                return new ProjectScanResult
                {
                    Name = new DirectoryInfo(projectPath).Name,
                    Path = projectPath,
                    ParentPath = parentPath,
                    Kind = kind,
                    ScanSignature = signature,
                    IsUnchanged = true
                };
            }

            rootResult.ScannedProjects++;
            var folderEntries = BuildFolderEntries(projectPath, matcher, _cancellationToken);
            var extraction = _descriptionExtractor.Extract(projectPath, folderEntries);
            var git = _gitInfoReader.Read(projectPath);
            var (todoCount, fixmeCount) = ProgressSignalScanner.ScanTodoCounts(projectPath);
            var progressSignal = ProjectProgressCalculator.BuildSignal(
                Guid.Empty,
                projectPath,
                git,
                git.IsDirty ? 1 : 0,
                git.IsDirty ? 1 : 0,
                todoCount,
                fixmeCount);

            return new ProjectScanResult
            {
                Name = new DirectoryInfo(projectPath).Name,
                Path = projectPath,
                ParentPath = parentPath,
                Kind = kind,
                Extraction = extraction,
                Git = git,
                ProgressSignal = progressSignal,
                FolderEntries = folderEntries,
                FolderCount = folderEntries.Count(entry => entry.IsDirectory),
                FileCount = folderEntries.Count(entry => !entry.IsDirectory),
                ScanSignature = signature
            };
        }

        public IEnumerable<SubprojectCandidate> DiscoverSubprojects(
            string projectPath,
            string nearestProjectPath,
            IgnoreMatcher matcher,
            int depth)
        {
            if (depth > MaxSubprojectDepth)
            {
                yield break;
            }

            foreach (var child in EnumerateImmediateDirectories(projectPath, matcher)
                         .OrderBy(directory => directory.Name, StringComparer.OrdinalIgnoreCase))
            {
                _cancellationToken.ThrowIfCancellationRequested();
                if (IsStructuralDirectory(child))
                {
                    continue;
                }

                var childContainsMarker = IsExplicitSubproject(child);
                var nextNearestProject = childContainsMarker ? child.FullName : nearestProjectPath;

                if (childContainsMarker)
                {
                    yield return new SubprojectCandidate(child.FullName, nearestProjectPath);
                }

                foreach (var nested in DiscoverSubprojects(
                             child.FullName,
                             nextNearestProject,
                             matcher,
                             depth + 1))
                {
                    yield return nested;
                }
            }
        }

        public static bool ContainsProjectMarker(string directory)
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

        private static bool IsExplicitSubproject(DirectoryInfo directory)
        {
            if (IsStructuralDirectory(directory) ||
                directory.Name.StartsWith('.') ||
                directory.Name.EndsWith("-cache", StringComparison.OrdinalIgnoreCase) ||
                directory.Name.EndsWith("_cache", StringComparison.OrdinalIgnoreCase) ||
                directory.Name.EndsWith("-backup", StringComparison.OrdinalIgnoreCase) ||
                directory.Name.EndsWith("_backup", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (Directory.Exists(Path.Combine(directory.FullName, ".git")))
            {
                return true;
            }

            var hasManifest = MarkerFileNames
                .Where(marker => marker != ".git" &&
                                 !string.Equals(marker, "README.md", StringComparison.OrdinalIgnoreCase))
                .Any(marker => File.Exists(Path.Combine(directory.FullName, marker)));
            var hasSolution = MarkerFilePatterns.Any(pattern =>
                {
                    try
                    {
                        return Directory.EnumerateFiles(
                                directory.FullName,
                                pattern,
                                SearchOption.TopDirectoryOnly)
                            .Any();
                    }
                    catch
                    {
                        return false;
                    }
                });
            if (!hasManifest && !hasSolution)
            {
                return false;
            }

            return true;
        }

        private static bool IsStructuralDirectory(DirectoryInfo directory) =>
            NonProjectDirectoryNames.Contains(directory.Name) ||
            directory.Name.Equals("engine", StringComparison.OrdinalIgnoreCase) ||
            directory.Name.Equals("pc", StringComparison.OrdinalIgnoreCase) ||
            directory.Name.Equals("web-ui", StringComparison.OrdinalIgnoreCase);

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
