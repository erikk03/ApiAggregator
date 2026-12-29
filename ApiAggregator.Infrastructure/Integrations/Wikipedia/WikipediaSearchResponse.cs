using System.Text.Json.Serialization;

namespace ApiAggregator.Infrastructure.Integrations.Wikipedia;

internal sealed record WikipediaSearchResponse(
    [property: JsonPropertyName("query")] WikipediaQueryResult? Query);

internal sealed record WikipediaQueryResult(
    [property: JsonPropertyName("search")] IReadOnlyList<WikipediaSearchItem>? Search);

internal sealed record WikipediaSearchItem(
    [property: JsonPropertyName("pageid")] long PageId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("snippet")] string? Snippet,
    [property: JsonPropertyName("wordcount")] int WordCount,
    [property: JsonPropertyName("timestamp")] DateTimeOffset Timestamp);
