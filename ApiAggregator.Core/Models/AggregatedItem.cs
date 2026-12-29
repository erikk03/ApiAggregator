namespace ApiAggregator.Core.Models;

public sealed record AggregatedItem
{
    public required string Id { get; init; }
    public required string Source { get; init; }
    public required string Category { get; init; }
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public required string Url { get; init; }
    public required DateTimeOffset PublishedAt { get; init; }
    public double RelevanceScore { get; init; }
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }
}
