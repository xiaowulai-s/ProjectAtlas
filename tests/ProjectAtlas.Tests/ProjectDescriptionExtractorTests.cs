using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class ProjectDescriptionExtractorTests
{
    [Fact]
    public void Reads_readme_and_package_manifest()
    {
        using var directory = new TestDirectory();
        directory.CreateFile(
            "README.md",
            """
            # Sample Workspace

            A sample project for testing extraction.

            ## Features

            - Dashboard overview
            - Project search
            """);
        directory.CreateFile(
            "package.json",
            """
            {
              "name": "sample-workspace",
              "description": "Manifest description",
              "scripts": {
                "build": "vite build",
                "test": "vitest"
              },
              "dependencies": {
                "react": "^19.0.0"
              }
            }
            """);

        var extractor = new ProjectDescriptionExtractor();
        var result = extractor.Extract(directory.Path, []);

        Assert.Equal("A sample project for testing extraction.", result.Description);
        Assert.Contains("React", result.TechStack);
        Assert.Contains("Node.js", result.TechStack);
        Assert.Contains(result.Scripts, script => script.StartsWith("build:", StringComparison.Ordinal));
        Assert.Contains("Dashboard overview", result.FunctionDescription);
        Assert.False(string.IsNullOrWhiteSpace(result.Fingerprint));
    }

    [Fact]
    public void Falls_back_when_description_is_missing()
    {
        using var directory = new TestDirectory();
        directory.CreateFile("src/main.py", "print('hello')");

        var extractor = new ProjectDescriptionExtractor();
        var result = extractor.Extract(
            directory.Path,
            [
                new ProjectAtlas.Core.Domain.FolderEntry
                {
                    RelativePath = "src/main.py",
                    Name = "main.py",
                    IsDirectory = false,
                    Depth = 2
                }
            ]);

        Assert.Contains("未检测到", result.Description);
        Assert.Contains("Python", result.TechStack);
    }
}
