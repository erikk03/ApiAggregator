using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ApiAggregator.Core;

public static class DependencyInjection
{
    public static IServiceCollection AddCore(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IStatisticsService, InMemoryStatisticsService>();
        services.AddScoped<IAggregationService, AggregationService>();

        return services;
    }
}
