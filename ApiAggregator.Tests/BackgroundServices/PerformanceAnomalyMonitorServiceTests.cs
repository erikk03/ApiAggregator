using ApiAggregator.Core.Services;
using ApiAggregator.Infrastructure.BackgroundServices;
using ApiAggregator.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ApiAggregator.Tests.BackgroundServices;

public sealed class PerformanceAnomalyMonitorServiceTests
{
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void AnalyzePerformance_LogsWarning_WhenRecentAverageExceedsOverallAverageByMoreThan50Percent()
    {
        var statistics = new InMemoryStatisticsService(_timeProvider);
        for (var i = 0; i < 4; i++)
        {
            statistics.RecordRequest("GitHub", 100);
        }

        _timeProvider.Advance(TimeSpan.FromMinutes(6));
        statistics.RecordRequest("GitHub", 500);
        statistics.RecordRequest("GitHub", 500);

        var logger = new CapturingLogger<PerformanceAnomalyMonitorService>();
        var options = Options.Create(new AnomalyMonitorOptions
        {
            WindowMinutes = 5,
            ThresholdMultiplier = 1.5,
            MinimumRequests = 3
        });

        using var sut = new PerformanceAnomalyMonitorService(statistics, options, _timeProvider, logger);

        sut.AnalyzePerformance();

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("GitHub", entry.Message);
        Assert.Contains("500ms", entry.Message);
    }

    [Fact]
    public void AnalyzePerformance_DoesNotLogWarning_WhenRecentAverageIsWithinThreshold()
    {
        var statistics = new InMemoryStatisticsService(_timeProvider);
        for (var i = 0; i < 4; i++)
        {
            statistics.RecordRequest("Wikipedia", 100);
        }

        _timeProvider.Advance(TimeSpan.FromMinutes(6));
        statistics.RecordRequest("Wikipedia", 120);

        var logger = new CapturingLogger<PerformanceAnomalyMonitorService>();
        var options = Options.Create(new AnomalyMonitorOptions
        {
            WindowMinutes = 5,
            ThresholdMultiplier = 1.5,
            MinimumRequests = 3
        });

        using var sut = new PerformanceAnomalyMonitorService(statistics, options, _timeProvider, logger);

        sut.AnalyzePerformance();

        Assert.Empty(logger.Entries);
    }

    [Fact]
    public void AnalyzePerformance_DoesNotLogWarning_WhenRequestCountIsBelowMinimum()
    {
        var statistics = new InMemoryStatisticsService(_timeProvider);
        statistics.RecordRequest("HackerNews", 50);
        _timeProvider.Advance(TimeSpan.FromMinutes(6));
        statistics.RecordRequest("HackerNews", 500);

        var logger = new CapturingLogger<PerformanceAnomalyMonitorService>();
        var options = Options.Create(new AnomalyMonitorOptions
        {
            WindowMinutes = 5,
            ThresholdMultiplier = 1.5,
            MinimumRequests = 3
        });

        using var sut = new PerformanceAnomalyMonitorService(statistics, options, _timeProvider, logger);

        sut.AnalyzePerformance();

        Assert.Empty(logger.Entries);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
