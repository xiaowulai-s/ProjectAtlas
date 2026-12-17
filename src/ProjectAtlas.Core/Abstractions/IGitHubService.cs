using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Core.Abstractions;

public sealed record GitHubRepositoryReference(
    string Owner,
    string Name,
    string FullName,
    string CanonicalUrl);

public interface IGitHubService
{
    GitHubRepositoryReference? ParseRepository(string? remoteUrl);

    Task<GitHubRepositoryCache> FetchRepositoryAsync(
        Guid projectId,
        GitHubRepositoryReference repository,
        GitHubRepositoryCache? previousCache = null,
        CancellationToken cancellationToken = default);

    Task<GitHubRepositoryCache> FetchLanguagesAsync(
        Guid projectId,
        GitHubRepositoryReference repository,
        GitHubRepositoryCache? previousCache = null,
        CancellationToken cancellationToken = default);
}
