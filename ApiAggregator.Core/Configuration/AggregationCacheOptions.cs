namespace ApiAggregator.Core.Configuration;

public sealed class AggregationCacheOptions
{
    public const string SectionName = "AggregationCache";

    public int FreshCacheDurationSeconds { get; init; } = 120;
    public int StaleFallbackCacheDurationSeconds { get; init; } = 1800;
}
