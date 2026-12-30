using System.Collections.Concurrent;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Services;

public sealed class InMemoryStatisticsService(TimeProvider timeProvider) : IStatisticsService
{
    private const long FastThresholdMs = 100;
    private const long SlowThresholdMs = 200;
    private static readonly TimeSpan MaxSampleRetention = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, ApiMetricsState> _metrics =
        new(StringComparer.OrdinalIgnoreCase);

    public void RecordRequest(string apiName, long responseTimeMs)
    {
        if (string.IsNullOrWhiteSpace(apiName))
        {
            return;
        }

        var sanitizedDuration = Math.Max(0, responseTimeMs);
        var now = timeProvider.GetUtcNow();
        var state = _metrics.GetOrAdd(apiName, static name => new ApiMetricsState(name));

        state.Record(sanitizedDuration, now);
    }

    public StatisticsResponse GetStatistics()
    {
        var snapshots = _metrics.Values
            .Select(state => state.GetSnapshot())
            .OrderBy(dto => dto.ApiName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new StatisticsResponse(timeProvider.GetUtcNow(), snapshots);
    }

    public double? GetRecentAverageResponseTimeMs(string apiName, TimeSpan window)
    {
        if (!_metrics.TryGetValue(apiName, out var state))
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        return state.GetRecentAverage(now - window, now - MaxSampleRetention);
    }

    private sealed class ApiMetricsState(string apiName)
    {
        private readonly Lock _lock = new();
        private readonly Queue<(DateTimeOffset Timestamp, long DurationMs)> _recentSamples = new();

        private long _totalRequests;
        private long _totalResponseTimeMs;
        private long _fastCount;
        private long _averageCount;
        private long _slowCount;

        public void Record(long durationMs, DateTimeOffset timestamp)
        {
            using (_lock.EnterScope())
            {
                _totalRequests++;
                _totalResponseTimeMs += durationMs;

                switch (durationMs)
                {
                    case < FastThresholdMs:
                        _fastCount++;
                        break;
                    case <= SlowThresholdMs:
                        _averageCount++;
                        break;
                    default:
                        _slowCount++;
                        break;
                }

                _recentSamples.Enqueue((timestamp, durationMs));
                PruneExpiredSamples(timestamp - MaxSampleRetention);
            }
        }

        public ApiStatisticsDto GetSnapshot()
        {
            using (_lock.EnterScope())
            {
                var average = _totalRequests == 0
                    ? 0.0
                    : Math.Round((double)_totalResponseTimeMs / _totalRequests, 2);

                return new ApiStatisticsDto(
                    ApiName: apiName,
                    TotalRequests: _totalRequests,
                    AverageResponseTimeMs: average,
                    PerformanceBuckets: new PerformanceBucketsDto(
                        FastUnder100Ms: _fastCount,
                        Average100To200Ms: _averageCount,
                        SlowOver200Ms: _slowCount));
            }
        }

        public double? GetRecentAverage(DateTimeOffset windowCutoff, DateTimeOffset retentionCutoff)
        {
            using (_lock.EnterScope())
            {
                PruneExpiredSamples(retentionCutoff);

                long count = 0;
                long total = 0;

                foreach (var sample in _recentSamples.Where(sample => sample.Timestamp >= windowCutoff))
                {
                    count++;
                    total += sample.DurationMs;
                }

                return count == 0 ? null : Math.Round((double)total / count, 2);
            }
        }

        private void PruneExpiredSamples(DateTimeOffset retentionCutoff)
        {
            while (_recentSamples.Count > 0 && _recentSamples.Peek().Timestamp < retentionCutoff)
            {
                _recentSamples.Dequeue();
            }
        }
    }
}
