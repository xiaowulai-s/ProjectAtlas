using System.Text.Json;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Export;

namespace ProjectAtlas.Tests;

public sealed class ProjectExportServiceTests
{
    [Fact]
    public void Exports_markdown_grouped_by_root_with_project_metadata()
    {
        var service = new ProjectExportService();
        var projects = new[]
        {
            CreateProject("Alpha", "Root A", isExcluded: false, isMissing: false),
            CreateProject("Beta", "Root B", isExcluded: false, isMissing: false)
        };

        var markdown = service.Export(
            projects,
            new ProjectExportOptions { Format = ProjectExportFormat.Markdown });

        Assert.Contains("# Project Atlas 工程清单", markdown);
        Assert.Contains("## Root A", markdown);
        Assert.Contains("### Alpha", markdown);
        Assert.Contains("Root B", markdown);
        Assert.Contains("开发", markdown);
        Assert.Contains("高", markdown);
        Assert.Contains("负责人 A", markdown);
    }

    [Fact]
    public void Exports_csv_with_bom_compatible_header_and_escaping()
    {
        var service = new ProjectExportService();
        var project = CreateProject("Alpha", "Root A", isExcluded: false, isMissing: false);
        project.Profile.Category = "Desktop, Tools";
        project.Profile.Tags = ["WPF", "C#"];

        var csv = service.Export(
            [project],
            new ProjectExportOptions { Format = ProjectExportFormat.Csv });

        Assert.StartsWith("Name,Root,Path,Kind,Status", csv);
        Assert.Contains("\"Desktop, Tools\"", csv);
        Assert.Contains("WPF;C#", csv);
        Assert.Contains("开发", csv);
    }

    [Fact]
    public void Exports_json_with_structured_metadata()
    {
        var service = new ProjectExportService();
        var project = CreateProject("Alpha", "Root A", isExcluded: false, isMissing: false);

        var json = service.Export(
            [project],
            new ProjectExportOptions { Format = ProjectExportFormat.Json });
        using var document = JsonDocument.Parse(json);

        var item = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal("Alpha", item.GetProperty("Name").GetString());
        Assert.Equal("Root A", item.GetProperty("RootName").GetString());
        Assert.Equal("Development", item.GetProperty("Stage").GetString());
        Assert.Equal("High", item.GetProperty("Priority").GetString());
        Assert.Equal(2, item.GetProperty("Tags").GetArrayLength());
    }

    [Fact]
    public void Excludes_excluded_and_missing_projects_by_default_and_includes_when_requested()
    {
        var service = new ProjectExportService();
        var projects = new[]
        {
            CreateProject("Visible", "Root", false, false),
            CreateProject("Excluded", "Root", true, false),
            CreateProject("Missing", "Root", false, true)
        };

        var defaultCsv = service.Export(
            projects,
            new ProjectExportOptions { Format = ProjectExportFormat.Csv });
        Assert.Contains("Visible", defaultCsv);
        Assert.DoesNotContain("Excluded", defaultCsv);
        Assert.DoesNotContain("Missing", defaultCsv);

        var allCsv = service.Export(
            projects,
            new ProjectExportOptions
            {
                Format = ProjectExportFormat.Csv,
                IncludeExcluded = true,
                IncludeMissing = true
            });
        Assert.Contains("Excluded", allCsv);
        Assert.Contains("Missing", allCsv);
    }

    [Fact]
    public void Writes_utf8_bom_file_without_changing_source_projects()
    {
        using var directory = new TestDirectory();
        var service = new ProjectExportService();
        var path = Path.Combine(directory.Path, "export.csv");
        var project = CreateProject("Alpha", "Root A", false, false);

        service.WriteFile(
            path,
            service.Export(
                [project],
                new ProjectExportOptions { Format = ProjectExportFormat.Csv }));

        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length >= 3);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("Alpha", project.Name);
        Assert.Equal("Root A", project.RootName);
    }

    private static ProjectRecord CreateProject(
        string name,
        string rootName,
        bool isExcluded,
        bool isMissing) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            RootName = rootName,
            RootPath = $@"C:\{rootName}",
            Path = $@"C:\{rootName}\{name}",
            IsExcluded = isExcluded,
            IsMissing = isMissing,
            RootIsAvailable = true,
            LastSeenAt = DateTimeOffset.Now,
            Profile = new ProjectProfile
            {
                Category = "Desktop",
                Tags = ["WPF", "C#"],
                LifecycleStage = ProjectLifecycleStage.Development,
                Priority = ProjectPriority.High,
                Owner = "负责人 A",
                ProgressPercent = 42,
                ManualDescription = "Manual description"
            }
        };
}
