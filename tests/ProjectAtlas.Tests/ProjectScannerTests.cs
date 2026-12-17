using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class ProjectScannerTests
{
    [Fact]
    public async Task Finds_projects_and_nested_subprojects()
    {
        using var directory = new TestDirectory();
        var rootPath = directory.CreateDirectory("workspace");
        var projectPath = System.IO.Path.Combine(rootPath, "Alpha");
        var subprojectPath = System.IO.Path.Combine(projectPath, "modules", "Beta");
        Directory.CreateDirectory(subprojectPath);

        File.WriteAllText(
            System.IO.Path.Combine(projectPath, "README.md"),
            "# Alpha\n\nAlpha project.");
        File.WriteAllText(
            System.IO.Path.Combine(projectPath, "src-file.py"),
            "print('alpha')");
        File.WriteAllText(
            System.IO.Path.Combine(subprojectPath, "package.json"),
            """{"name":"beta","scripts":{"build":"tsc"}}""");
        Directory.CreateDirectory(System.IO.Path.Combine(projectPath, "node_modules", "ignored"));

        var root = new ProjectRoot
        {
            Id = Guid.NewGuid(),
            Name = "workspace",
            Path = rootPath
        };
        var rules = DefaultIgnoreRules.Patterns
            .Select(pattern => new IgnoreRule
            {
                Id = Guid.NewGuid(),
                Pattern = pattern,
                IsEnabled = true,
                IsBuiltIn = true
            })
            .ToList();

        var scanner = new ProjectScanner(new GitInfoReader());
        var result = await scanner.ScanRootAsync(root, rules);

        Assert.True(result.IsAvailable);
        Assert.Equal(2, result.Projects.Count);
        var alpha = Assert.Single(result.Projects, project => project.Name == "Alpha");
        var beta = Assert.Single(result.Projects, project => project.Name == "Beta");
        Assert.Equal(ProjectKind.Project, alpha.Kind);
        Assert.Equal(ProjectKind.Subproject, beta.Kind);
        Assert.Equal(alpha.Path, beta.ParentPath);
        Assert.Contains(alpha.FolderEntries, entry => entry.Name == "node_modules" && entry.IsIgnored);
        Assert.DoesNotContain(alpha.FolderEntries, entry => entry.RelativePath.Contains("ignored", StringComparison.OrdinalIgnoreCase));
    }
}
