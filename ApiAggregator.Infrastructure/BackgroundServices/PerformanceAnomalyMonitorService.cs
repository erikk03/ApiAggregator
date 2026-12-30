using ApiAggregator.Core.Interfaces;
using ApiAggregator.Infrastructure.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Infrastructure.BackgroundServices;

public sealed class PerformanceAnomalyMonitorService(
    IStatisticsService statisticsService,
    IOptions<AnomalyMonitorOptions> options,
    TimeProvider timeProvider,
    ILogger<PerformanceAnomalyMonitorService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, options.Value.CheckIntervalSeconds));
        using var timer = new PeriodicTimer(interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            AnalyzePerformance();
        }
    }

    public void AnalyzePerformance()
    {
        var config = options.Value;
        var window = TimeSpan.FromMinutes(Math.Max(1, config.WindowMinutes));
        var snapshot = statisticsService.GetStatistics();

        foreach (var apiStats in snapshot.Statistics)
        {
            if (apiStats.TotalRequests < config.MinimumRequests || apiStats.AverageResponseTimeMs <= 0)
            {
                continue;
            }

            var recentAverage = statisticsService.GetRecentAverageResponseTimeMs(apiStats.ApiName, window);
            if (!recentAverage.HasValue)
            {
                continue;
            }

            var threshold = apiStats.AverageResponseTimeMs * config.ThresholdMultiplier;
            if (recentAverage.Value <= threshold)
            {
                continue;
            }

            var increasePercent =
                (recentAverage.Value - apiStats.AverageResponseTimeMs) / apiStats.AverageResponseTimeMs * 100.0;

            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    "Performance anomaly detected for {ApiName}: last {WindowMinutes}m average ({RecentAvgMs}ms) exceeds overall average ({OverallAvgMs}ms) by {IncreasePercent:F1}%.",
                    apiStats.ApiName,
                    config.WindowMinutes,
                    recentAverage.Value,
                    apiStats.AverageResponseTimeMs,
                    increasePercent);
            }
        }
    }
}
