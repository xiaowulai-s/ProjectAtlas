using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Core.Abstractions;

public interface IProjectRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProjectRoot>> GetRootsAsync(CancellationToken cancellationToken = default);

    Task<ProjectRoot> AddRootAsync(
        string path,
        string? displayName,
        CancellationToken cancellationToken = default);

    Task RemoveRootAsync(Guid rootId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProjectRecord>> GetProjectsAsync(CancellationToken cancellationToken = default);

    Task<ProjectRecord?> GetProjectAsync(Guid projectId, CancellationToken cancellationToken = default);

    Task<GitHubRepositoryCache?> GetGitHubCacheAsync(
        Guid projectId,
        CancellationToken cancellationToken = default);

    Task SaveGitHubCacheAsync(
        GitHubRepositoryCache cache,
        CancellationToken cancellationToken = default);

    Task<ScanPersistenceResult> SaveScanAsync(
        RootScanResult scanResult,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, string>> GetProjectScanSignaturesAsync(
        Guid rootId,
        CancellationToken cancellationToken = default);

    Task SaveProfileAsync(ProjectProfile profile, CancellationToken cancellationToken = default);

    Task SaveProgressSignalAsync(
        ProjectProgressSignal signal,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProjectLink>> GetProjectLinksAsync(
        Guid projectId,
        CancellationToken cancellationToken = default);

    Task AddProjectLinkAsync(
        ProjectLink link,
        CancellationToken cancellationToken = default);

    Task RemoveProjectLinkAsync(
        Guid linkId,
        CancellationToken cancellationToken = default);

    Task SaveAiSummaryAsync(
        ProjectAiSummary summary,
        CancellationToken cancellationToken = default);

    Task SetProjectExcludedAsync(
        Guid projectId,
        bool isExcluded,
        CancellationToken cancellationToken = default);

    Task SetProjectsExcludedAsync(
        IReadOnlyCollection<Guid> projectIds,
        bool isExcluded,
        CancellationToken cancellationToken = default);

    Task UpdateProjectMetadataBatchAsync(
        ProjectBatchUpdate update,
        CancellationToken cancellationToken = default);

    Task RelocateProjectTreeAsync(
        Guid projectId,
        string oldPath,
        string newPath,
        CancellationToken cancellationToken = default);

    Task SetProjectTreeDeletedAsync(
        Guid projectId,
        bool isDeleted,
        CancellationToken cancellationToken = default);

    Task RemoveProjectTreeAsync(
        Guid projectId,
        CancellationToken cancellationToken = default);

    Task AddFileOperationAsync(
        FileOperationRecord operation,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FileOperationRecord>> GetFileOperationsAsync(
        CancellationToken cancellationToken = default);

    Task MarkFileOperationUndoneAsync(
        Guid operationId,
        CancellationToken cancellationToken = default);

    Task ApplyPendingAutoSummaryAsync(Guid projectId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FolderEntry>> GetFolderSnapshotAsync(
        Guid projectId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<IgnoreRule>> GetIgnoreRulesAsync(CancellationToken cancellationToken = default);

    Task AddIgnoreRuleAsync(
        string pattern,
        Guid? rootId = null,
        CancellationToken cancellationToken = default);

    Task SetIgnoreRuleEnabledAsync(
        Guid ruleId,
        bool isEnabled,
        CancellationToken cancellationToken = default);

    Task DeleteIgnoreRuleAsync(
        Guid ruleId,
        CancellationToken cancellationToken = default);

    Task<string?> GetSettingAsync(string key, CancellationToken cancellationToken = default);

    Task SaveSettingAsync(
        string key,
        string value,
        CancellationToken cancellationToken = default);
}
