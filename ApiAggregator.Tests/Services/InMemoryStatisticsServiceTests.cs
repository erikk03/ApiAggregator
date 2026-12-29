using ApiAggregator.Core.Services;
using Microsoft.Extensions.Time.Testing;

namespace ApiAggregator.Tests.Services;

public sealed class InMemoryStatisticsServiceTests
{
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void RecordRequest_ClassifiesPerformanceBucketsAndComputesAverageAccurately()
    {
        var sut = new InMemoryStatisticsService(_timeProvider);

        sut.RecordRequest("GitHub", 0);
        sut.RecordRequest("GitHub", 99);
        sut.RecordRequest("github", 100);
        sut.RecordRequest("GitHub", 200);
        sut.RecordRequest("GitHub", 201);
        sut.RecordRequest("GitHub", 500);

        var response = sut.GetStatistics();

        var stats = Assert.Single(response.Statistics);
        Assert.Equal("GitHub", stats.ApiName);
        Assert.Equal(6, stats.TotalRequests);
        Assert.Equal(183.33, stats.AverageResponseTimeMs);
        Assert.Equal(2, stats.PerformanceBuckets.FastUnder100Ms);
        Assert.Equal(2, stats.PerformanceBuckets.Average100To200Ms);
        Assert.Equal(2, stats.PerformanceBuckets.SlowOver200Ms);
    }

    [Fact]
    public void GetRecentAverageResponseTimeMs_OnlyIncludesSamplesWithinWindow()
    {
        var sut = new InMemoryStatisticsService(_timeProvider);

        sut.RecordRequest("Wikipedia", 100);
        _timeProvider.Advance(TimeSpan.FromMinutes(6));
        sut.RecordRequest("Wikipedia", 400);
        sut.RecordRequest("Wikipedia", 600);

        var recentAvg = sut.GetRecentAverageResponseTimeMs("Wikipedia", TimeSpan.FromMinutes(5));
        var unknownAvg = sut.GetRecentAverageResponseTimeMs("UnknownApi", TimeSpan.FromMinutes(5));

        Assert.Equal(500.0, recentAvg);
        Assert.Null(unknownAvg);
    }

    [Fact]
    public async Task RecordRequest_AndGetStatistics_AreThreadSafeUnderHighConcurrency()
    {
        var sut = new InMemoryStatisticsService(_timeProvider);
        const int writerCount = 20;
        const int writesPerTask = 500;

        var writerTasks = Enumerable.Range(0, writerCount)
            .Select(workerId => Task.Run(() =>
            {
                for (var i = 0; i < writesPerTask; i++)
                {
                    var latency = ((workerId + i) % 3) switch
                    {
                        0 => 50L,
                        1 => 150L,
                        _ => 300L
                    };

                    sut.RecordRequest("GitHub", latency);
                    sut.RecordRequest("HackerNews", latency);
                }
            }))
            .ToArray();

        using var cts = new CancellationTokenSource();
        var readerToken = cts.Token;
        var readerTask = Task.Run(() =>
        {
            while (!readerToken.IsCancellationRequested)
            {
                var snapshot = sut.GetStatistics();
                foreach (var api in snapshot.Statistics)
                {
                    var bucketSum =
                        api.PerformanceBuckets.FastUnder100Ms +
                        api.PerformanceBuckets.Average100To200Ms +
                        api.PerformanceBuckets.SlowOver200Ms;

                    Assert.Equal(api.TotalRequests, bucketSum);
                }
            }
        }, CancellationToken.None);

        await Task.WhenAll(writerTasks);
        await cts.CancelAsync();
        await readerTask;

        var finalSnapshot = sut.GetStatistics();
        Assert.Equal(2, finalSnapshot.Statistics.Count);

        foreach (var api in finalSnapshot.Statistics)
        {
            Assert.Equal(writerCount * writesPerTask, api.TotalRequests);
            var bucketSum =
                api.PerformanceBuckets.FastUnder100Ms +
                api.PerformanceBuckets.Average100To200Ms +
                api.PerformanceBuckets.SlowOver200Ms;
            Assert.Equal(api.TotalRequests, bucketSum);
        }
    }
}
