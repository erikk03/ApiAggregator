using System.Text.Json.Serialization;

namespace ApiAggregator.Infrastructure.Integrations.HackerNews;

internal sealed record HackerNewsSearchResponse(
    [property: JsonPropertyName("hits")] IReadOnlyList<HackerNewsHit>? Hits);

internal sealed record HackerNewsHit(
    [property: JsonPropertyName("objectID")] string ObjectId,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("url")] string? Url,
    [property: JsonPropertyName("author")] string? Author,
    [property: JsonPropertyName("points")] int? Points,
    [property: JsonPropertyName("num_comments")] int? NumComments,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);
