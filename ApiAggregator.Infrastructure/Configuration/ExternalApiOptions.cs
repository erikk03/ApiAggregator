namespace ApiAggregator.Infrastructure.Configuration;

public sealed class ExternalApiOptions
{
    public const string SectionName = "ExternalApis";

    public GitHubOptions GitHub { get; init; } = new();
    public HackerNewsOptions HackerNews { get; init; } = new();
    public WikipediaOptions Wikipedia { get; init; } = new();
    public ResilienceOptions Resilience { get; init; } = new();
}

public sealed class GitHubOptions
{
    public string BaseUrl { get; init; } = "https://api.github.com/";
    public string UserAgent { get; init; } = "ApiAggregator/1.0";
    public string? ApiToken { get; init; }
}

public sealed class HackerNewsOptions
{
    public string BaseUrl { get; init; } = "https://hn.algolia.com/api/v1/";
}

public sealed class WikipediaOptions
{
    public string BaseUrl { get; init; } = "https://en.wikipedia.org/";
    public string UserAgent { get; init; } = "ApiAggregator/1.0 (https://github.com/api-aggregator)";
}

public sealed class ResilienceOptions
{
    public int MaxRetryAttempts { get; init; } = 2;
    public int RetryDelayMs { get; init; } = 300;
    public int AttemptTimeoutSeconds { get; init; } = 5;
    public int TotalRequestTimeoutSeconds { get; init; } = 12;
}
