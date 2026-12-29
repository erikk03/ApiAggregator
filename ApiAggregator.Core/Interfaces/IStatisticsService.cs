using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Interfaces;

public interface IStatisticsService
{
    void RecordRequest(string apiName, long responseTimeMs);
    StatisticsResponse GetStatistics();
    double? GetRecentAverageResponseTimeMs(string apiName, TimeSpan window);
}
