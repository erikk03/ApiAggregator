using System.Text.Json.Serialization;

namespace ApiAggregator.Infrastructure.Integrations.GitHub;

internal sealed record GitHubSearchResponse(
    [property: JsonPropertyName("items")] IReadOnlyList<GitHubRepositoryItem>? Items);

internal sealed record GitHubRepositoryItem(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("html_url")] string HtmlUrl,
    [property: JsonPropertyName("stargazers_count")] int StargazersCount,
    [property: JsonPropertyName("language")] string? Language,
    [property: JsonPropertyName("pushed_at")] DateTimeOffset? PushedAt,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);
