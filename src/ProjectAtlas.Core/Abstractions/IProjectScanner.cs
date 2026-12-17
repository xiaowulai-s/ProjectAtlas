using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Core.Abstractions;

public interface IProjectScanner
{
    Task<RootScanResult> ScanRootAsync(
        ProjectRoot root,
        IReadOnlyList<IgnoreRule> ignoreRules,
        IProgress<ProjectScanProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public interface IGitInfoReader
{
    GitInfo Read(string projectPath);
}
