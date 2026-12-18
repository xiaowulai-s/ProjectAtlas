using System.Text;
using System.Text.Json;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Infrastructure.Export;

public sealed class ProjectExportService : IProjectExportService
{
    public string Export(
        IReadOnlyList<ProjectRecord> projects,
        ProjectExportOptions options)
    {
        var selected = projects
            .Where(project => options.IncludeExcluded || !project.IsExcluded)
            .Where(project => options.IncludeMissing || !project.IsMissing)
            .OrderBy(project => project.RootName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(project => project.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return options.Format switch
        {
            ProjectExportFormat.Csv => BuildCsv(selected),
            ProjectExportFormat.Json => BuildJson(selected),
            _ => BuildMarkdown(selected)
        };
    }

    public void WriteFile(string destinationPath, string content)
    {
        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        File.WriteAllText(destinationPath, content, encoding);
    }

    private static string BuildMarkdown(IReadOnlyList<ProjectRecord> projects)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# Project Atlas 工程清单");
        builder.AppendLine();
        builder.AppendLine($"导出时间：{DateTimeOffset.Now:yyyy-MM-dd HH:mm}");
        builder.AppendLine($"工程数量：{projects.Count}");
        builder.AppendLine();

        foreach (var group in projects.GroupBy(project => project.RootName))
        {
            builder.AppendLine($"## {group.Key}");
            builder.AppendLine();
            foreach (var project in group)
            {
                builder.AppendLine($"### {project.Name}");
                builder.AppendLine($"- 路径：`{project.Path}`");
                builder.AppendLine($"- 类型：{(project.Kind == ProjectKind.Subproject ? "子工程" : "主工程")}");
                builder.AppendLine($"- 状态：{GetStatus(project)}");
                builder.AppendLine($"- 阶段：{GetStageLabel(project.Profile.LifecycleStage)}");
                builder.AppendLine($"- 优先级：{GetPriorityLabel(project.Profile.Priority)}");
                builder.AppendLine($"- 进度：{project.Profile.ProgressPercent}%");
                if (!string.IsNullOrWhiteSpace(project.Profile.Category))
                {
                    builder.AppendLine($"- 分类：{project.Profile.Category}");
                }

                if (project.Profile.Tags.Count > 0)
                {
                    builder.AppendLine($"- 标签：{string.Join("、", project.Profile.Tags)}");
                }

                if (!string.IsNullOrWhiteSpace(project.Profile.Owner))
                {
                    builder.AppendLine($"- 负责人：{project.Profile.Owner}");
                }

                if (!string.IsNullOrWhiteSpace(project.Profile.ProjectUrl))
                {
                    builder.AppendLine($"- 链接：{project.Profile.ProjectUrl}");
                }

                if (!string.IsNullOrWhiteSpace(project.Profile.DisplayDescription))
                {
                    builder.AppendLine($"- 描述：{project.Profile.DisplayDescription}");
                }

                builder.AppendLine();
            }
        }

        return builder.ToString();
    }

    private static string BuildCsv(IReadOnlyList<ProjectRecord> projects)
    {
        var builder = new StringBuilder();
        builder.AppendLine(
            "Name,Root,Path,Kind,Status,Category,Tags,Stage,Priority,Owner,ProjectUrl,ProgressPercent,GitBranch,GitStatus,GitHubRepository,TechStack,Description,LastScannedAt");
        foreach (var project in projects)
        {
            var values = new[]
            {
                project.Name,
                project.RootName,
                project.Path,
                project.Kind == ProjectKind.Subproject ? "子工程" : "主工程",
                GetStatus(project),
                project.Profile.Category,
                string.Join(";", project.Profile.Tags),
                GetStageLabel(project.Profile.LifecycleStage),
                GetPriorityLabel(project.Profile.Priority),
                project.Profile.Owner,
                project.Profile.ProjectUrl,
                project.Profile.ProgressPercent.ToString(),
                project.Git?.Branch ?? string.Empty,
                project.Git?.StatusText ?? string.Empty,
                project.GitHub?.RepositoryFullName ?? string.Empty,
                string.Join(";", project.Profile.TechStack),
                project.Profile.DisplayDescription,
                project.LastSeenAt.ToString("O")
            };
            builder.AppendLine(string.Join(",", values.Select(EscapeCsv)));
        }

        return builder.ToString();
    }

    private static string BuildJson(IReadOnlyList<ProjectRecord> projects)
    {
        var payload = projects.Select(project => new
        {
            project.Id,
            project.Name,
            project.RootId,
            project.RootName,
            project.RootPath,
            project.Path,
            project.RelativePath,
            Kind = project.Kind.ToString(),
            Status = GetStatus(project),
            project.IsExcluded,
            project.IsMissing,
            Category = project.Profile.Category,
            Tags = project.Profile.Tags,
            project.Profile.IsFavorite,
            Stage = project.Profile.LifecycleStage.ToString(),
            Priority = project.Profile.Priority.ToString(),
            project.Profile.Owner,
            project.Profile.ProjectUrl,
            project.Profile.ProgressPercent,
            project.Profile.ProgressNote,
            Description = project.Profile.DisplayDescription,
            FunctionDescription = project.Profile.DisplayFunctionDescription,
            TechStack = project.Profile.TechStack,
            Scripts = project.Profile.Scripts,
            EntryPoints = project.Profile.EntryPoints,
            MainDirectories = project.Profile.MainDirectories,
            Git = project.Git is null
                ? null
                : new
                {
                    project.Git.Branch,
                    project.Git.LastCommitSha,
                    project.Git.LastCommitMessage,
                    project.Git.LastCommitAt,
                    project.Git.RemoteUrl,
                    project.Git.IsDirty
                },
            GitHub = project.GitHub is null
                ? null
                : new
                {
                    project.GitHub.RepositoryFullName,
                    project.GitHub.RepositoryUrl,
                    project.GitHub.Description,
                    project.GitHub.Stars,
                    project.GitHub.Forks,
                    project.GitHub.DefaultBranch,
                    project.GitHub.Topics,
                    Languages = project.GitHub.Languages
                },
            project.FolderCount,
            project.FileCount,
            project.LastSeenAt
        });
        return JsonSerializer.Serialize(
            payload,
            new JsonSerializerOptions { WriteIndented = true });
    }

    private static string GetStatus(ProjectRecord project) =>
        project.IsExcluded
            ? "已排除"
            : project.IsMissing
                ? "路径缺失"
                : project.IsAvailable
                    ? "正常"
                    : "根目录离线";

    private static string GetStageLabel(ProjectLifecycleStage stage) => stage switch
    {
        ProjectLifecycleStage.Development => "开发",
        ProjectLifecycleStage.Testing => "测试",
        ProjectLifecycleStage.Completed => "完成",
        ProjectLifecycleStage.Archived => "归档",
        _ => "规划"
    };

    private static string GetPriorityLabel(ProjectPriority priority) => priority switch
    {
        ProjectPriority.Low => "低",
        ProjectPriority.High => "高",
        ProjectPriority.Urgent => "紧急",
        _ => "中"
    };

    private static string EscapeCsv(string? value)
    {
        value ??= string.Empty;
        if (value.Contains(',') ||
            value.Contains('"') ||
            value.Contains('\n') ||
            value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }
}
