using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.ViewModels;

public sealed class ProjectOptionItem
{
    public ProjectOptionItem(string label, string value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public string Value { get; }

    public override string ToString() => Label;
}

public static class ProjectMetadataLabels
{
    public static IReadOnlyList<ProjectOptionItem> LifecycleStages { get; } =
    [
        new("规划", nameof(ProjectLifecycleStage.Planning)),
        new("开发", nameof(ProjectLifecycleStage.Development)),
        new("测试", nameof(ProjectLifecycleStage.Testing)),
        new("完成", nameof(ProjectLifecycleStage.Completed)),
        new("归档", nameof(ProjectLifecycleStage.Archived))
    ];

    public static IReadOnlyList<ProjectOptionItem> Priorities { get; } =
    [
        new("低", nameof(ProjectPriority.Low)),
        new("中", nameof(ProjectPriority.Medium)),
        new("高", nameof(ProjectPriority.High)),
        new("紧急", nameof(ProjectPriority.Urgent))
    ];

    public static IReadOnlyList<ProjectOptionItem> StageFilters { get; } =
        [new("全部阶段", string.Empty), .. LifecycleStages];

    public static IReadOnlyList<ProjectOptionItem> PriorityFilters { get; } =
        [new("全部优先级", string.Empty), .. Priorities];

    public static IReadOnlyList<ProjectOptionItem> GitFilters { get; } =
    [
        new("全部 Git 状态", string.Empty),
        new("Git 仓库", "repository"),
        new("工作区有改动", "dirty"),
        new("非 Git 仓库", "not-repository")
    ];

    public static string StageLabel(ProjectLifecycleStage stage) => stage switch
    {
        ProjectLifecycleStage.Development => "开发",
        ProjectLifecycleStage.Testing => "测试",
        ProjectLifecycleStage.Completed => "完成",
        ProjectLifecycleStage.Archived => "归档",
        _ => "规划"
    };

    public static string PriorityLabel(ProjectPriority priority) => priority switch
    {
        ProjectPriority.Low => "低",
        ProjectPriority.High => "高",
        ProjectPriority.Urgent => "紧急",
        _ => "中"
    };

    public static string PriorityColor(ProjectPriority priority) => priority switch
    {
        ProjectPriority.Urgent => "#D14343",
        ProjectPriority.High => "#C47A13",
        ProjectPriority.Low => "#7C879C",
        _ => "#4F46E5"
    };

    public static string LinkTypeLabel(ProjectLinkType type) => type switch
    {
        ProjectLinkType.DependsOn => "依赖",
        ProjectLinkType.SharedLibrary => "共享库",
        _ => "相关"
    };
}
