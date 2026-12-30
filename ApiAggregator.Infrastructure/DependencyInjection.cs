using System.Net.Http.Headers;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Infrastructure.BackgroundServices;
using ApiAggregator.Infrastructure.Configuration;
using ApiAggregator.Infrastructure.Integrations.GitHub;
using ApiAggregator.Infrastructure.Integrations.HackerNews;
using ApiAggregator.Infrastructure.Integrations.Wikipedia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Polly;

namespace ApiAggregator.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var section = configuration.GetSection(ExternalApiOptions.SectionName);
        services.Configure<ExternalApiOptions>(section);

        var options = section.Get<ExternalApiOptions>() ?? new ExternalApiOptions();

        services.AddHttpClient<GitHubApiProvider>(client =>
            {
                client.BaseAddress = new Uri(options.GitHub.BaseUrl);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(options.GitHub.UserAgent);
                client.DefaultRequestHeaders.Accept.Add(
                    new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

                if (!string.IsNullOrWhiteSpace(options.GitHub.ApiToken))
                {
                    client.DefaultRequestHeaders.Authorization =
                        new AuthenticationHeaderValue("Bearer", options.GitHub.ApiToken);
                }
            })
            .AddResiliencePolicy(options.Resilience);

        services.AddHttpClient<HackerNewsApiProvider>(client =>
            {
                client.BaseAddress = new Uri(options.HackerNews.BaseUrl);
            })
            .AddResiliencePolicy(options.Resilience);

        services.AddHttpClient<WikipediaApiProvider>(client =>
            {
                client.BaseAddress = new Uri(options.Wikipedia.BaseUrl);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(options.Wikipedia.UserAgent);
            })
            .AddResiliencePolicy(options.Resilience);

        services.AddTransient<IExternalApiProvider>(sp => sp.GetRequiredService<GitHubApiProvider>());
        services.AddTransient<IExternalApiProvider>(sp => sp.GetRequiredService<HackerNewsApiProvider>());
        services.AddTransient<IExternalApiProvider>(sp => sp.GetRequiredService<WikipediaApiProvider>());

        services.Configure<AnomalyMonitorOptions>(
            configuration.GetSection(AnomalyMonitorOptions.SectionName));
        services.AddHostedService<PerformanceAnomalyMonitorService>();

        return services;
    }

    private static void AddResiliencePolicy(
        this IHttpClientBuilder builder,
        ResilienceOptions resilience)
    {
        builder.AddStandardResilienceHandler(handler =>
        {
            handler.Retry.MaxRetryAttempts = resilience.MaxRetryAttempts;
            handler.Retry.Delay = TimeSpan.FromMilliseconds(resilience.RetryDelayMs);
            handler.Retry.BackoffType = DelayBackoffType.Exponential;
            handler.Retry.UseJitter = true;

            handler.AttemptTimeout.Timeout = TimeSpan.FromSeconds(resilience.AttemptTimeoutSeconds);
            handler.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(resilience.TotalRequestTimeoutSeconds);
            handler.CircuitBreaker.SamplingDuration =
                TimeSpan.FromSeconds(Math.Max(10, resilience.AttemptTimeoutSeconds * 2));
        });
    }
}
