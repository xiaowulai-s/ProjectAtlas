using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Markdig;
using ProjectAtlas.Core.Domain;
using Tomlyn;
using Tomlyn.Model;

namespace ProjectAtlas.Infrastructure.Scanning;

public sealed class ProjectDescriptionExtractor
{
    private static readonly string[] ReadmeNames =
    [
        "README.md",
        "README.MD",
        "readme.md",
        "Readme.md",
        "README.txt"
    ];

    private static readonly HashSet<string> EntryFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Program.cs",
        "App.xaml.cs",
        "main.py",
        "app.py",
        "manage.py",
        "index.js",
        "index.ts",
        "main.js",
        "main.ts",
        "server.js",
        "server.ts",
        "main.go",
        "Main.java",
        "Program.fs",
        "main.rs"
    };

    public ExtractedProjectInfo Extract(string projectPath, IReadOnlyList<FolderEntry> folderEntries)
    {
        var techStack = new List<string>();
        var scripts = new List<string>();
        var sourceFiles = new List<string>();
        var description = string.Empty;
        var readmeText = string.Empty;
        var readmeSource = FindFile(projectPath, ReadmeNames);

        if (readmeSource is not null)
        {
            sourceFiles.Add(Path.GetFileName(readmeSource));
            readmeText = ReadText(readmeSource);
            description = ExtractReadmeSummary(readmeText);
        }

        var packageJsonPath = Path.Combine(projectPath, "package.json");
        if (File.Exists(packageJsonPath))
        {
            sourceFiles.Add("package.json");
            ReadPackageJson(packageJsonPath, ref description, techStack, scripts);
        }

        var pyprojectPath = Path.Combine(projectPath, "pyproject.toml");
        if (File.Exists(pyprojectPath))
        {
            sourceFiles.Add("pyproject.toml");
            ReadPyproject(pyprojectPath, ref description, techStack, scripts);
        }

        var cargoPath = Path.Combine(projectPath, "Cargo.toml");
        if (File.Exists(cargoPath))
        {
            sourceFiles.Add("Cargo.toml");
            ReadCargo(cargoPath, ref description, techStack);
        }

        var pomPath = Path.Combine(projectPath, "pom.xml");
        if (File.Exists(pomPath))
        {
            sourceFiles.Add("pom.xml");
            ReadPom(pomPath, ref description, techStack);
        }

        var solutionFile = folderEntries.FirstOrDefault(entry =>
            !entry.IsDirectory &&
            entry.Depth == 1 &&
            Path.GetExtension(entry.Name).Equals(".sln", StringComparison.OrdinalIgnoreCase));
        if (solutionFile is not null)
        {
            sourceFiles.Add(solutionFile.Name);
            AddDistinct(techStack, ".NET");
            AddDistinct(techStack, "C#");
        }

        DetectTechFromFiles(folderEntries, techStack);

        var mainDirectories = folderEntries
            .Where(entry => entry.IsDirectory && entry.Depth == 1 && !entry.IsIgnored)
            .Select(entry => entry.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToList();

        var entryPoints = folderEntries
            .Where(entry => !entry.IsDirectory && !entry.IsIgnored)
            .Where(entry => entry.RelativePath.Count(character => character is '/' or '\\') <= 1)
            .Where(entry => EntryFileNames.Contains(Path.GetFileName(entry.Name)))
            .Select(entry => entry.RelativePath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToList();

        description = NormalizeWhitespace(description);
        if (description.Length == 0)
        {
            description = "未检测到 README 或工程配置中的描述，请手动补充。";
        }

        var featureText = ExtractFeatureSection(readmeText);
        var functionDescription = BuildFunctionDescription(
            featureText,
            techStack,
            scripts,
            entryPoints,
            mainDirectories);

        return new ExtractedProjectInfo
        {
            Description = description,
            FunctionDescription = functionDescription,
            TechStack = techStack,
            Scripts = scripts,
            EntryPoints = entryPoints,
            MainDirectories = mainDirectories,
            SourceFiles = sourceFiles.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Fingerprint = ComputeFingerprint(
                projectPath,
                readmeSource,
                sourceFiles,
                mainDirectories,
                entryPoints)
        };
    }

    private static void ReadPackageJson(
        string path,
        ref string description,
        List<string> techStack,
        List<string> scripts)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;

            if (string.IsNullOrWhiteSpace(description) &&
                root.TryGetProperty("description", out var descriptionElement) &&
                descriptionElement.ValueKind == JsonValueKind.String)
            {
                description = descriptionElement.GetString() ?? string.Empty;
            }

            AddDistinct(techStack, "Node.js");
            if (File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "tsconfig.json")))
            {
                AddDistinct(techStack, "TypeScript");
            }

            foreach (var sectionName in new[] { "dependencies", "devDependencies" })
            {
                if (!root.TryGetProperty(sectionName, out var dependencies) ||
                    dependencies.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                foreach (var dependency in dependencies.EnumerateObject())
                {
                    switch (dependency.Name.ToLowerInvariant())
                    {
                        case "react":
                            AddDistinct(techStack, "React");
                            break;
                        case "vue":
                            AddDistinct(techStack, "Vue");
                            break;
                        case "@angular/core":
                            AddDistinct(techStack, "Angular");
                            break;
                        case "next":
                            AddDistinct(techStack, "Next.js");
                            break;
                        case "typescript":
                            AddDistinct(techStack, "TypeScript");
                            break;
                        case "electron":
                            AddDistinct(techStack, "Electron");
                            break;
                    }
                }
            }

            if (root.TryGetProperty("scripts", out var scriptsElement) &&
                scriptsElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var script in scriptsElement.EnumerateObject().Take(8))
                {
                    scripts.Add($"{script.Name}: {script.Value.GetString()}");
                }
            }
        }
        catch
        {
            // A malformed manifest must not block scanning.
        }
    }

    private static void ReadPyproject(
        string path,
        ref string description,
        List<string> techStack,
        List<string> scripts)
    {
        try
        {
            var model = TomlSerializer.Deserialize<TomlTable>(File.ReadAllText(path));
            if (model is null)
            {
                return;
            }

            var project = GetTable(model, "project") ?? GetTable(model, "tool", "poetry");
            if (project is null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                description = GetString(project, "description") ?? string.Empty;
            }

            AddDistinct(techStack, "Python");
            var scriptTable = GetTable(project, "scripts");
            if (scriptTable is not null)
            {
                foreach (var key in scriptTable.Keys.Take(8))
                {
                    scripts.Add(key);
                }
            }
        }
        catch
        {
            AddDistinct(techStack, "Python");
        }
    }

    private static void ReadCargo(string path, ref string description, List<string> techStack)
    {
        try
        {
            var model = TomlSerializer.Deserialize<TomlTable>(File.ReadAllText(path));
            var package = model is null ? null : GetTable(model, "package");
            if (package is not null && string.IsNullOrWhiteSpace(description))
            {
                description = GetString(package, "description") ?? string.Empty;
            }

            AddDistinct(techStack, "Rust");
        }
        catch
        {
            AddDistinct(techStack, "Rust");
        }
    }

    private static void ReadPom(string path, ref string description, List<string> techStack)
    {
        try
        {
            var document = XDocument.Load(path);
            if (string.IsNullOrWhiteSpace(description))
            {
                description = document.Descendants()
                    .FirstOrDefault(element => element.Name.LocalName == "description")
                    ?.Value ?? string.Empty;
            }

            AddDistinct(techStack, "Java");
            AddDistinct(techStack, "Maven");
        }
        catch
        {
            AddDistinct(techStack, "Java");
        }
    }

    private static void DetectTechFromFiles(
        IReadOnlyList<FolderEntry> entries,
        List<string> techStack)
    {
        var extensionCounts = entries
            .Where(entry => !entry.IsDirectory && !entry.IsIgnored)
            .Select(entry => Path.GetExtension(entry.Name).ToLowerInvariant())
            .Where(extension => extension.Length > 0)
            .GroupBy(extension => extension)
            .ToDictionary(group => group.Key, group => group.Count());

        if (extensionCounts.GetValueOrDefault(".cs") > 0 ||
            extensionCounts.GetValueOrDefault(".csproj") > 0)
        {
            AddDistinct(techStack, "C#");
            AddDistinct(techStack, ".NET");
        }

        if (extensionCounts.GetValueOrDefault(".py") > 0)
        {
            AddDistinct(techStack, "Python");
        }

        if (extensionCounts.GetValueOrDefault(".ts") > 0 ||
            extensionCounts.GetValueOrDefault(".tsx") > 0)
        {
            AddDistinct(techStack, "TypeScript");
        }
        else if (extensionCounts.GetValueOrDefault(".js") > 0 ||
                 extensionCounts.GetValueOrDefault(".jsx") > 0)
        {
            AddDistinct(techStack, "JavaScript");
        }

        if (extensionCounts.GetValueOrDefault(".rs") > 0)
        {
            AddDistinct(techStack, "Rust");
        }

        if (extensionCounts.GetValueOrDefault(".java") > 0)
        {
            AddDistinct(techStack, "Java");
        }

        if (extensionCounts.GetValueOrDefault(".go") > 0)
        {
            AddDistinct(techStack, "Go");
        }

        if (extensionCounts.GetValueOrDefault(".vue") > 0)
        {
            AddDistinct(techStack, "Vue");
        }

        if (extensionCounts.GetValueOrDefault(".fs") > 0)
        {
            AddDistinct(techStack, "F#");
        }
    }

    private static string BuildFunctionDescription(
        string featureText,
        IReadOnlyList<string> techStack,
        IReadOnlyList<string> scripts,
        IReadOnlyList<string> entryPoints,
        IReadOnlyList<string> mainDirectories)
    {
        if (!string.IsNullOrWhiteSpace(featureText))
        {
            return featureText;
        }

        var parts = new List<string>();
        if (techStack.Count > 0)
        {
            parts.Add($"检测到技术栈：{string.Join("、", techStack)}");
        }

        if (mainDirectories.Count > 0)
        {
            parts.Add($"主要目录：{string.Join("、", mainDirectories)}");
        }

        if (entryPoints.Count > 0)
        {
            parts.Add($"可能入口：{string.Join("、", entryPoints)}");
        }

        if (scripts.Count > 0)
        {
            parts.Add($"检测到 {scripts.Count} 个脚本");
        }

        return parts.Count == 0
            ? "未检测到可用的功能说明，请手动补充。"
            : string.Join("；", parts) + "。";
    }

    private static string ExtractReadmeSummary(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var buffer = new StringBuilder();
        var collecting = false;
        foreach (var rawLine in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.StartsWith('#'))
            {
                if (collecting && buffer.Length > 0)
                {
                    break;
                }

                continue;
            }

            if (line.Length == 0)
            {
                if (collecting && buffer.Length > 0)
                {
                    break;
                }

                continue;
            }

            collecting = true;
            buffer.AppendLine(line);
        }

        return NormalizeWhitespace(Markdown.ToPlainText(buffer.ToString()));
    }

    private static string ExtractFeatureSection(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var collecting = false;
        var result = new List<string>();

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.StartsWith('#'))
            {
                var heading = line.TrimStart('#').Trim();
                collecting = heading.Contains("feature", StringComparison.OrdinalIgnoreCase) ||
                             heading.Contains("功能", StringComparison.OrdinalIgnoreCase) ||
                             heading.Contains("特性", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!collecting || line.Length == 0)
            {
                continue;
            }

            var cleaned = NormalizeWhitespace(Markdown.ToPlainText(line));
            if (cleaned.Length > 0)
            {
                result.Add(cleaned.TrimEnd('。', '.', '；', ';'));
            }

            if (result.Count >= 6)
            {
                break;
            }
        }

        return result.Count == 0 ? string.Empty : string.Join("；", result) + "。";
    }

    private static List<string> SplitParagraphs(string text)
    {
        return Regex.Split(text.Replace("\r\n", "\n"), @"\n\s*\n")
            .Select(NormalizeWhitespace)
            .Where(paragraph => paragraph.Length > 0)
            .Take(3)
            .ToList();
    }

    private static string ComputeFingerprint(
        string projectPath,
        string? readmePath,
        IReadOnlyList<string> sourceFiles,
        IReadOnlyList<string> mainDirectories,
        IReadOnlyList<string> entryPoints)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        foreach (var fileName in sourceFiles.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name))
        {
            var fullPath = Path.Combine(projectPath, fileName);
            Append(hash, fileName);
            if (!File.Exists(fullPath))
            {
                continue;
            }

            try
            {
                var info = new FileInfo(fullPath);
                Append(hash, info.Length.ToString());
                if (info.Length <= 512 * 1024)
                {
                    Append(hash, File.ReadAllText(fullPath));
                }
            }
            catch
            {
                Append(hash, "unreadable");
            }
        }

        Append(hash, string.Join("|", mainDirectories));
        Append(hash, string.Join("|", entryPoints));

        if (!string.IsNullOrWhiteSpace(readmePath))
        {
            Append(hash, Path.GetFileName(readmePath));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void Append(IncrementalHash hash, string value)
    {
        hash.AppendData(Encoding.UTF8.GetBytes(value));
        hash.AppendData([0]);
    }

    private static TomlTable? GetTable(TomlTable table, params string[] path)
    {
        object? current = table;
        foreach (var segment in path)
        {
            if (current is not TomlTable currentTable ||
                !currentTable.TryGetValue(segment, out var next))
            {
                return null;
            }

            current = next;
        }

        return current as TomlTable;
    }

    private static string? GetString(TomlTable table, string key) =>
        table.TryGetValue(key, out var value) ? value?.ToString() : null;

    private static string? FindFile(string directory, IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var path = Path.Combine(directory, name);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static string ReadText(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var buffer = new char[512 * 1024];
            var length = reader.ReadBlock(buffer, 0, buffer.Length);
            return new string(buffer, 0, length);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string NormalizeWhitespace(string text) =>
        Regex.Replace(text, @"\s+", " ").Trim();

    private static void AddDistinct(List<string> values, string value)
    {
        if (!values.Contains(value, StringComparer.OrdinalIgnoreCase))
        {
            values.Add(value);
        }
    }
}
