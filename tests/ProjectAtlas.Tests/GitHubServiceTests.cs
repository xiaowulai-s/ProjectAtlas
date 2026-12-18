using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.GitHub;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace ProjectAtlas.Tests;

public sealed class GitHubServiceTests
{
    [Theory]
    [InlineData("https://github.com/openai/openai-dotnet.git", "openai/openai-dotnet")]
    [InlineData("https://github.com/openai/openai-dotnet", "openai/openai-dotnet")]
    [InlineData("git@github.com:openai/openai-dotnet.git", "openai/openai-dotnet")]
    [InlineData("ssh://git@github.com/openai/openai-dotnet.git", "openai/openai-dotnet")]
    [InlineData("git://github.com/openai/openai-dotnet.git", "openai/openai-dotnet")]
    public void Parses_common_github_remote_formats(string remote, string expectedFullName)
    {
        using var service = new GitHubService(new FakeSecretStore());
        var parsed = service.ParseRepository(remote);

        Assert.NotNull(parsed);
        Assert.Equal(expectedFullName, parsed!.FullName);
        Assert.Equal($"https://github.com/{expectedFullName}", parsed.CanonicalUrl);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://gitlab.com/owner/repo.git")]
    [InlineData("https://github.com/owner")]
    [InlineData("not-a-url")]
    public void Rejects_non_github_or_incomplete_remote(string remote)
    {
        using var service = new GitHubService(new FakeSecretStore());
        Assert.Null(service.ParseRepository(remote));
    }

    [Fact]
    public async Task Fetches_languages_and_uses_etag_on_next_request()
    {
        var requests = new List<HttpRequestMessage>();
        var handler = new RecordingHandler(
            _ => JsonResponse("""{"C#": 600, "Python": 300, "HTML": 100}""", "\"lang-1\""),
            requests);
        using var service = new GitHubService(new FakeSecretStore(), handler);
        var repository = service.ParseRepository("https://github.com/owner/repo")!;

        var first = await service.FetchLanguagesAsync(Guid.NewGuid(), repository);
        Assert.Equal(3, first.Languages.Count);
        Assert.Equal("C#", first.Languages[0].Name);
        Assert.Equal(60, first.Languages[0].Percentage);
        Assert.Equal("\"lang-1\"", first.LanguagesETag);
        Assert.Equal("C# 60% · Python 30% · HTML 10%", first.TopLanguageSummary);

        var second = await service.FetchLanguagesAsync(Guid.NewGuid(), repository, first);
        Assert.Equal(2, requests.Count);
        Assert.Contains(requests[1].Headers.IfNoneMatch, value => value.Tag == "\"lang-1\"");
        Assert.Equal(60, second.Languages[0].Percentage);
    }

    [Fact]
    public async Task Fetches_repository_metadata_and_languages()
    {
        var requests = new List<HttpRequestMessage>();
        var handler = new RecordingHandler(
            request =>
            {
                if (request.RequestUri!.AbsolutePath.EndsWith("/languages", StringComparison.Ordinal))
                {
                    return JsonResponse("""{"Python": 80, "JavaScript": 20}""", "\"lang\"");
                }

                return JsonResponse(
                    """
                    {
                      "default_branch": "main",
                      "description": "Demo repository",
                      "stargazers_count": 321,
                      "forks_count": 12,
                      "topics": ["wpf", "dotnet"]
                    }
                    """,
                    "\"repo\"");
            },
            requests);
        using var service = new GitHubService(new FakeSecretStore(), handler);
        var repository = service.ParseRepository("https://github.com/owner/repo")!;

        var cache = await service.FetchRepositoryAsync(Guid.NewGuid(), repository);

        Assert.Equal("main", cache.DefaultBranch);
        Assert.Equal("Demo repository", cache.Description);
        Assert.Equal(321, cache.Stars);
        Assert.Equal(12, cache.Forks);
        Assert.Equal(["wpf", "dotnet"], cache.Topics);
        Assert.Equal(2, cache.Languages.Count);
        Assert.Equal(2, requests.Count);
    }

    [Fact]
    public async Task Sends_bearer_token_when_configured()
    {
        var requests = new List<HttpRequestMessage>();
        var secrets = new FakeSecretStore();
        secrets.Save("github.token", "test-token");
        var handler = new RecordingHandler(
            _ => JsonResponse("""{"C#": 10}""", "\"lang\""),
            requests);
        using var service = new GitHubService(secrets, handler);
        var repository = service.ParseRepository("https://github.com/owner/repo")!;

        await service.FetchLanguagesAsync(Guid.NewGuid(), repository);

        Assert.Equal("Bearer", requests[0].Headers.Authorization?.Scheme);
        Assert.Equal("test-token", requests[0].Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task Captures_rate_limit_headers_in_cache()
    {
        var handler = new RecordingHandler(
            _ =>
            {
                var response = JsonResponse("""{"C#": 10}""", "\"lang\"");
                response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "57");
                response.Headers.TryAddWithoutValidation(
                    "X-RateLimit-Reset",
                    DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds().ToString());
                return response;
            },
            []);
        using var service = new GitHubService(new FakeSecretStore(), handler);
        var repository = service.ParseRepository("https://github.com/owner/repo")!;

        var cache = await service.FetchLanguagesAsync(Guid.NewGuid(), repository);

        Assert.Equal(57, cache.RateLimitRemaining);
        Assert.NotNull(cache.RateLimitResetAt);
    }

    private static HttpResponseMessage JsonResponse(string json, string etag)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        response.Headers.ETag = new EntityTagHeaderValue(etag);
        return response;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        private readonly List<HttpRequestMessage> _requests;

        public RecordingHandler(
            Func<HttpRequestMessage, HttpResponseMessage> responder,
            List<HttpRequestMessage> requests)
        {
            _responder = responder;
            _requests = requests;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            _requests.Add(request);
            return Task.FromResult(_responder(request));
        }
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        private readonly Dictionary<string, string> _values = [];

        public string? Get(string key) => _values.GetValueOrDefault(key);

        public void Save(string key, string value) => _values[key] = value;

        public void Delete(string key) => _values.Remove(key);
    }
}
