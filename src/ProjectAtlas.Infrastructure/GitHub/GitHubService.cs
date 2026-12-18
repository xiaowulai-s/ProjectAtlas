using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Infrastructure.GitHub;

public sealed class GitHubService : IGitHubService, IDisposable
{
    private const string ApiBase = "https://api.github.com";
    private readonly HttpClient _httpClient;
    private readonly ISecretStore _secretStore;

    public GitHubService(ISecretStore secretStore, HttpMessageHandler? handler = null)
    {
        _secretStore = secretStore;
        _httpClient = new HttpClient(handler ?? new HttpClientHandler())
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("ProjectAtlas/1.0");
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public GitHubRepositoryReference? ParseRepository(string? remoteUrl)
    {
        if (string.IsNullOrWhiteSpace(remoteUrl))
        {
            return null;
        }

        var value = remoteUrl.Trim();
        if (value.StartsWith("git@github.com:", StringComparison.OrdinalIgnoreCase))
        {
            value = "https://github.com/" + value["git@github.com:".Length..];
        }
        else if (value.StartsWith("ssh://git@github.com/", StringComparison.OrdinalIgnoreCase))
        {
            value = "https://github.com/" + value["ssh://git@github.com/".Length..];
        }
        else if (value.StartsWith("git://github.com/", StringComparison.OrdinalIgnoreCase))
        {
            value = "https://github.com/" + value["git://github.com/".Length..];
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var segments = uri.AbsolutePath
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
        {
            return null;
        }

        var owner = segments[0];
        var name = segments[1];
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        if (owner.Length == 0 || name.Length == 0)
        {
            return null;
        }

        return new GitHubRepositoryReference(
            owner,
            name,
            $"{owner}/{name}",
            $"https://github.com/{owner}/{name}");
    }

    public async Task<GitHubRepositoryCache> FetchRepositoryAsync(
        Guid projectId,
        GitHubRepositoryReference repository,
        GitHubRepositoryCache? previousCache = null,
        CancellationToken cancellationToken = default)
    {
        var cache = CreateCache(projectId, repository, previousCache);

        using var repositoryRequest = CreateRequest(
            $"{ApiBase}/repos/{repository.Owner}/{repository.Name}",
            cache.ETag);
        using var repositoryResponse = await _httpClient.SendAsync(
            repositoryRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        CaptureRateLimit(cache, repositoryResponse);
        EnsureRateLimitHandled(repositoryResponse);

        if (repositoryResponse.StatusCode != HttpStatusCode.NotModified)
        {
            await EnsureSuccessAsync(repositoryResponse, cancellationToken);
            await using var stream = await repositoryResponse.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = document.RootElement;
            cache.DefaultBranch = GetString(root, "default_branch");
            cache.Description = GetString(root, "description");
            cache.Stars = GetInt(root, "stargazers_count");
            cache.Forks = GetInt(root, "forks_count");
            cache.Topics = GetStringArray(root, "topics");
            cache.ETag = repositoryResponse.Headers.ETag?.Tag ?? string.Empty;
            cache.FetchedAt = DateTimeOffset.Now;
            cache.MetadataFetchedAt = DateTimeOffset.Now;
        }

        await FetchLanguagesCoreAsync(repository, cache, cancellationToken);

        cache.LastError = null;
        return cache;
    }

    public async Task<GitHubRepositoryCache> FetchLanguagesAsync(
        Guid projectId,
        GitHubRepositoryReference repository,
        GitHubRepositoryCache? previousCache = null,
        CancellationToken cancellationToken = default)
    {
        var cache = CreateCache(projectId, repository, previousCache);
        await FetchLanguagesCoreAsync(repository, cache, cancellationToken);
        cache.LastError = null;
        return cache;
    }

    private async Task FetchLanguagesCoreAsync(
        GitHubRepositoryReference repository,
        GitHubRepositoryCache cache,
        CancellationToken cancellationToken)
    {
        using var languagesRequest = CreateRequest(
            $"{ApiBase}/repos/{repository.Owner}/{repository.Name}/languages",
            cache.LanguagesETag);
        using var languagesResponse = await _httpClient.SendAsync(
            languagesRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        CaptureRateLimit(cache, languagesResponse);
        EnsureRateLimitHandled(languagesResponse);

        if (languagesResponse.StatusCode == HttpStatusCode.NotModified)
        {
            cache.FetchedAt = DateTimeOffset.Now;
            return;
        }

        await EnsureSuccessAsync(languagesResponse, cancellationToken);
        await using var stream = await languagesResponse.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        cache.LanguagesRawJson = document.RootElement.GetRawText();
        var values = document.RootElement
            .EnumerateObject()
            .Select(property => (Name: property.Name, Bytes: property.Value.GetInt64()))
            .Where(item => item.Bytes > 0)
            .ToList();
        var total = values.Sum(item => item.Bytes);
        cache.Languages = total == 0
            ? []
            : values
                .OrderByDescending(item => item.Bytes)
                .Select(item => new GitHubLanguageShare
                {
                    Name = item.Name,
                    Bytes = item.Bytes,
                    Percentage = Math.Round(item.Bytes * 100d / total, 1)
                })
                .ToList();
        cache.LanguagesETag = languagesResponse.Headers.ETag?.Tag ?? string.Empty;
        cache.FetchedAt = DateTimeOffset.Now;
    }

    private static GitHubRepositoryCache CreateCache(
        Guid projectId,
        GitHubRepositoryReference repository,
        GitHubRepositoryCache? previousCache) =>
        new()
        {
            ProjectId = projectId,
            RepositoryFullName = repository.FullName,
            RepositoryUrl = repository.CanonicalUrl,
            DefaultBranch = previousCache?.DefaultBranch ?? string.Empty,
            Description = previousCache?.Description ?? string.Empty,
            Topics = previousCache?.Topics.ToList() ?? [],
            Stars = previousCache?.Stars ?? 0,
            Forks = previousCache?.Forks ?? 0,
            ETag = previousCache?.ETag ?? string.Empty,
            LanguagesETag = previousCache?.LanguagesETag ?? string.Empty,
            Languages = previousCache?.Languages.ToList() ?? [],
            LanguagesRawJson = previousCache?.LanguagesRawJson ?? "{}",
            FetchedAt = previousCache?.FetchedAt ?? DateTimeOffset.MinValue,
            MetadataFetchedAt = previousCache?.MetadataFetchedAt,
            RateLimitRemaining = previousCache?.RateLimitRemaining ?? -1,
            RateLimitResetAt = previousCache?.RateLimitResetAt
        };

    public void Dispose()
    {
        _httpClient.Dispose();
    }

    private HttpRequestMessage CreateRequest(string url, string etag)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(etag))
        {
            request.Headers.IfNoneMatch.ParseAdd(etag);
        }

        var token = _secretStore.Get("github.token");
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private static void EnsureRateLimitHandled(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Forbidden &&
            response.Headers.TryGetValues("X-RateLimit-Remaining", out var values) &&
            values.FirstOrDefault() == "0")
        {
            var reset = response.Headers.TryGetValues("X-RateLimit-Reset", out var resetValues)
                ? resetValues.FirstOrDefault()
                : null;
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(reset)
                    ? "GitHub API rate limit exceeded."
                    : $"GitHub API rate limit exceeded. Reset at {DateTimeOffset.FromUnixTimeSeconds(long.Parse(reset)):yyyy-MM-dd HH:mm:ss}.");
        }
    }

    private static void CaptureRateLimit(
        GitHubRepositoryCache cache,
        HttpResponseMessage response)
    {
        if (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remainingValues) &&
            int.TryParse(remainingValues.FirstOrDefault(), out var remaining))
        {
            cache.RateLimitRemaining = remaining;
        }

        if (response.Headers.TryGetValues("X-RateLimit-Reset", out var resetValues) &&
            long.TryParse(resetValues.FirstOrDefault(), out var resetUnix))
        {
            cache.RateLimitResetAt = DateTimeOffset.FromUnixTimeSeconds(resetUnix);
        }
    }

    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var message = body;
        try
        {
            using var document = JsonDocument.Parse(body);
            message = GetString(document.RootElement, "message");
        }
        catch
        {
        }

        throw new HttpRequestException(
            string.IsNullOrWhiteSpace(message)
                ? $"GitHub API returned {(int)response.StatusCode}."
                : $"GitHub API returned {(int)response.StatusCode}: {message}",
            null,
            response.StatusCode);
    }

    private static string GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static int GetInt(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.TryGetInt32(out var result)
            ? result
            : 0;

    private static List<string> GetStringArray(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value
            .EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() ?? string.Empty)
            .Where(item => item.Length > 0)
            .ToList();
    }
}
