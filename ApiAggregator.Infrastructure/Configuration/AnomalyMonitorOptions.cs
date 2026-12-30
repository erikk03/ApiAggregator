namespace ApiAggregator.Infrastructure.Configuration;

public sealed class AnomalyMonitorOptions
{
    public const string SectionName = "PerformanceAnomalyMonitor";

    public int CheckIntervalSeconds { get; init; } = 60;
    public int WindowMinutes { get; init; } = 5;
    public double ThresholdMultiplier { get; init; } = 1.5;
    public int MinimumRequests { get; init; } = 3;
}
