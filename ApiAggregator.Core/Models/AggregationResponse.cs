namespace ApiAggregator.Core.Models;

public enum ProviderFetchStatus
{
    Success,
    Cached,
    FallbackStaleCache,
    Failed
}

public sealed record ProviderExecutionStatus(
    string ProviderName,
    string Category,
    ProviderFetchStatus Status,
    int ItemCount,
    long ElapsedMs,
    string? ErrorMessage = null);

public sealed record AggregationResponse(
    string Query,
    int TotalCount,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ProviderExecutionStatus> Providers,
    IReadOnlyList<AggregatedItem> Items);
