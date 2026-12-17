using CommunityToolkit.Mvvm.ComponentModel;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.ViewModels;

public sealed class ProjectItemViewModel : ObservableObject
{
    public ProjectItemViewModel(ProjectRecord record)
    {
        Record = record;
    }

    public ProjectRecord Record { get; }

    public Guid Id => Record.Id;

    public string Name => Record.Name;

    public string Path => Record.Path;

    public string RootName => Record.RootName;

    public string KindLabel => Record.Kind == ProjectKind.Subproject ? "子工程" : "主工程";

    public bool IsSubproject => Record.Kind == ProjectKind.Subproject;

    public string Initials
    {
        get
        {
            var value = Name.Trim();
            if (value.Length == 0)
            {
                return "PA";
            }

            var parts = value
                .Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                return string.Concat(parts[0][0], parts[1][0]).ToUpperInvariant();
            }

            return value.Length == 1
                ? value.ToUpperInvariant()
                : value[..2].ToUpperInvariant();
        }
    }

    public string Breadcrumb =>
        $"{Record.RootName} / {Record.RelativePath.Replace('\\', '/')}";

    public string TechStackDisplay =>
        Record.Profile.TechStack.Count == 0
            ? "未检测"
            : string.Join(" · ", Record.Profile.TechStack);

    public string ScriptsDisplay =>
        Record.Profile.Scripts.Count == 0
            ? "—"
            : string.Join(" · ", Record.Profile.Scripts.Take(3)) +
              (Record.Profile.Scripts.Count > 3 ? $" +{Record.Profile.Scripts.Count - 3}" : string.Empty);

    public string EntryPointsDisplay =>
        Record.Profile.EntryPoints.Count == 0
            ? "—"
            : string.Join(" · ", Record.Profile.EntryPoints.Take(2));

    public string MainDirectoriesDisplay =>
        Record.Profile.MainDirectories.Count == 0
            ? "—"
            : string.Join(" · ", Record.Profile.MainDirectories.Take(4));

    public string Description => Record.Profile.DisplayDescription;

    public string FunctionDescription => Record.Profile.DisplayFunctionDescription;

    public int ProgressPercent => Record.Profile.ProgressPercent;

    public string ProgressDisplay => $"{Record.Profile.ProgressPercent}%";

    public string ProgressNote => Record.Profile.ProgressNote;

    public bool IsAvailable => Record.IsAvailable;

    public bool IsExcluded => Record.IsExcluded;

    public bool StatusIsHealthy => Record.IsAvailable && !Record.IsExcluded;

    public string AvailabilityLabel => Record.IsExcluded
        ? "已排除"
        : Record.IsAvailable
            ? "正常"
            : Record.RootIsAvailable
                ? "路径缺失"
                : "根目录离线";

    public string ExclusionActionLabel => Record.IsExcluded ? "恢复索引" : "从索引排除";

    public string GitDisplay
    {
        get
        {
            if (Record.Git is not { IsRepository: true } git)
            {
                return "非 Git 仓库";
            }

            var dirty = git.IsDirty ? " · 有改动" : string.Empty;
            return $"{git.Branch}{dirty}";
        }
    }

    public string GitBranch => Record.Git is { IsRepository: true } git ? git.Branch : "—";

    public string GitCommit =>
        Record.Git is { IsRepository: true } git && !string.IsNullOrWhiteSpace(git.LastCommitMessage)
            ? git.LastCommitMessage
            : "—";

    public string GitRemote =>
        Record.Git is { IsRepository: true } git && !string.IsNullOrWhiteSpace(git.RemoteUrl)
            ? git.RemoteUrl
            : "—";

    public string GitStatus => Record.Git is not { IsRepository: true } git
        ? "非 Git 仓库"
        : git.IsDirty
            ? "有未提交改动"
            : "工作区干净";

    public GitHubRepositoryCache? GitHub => Record.GitHub;

    public bool HasGitHubData => Record.GitHub is not null;

    public string GitHubRepositoryDisplay => Record.GitHub is { RepositoryFullName.Length: > 0 } github
        ? github.RepositoryFullName
        : "尚未同步";

    public string GitHubRepositoryUrl => Record.GitHub?.RepositoryUrl ?? string.Empty;

    public string GitHubLanguageSummary => Record.GitHub?.TopLanguageSummary is { Length: > 0 } summary
        ? summary
        : "尚无语言占比";

    public string GitHubDefaultBranch => Record.GitHub is { DefaultBranch.Length: > 0 } github
        ? github.DefaultBranch
        : "—";

    public string GitHubDescription => Record.GitHub is { Description.Length: > 0 } github
        ? github.Description
        : "—";

    public string GitHubTopicsDisplay => Record.GitHub is { Topics.Count: > 0 } github
        ? string.Join(" · ", github.Topics)
        : "—";

    public string GitHubStarsDisplay => Record.GitHub?.Stars.ToString("N0") ?? "—";

    public string GitHubForksDisplay => Record.GitHub?.Forks.ToString("N0") ?? "—";

    public string GitHubSyncedAtDisplay => Record.GitHub is { FetchedAt.Year: > 1 } github
        ? github.FetchedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
        : "尚未同步";

    public string GitHubErrorDisplay => Record.GitHub?.LastError ?? string.Empty;

    public IReadOnlyList<GitHubLanguageShare> GitHubLanguages =>
        Record.GitHub?.Languages ?? [];

    public IReadOnlyList<GitHubLanguageBarSegment> GitHubLanguageSegments =>
        BuildLanguageSegments(Record.GitHub?.Languages ?? []);

    public bool HasGitHubLanguages => GitHubLanguageSegments.Count > 0;

    public string GitHubLanguageLegend => Record.GitHub is { Languages.Count: > 0 } github
        ? string.Join(
            "   ",
            github.Languages.Take(5).Select(language => $"{language.Name} {language.Percentage:0.#}%"))
        : "尚无语言占比";

    public string GitHubLanguageDetail => Record.GitHub is { Languages.Count: > 0 } github
        ? string.Join(
            Environment.NewLine,
            github.Languages.Select(language =>
                $"{language.Name}  {language.Percentage:0.#}%  ({FormatBytes(language.Bytes)})"))
        : "尚无 GitHub 语言数据。";

    public string GitHubSyncStatus => Record.GitHub?.LastError is { Length: > 0 }
        ? "同步失败"
        : Record.GitHub?.HasMetadata == true
            ? "完整同步"
            : HasGitHubLanguages
                ? "语言已同步"
                : "未同步";

    public bool HasGitHubError => !string.IsNullOrWhiteSpace(Record.GitHub?.LastError);

    public string GitHubMetadataStatus => Record.GitHub?.HasMetadata == true
        ? "完整仓库元数据已同步"
        : "尚未拉取仓库元数据，点击“立即同步”获取 Stars、Topics 与仓库描述。";

    private static readonly IReadOnlyDictionary<string, string> LanguageColors =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["C#"] = "#178600",
            ["Python"] = "#3572A5",
            ["JavaScript"] = "#F1E05A",
            ["TypeScript"] = "#3178C6",
            ["HTML"] = "#E34C26",
            ["CSS"] = "#563D7C",
            ["Java"] = "#B07219",
            ["C++"] = "#F34B7D",
            ["C"] = "#555555",
            ["Go"] = "#00ADD8",
            ["Rust"] = "#DEA584",
            ["Vue"] = "#41B883",
            ["Shell"] = "#89E051",
            ["PowerShell"] = "#012456",
            ["Kotlin"] = "#A97BFF",
            ["Swift"] = "#F05138",
            ["Ruby"] = "#701516",
            ["PHP"] = "#4F5D95",
            ["Dart"] = "#00B4AB",
            ["Jupyter Notebook"] = "#DA5B0B"
        };

    private static readonly string[] FallbackColors =
    [
        "#6366F1", "#06B6D4", "#F59E0B", "#EC4899", "#10B981", "#8B5CF6", "#EF4444"
    ];

    private static IReadOnlyList<GitHubLanguageBarSegment> BuildLanguageSegments(
        IReadOnlyList<GitHubLanguageShare> languages)
    {
        var total = languages.Sum(language => language.Percentage);
        if (total <= 0)
        {
            return [];
        }

        var top = languages.Take(5).ToList();
        var remainder = languages.Skip(5).Sum(language => language.Percentage);
        if (remainder > 0.01)
        {
            top.Add(new GitHubLanguageShare
            {
                Name = "其他",
                Percentage = Math.Round(remainder, 1)
            });
        }

        return top.Select((language, index) => new GitHubLanguageBarSegment
        {
            Name = language.Name,
            Percentage = language.Percentage,
            WidthWeight = language.Percentage,
            ColorHex = LanguageColors.GetValueOrDefault(
                language.Name,
                FallbackColors[index % FallbackColors.Length]),
            Label = $"{language.Name} {language.Percentage:0.#}%"
        }).ToList();
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        var value = (double)bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:0.#} {units[unit]}";
    }

    public string LastScanDisplay => Record.LastSeenAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string FolderSummary =>
        $"{Record.FolderCount:N0} 个文件夹 · {Record.FileCount:N0} 个文件";

    public string SourceFilesDisplay =>
        Record.Profile.SourceFiles.Count == 0
            ? "目录结构"
            : string.Join(" · ", Record.Profile.SourceFiles);

    public string LastExtractionDisplay => Record.Profile.ExtractedAt is { } extractedAt
        ? extractedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
        : "尚未提取";

    public bool HasPendingAutoSummary => Record.Profile.HasPendingAutoSummary;

    public void RefreshAll()
    {
        OnPropertyChanged(string.Empty);
    }
}
