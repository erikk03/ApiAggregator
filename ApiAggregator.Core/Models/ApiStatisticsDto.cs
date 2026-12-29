namespace ApiAggregator.Core.Models;

public sealed record PerformanceBucketsDto(
    long FastUnder100Ms,
    long Average100To200Ms,
    long SlowOver200Ms);

public sealed record ApiStatisticsDto(
    string ApiName,
    long TotalRequests,
    double AverageResponseTimeMs,
    PerformanceBucketsDto PerformanceBuckets);

public sealed record StatisticsResponse(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ApiStatisticsDto> Statistics);
