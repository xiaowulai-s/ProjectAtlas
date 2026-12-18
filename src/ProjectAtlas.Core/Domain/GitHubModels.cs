namespace ProjectAtlas.Core.Domain;

public sealed class GitHubLanguageShare
{
    public string Name { get; set; } = string.Empty;
    public long Bytes { get; set; }
    public double Percentage { get; set; }
}

public sealed class GitHubRepositoryCache
{
    public Guid ProjectId { get; set; }
    public string RepositoryFullName { get; set; } = string.Empty;
    public string RepositoryUrl { get; set; } = string.Empty;
    public string DefaultBranch { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Topics { get; set; } = [];
    public int Stars { get; set; }
    public int Forks { get; set; }
    public string ETag { get; set; } = string.Empty;
    public string LanguagesETag { get; set; } = string.Empty;
    public List<GitHubLanguageShare> Languages { get; set; } = [];
    public DateTimeOffset FetchedAt { get; set; }
    public DateTimeOffset? MetadataFetchedAt { get; set; }
    public string? LastError { get; set; }
    public int RateLimitRemaining { get; set; } = -1;
    public DateTimeOffset? RateLimitResetAt { get; set; }
    public string LanguagesRawJson { get; set; } = "{}";

    public bool HasMetadata => MetadataFetchedAt is not null;

    public string TopLanguageSummary => Languages.Count == 0
        ? string.Empty
        : string.Join(
            " · ",
            Languages.Take(3).Select(language => $"{language.Name} {language.Percentage:0.#}%"));
}

public sealed class GitHubLanguageBarSegment
{
    public string Name { get; set; } = string.Empty;
    public double Percentage { get; set; }
    public double WidthWeight { get; set; }
    public string ColorHex { get; set; } = "#CBD5E1";
    public string Label { get; set; } = string.Empty;
}
