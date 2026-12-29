using ApiAggregator.Core.Configuration;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Core.Services;

public sealed class AggregationService(
    IEnumerable<IExternalApiProvider> providers,
    IMemoryCache cache,
    IOptions<AggregationCacheOptions> cacheOptions,
    IStatisticsService statisticsService,
    TimeProvider timeProvider,
    ILogger<AggregationService> logger) : IAggregationService
{
    private const int MinLimitPerProvider = 1;
    private const int MaxLimitPerProvider = 50;

    public async Task<AggregationResponse> AggregateAsync(
        AggregationQuery query,
        CancellationToken cancellationToken = default)
    {
        ValidateQuery(query);

        var normalizedQuery = query.Query.Trim();
        var limit = Math.Clamp(query.LimitPerProvider, MinLimitPerProvider, MaxLimitPerProvider);
        var selectedProviders = SelectProviders(query);

        var providerTasks = selectedProviders
            .Select(provider => FetchFromProviderAsync(provider, normalizedQuery, limit, cancellationToken))
            .ToArray();

        var results = await Task.WhenAll(providerTasks);

        var providerStatuses = results
            .Select(r => r.Status)
            .ToList();

        var filteredItems = ApplyFilters(results.SelectMany(r => r.Items), query);
        var sortedItems = ApplySorting(filteredItems, query.SortBy, query.SortOrder).ToList();

        return new AggregationResponse(
            Query: normalizedQuery,
            TotalCount: sortedItems.Count,
            GeneratedAt: timeProvider.GetUtcNow(),
            Providers: providerStatuses,
            Items: sortedItems);
    }

    private static void ValidateQuery(AggregationQuery query)
    {
        if (string.IsNullOrWhiteSpace(query.Query))
        {
            throw new ArgumentException("Query parameter cannot be empty.", nameof(query));
        }

        if (query.FromDate.HasValue && query.ToDate.HasValue && query.FromDate > query.ToDate)
        {
            throw new ArgumentException("fromDate cannot be later than toDate.", nameof(query));
        }
    }

    private IEnumerable<IExternalApiProvider> SelectProviders(AggregationQuery query)
    {
        var selected = providers;

        if (!string.IsNullOrWhiteSpace(query.Source))
        {
            selected = selected.Where(p =>
                p.Name.Equals(query.Source.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            selected = selected.Where(p =>
                p.Category.Equals(query.Category.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        return selected;
    }

    private async Task<ProviderFetchOutcome> FetchFromProviderAsync(
        IExternalApiProvider provider,
        string normalizedQuery,
        int limit,
        CancellationToken cancellationToken)
    {
        var normalizedKeyPart = normalizedQuery.ToLowerInvariant();
        var freshCacheKey = $"agg:fresh:{provider.Name}:{normalizedKeyPart}:{limit}";
        var staleCacheKey = $"agg:stale:{provider.Name}:{normalizedKeyPart}:{limit}";

        if (cache.TryGetValue(freshCacheKey, out IReadOnlyList<AggregatedItem>? cachedItems) &&
            cachedItems is not null)
        {
            return new ProviderFetchOutcome(
                cachedItems,
                new ProviderExecutionStatus(
                    provider.Name,
                    provider.Category,
                    ProviderFetchStatus.Cached,
                    cachedItems.Count,
                    ElapsedMs: 0));
        }

        var startedAt = timeProvider.GetTimestamp();

        try
        {
            var items = await provider.FetchAsync(normalizedQuery, limit, cancellationToken);
            var elapsedMs = (long)timeProvider.GetElapsedTime(startedAt).TotalMilliseconds;
            statisticsService.RecordRequest(provider.Name, elapsedMs);

            var options = cacheOptions.Value;
            cache.Set(freshCacheKey, items, TimeSpan.FromSeconds(options.FreshCacheDurationSeconds));
            cache.Set(staleCacheKey, items, TimeSpan.FromSeconds(options.StaleFallbackCacheDurationSeconds));

            return new ProviderFetchOutcome(
                items,
                new ProviderExecutionStatus(
                    provider.Name,
                    provider.Category,
                    ProviderFetchStatus.Success,
                    items.Count,
                    elapsedMs));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var elapsedMs = (long)timeProvider.GetElapsedTime(startedAt).TotalMilliseconds;
            statisticsService.RecordRequest(provider.Name, elapsedMs);

            logger.LogWarning(
                ex,
                "Provider {ProviderName} failed after {ElapsedMs}ms for query '{Query}'. Attempting fallback.",
                provider.Name,
                elapsedMs,
                normalizedQuery);

            if (cache.TryGetValue(staleCacheKey, out IReadOnlyList<AggregatedItem>? staleItems) &&
                staleItems is not null)
            {
                return new ProviderFetchOutcome(
                    staleItems,
                    new ProviderExecutionStatus(
                        provider.Name,
                        provider.Category,
                        ProviderFetchStatus.FallbackStaleCache,
                        staleItems.Count,
                        elapsedMs,
                        ex.Message));
            }

            return new ProviderFetchOutcome(
                [],
                new ProviderExecutionStatus(
                    provider.Name,
                    provider.Category,
                    ProviderFetchStatus.Failed,
                    ItemCount: 0,
                    elapsedMs,
                    ex.Message));
        }
    }

    private static IEnumerable<AggregatedItem> ApplyFilters(
        IEnumerable<AggregatedItem> items,
        AggregationQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Source))
        {
            var source = query.Source.Trim();
            items = items.Where(i => i.Source.Equals(source, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            var category = query.Category.Trim();
            items = items.Where(i => i.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
        }

        if (query.FromDate.HasValue)
        {
            items = items.Where(i => i.PublishedAt >= query.FromDate.Value);
        }

        if (query.ToDate.HasValue)
        {
            items = items.Where(i => i.PublishedAt <= query.ToDate.Value);
        }

        return items;
    }

    private static IEnumerable<AggregatedItem> ApplySorting(
        IEnumerable<AggregatedItem> items,
        SortField sortBy,
        SortDirection sortOrder)
    {
        return (sortBy, sortOrder) switch
        {
            (SortField.Date, SortDirection.Ascending) => items.OrderBy(i => i.PublishedAt),
            (SortField.Date, SortDirection.Descending) => items.OrderByDescending(i => i.PublishedAt),
            (SortField.Title, SortDirection.Ascending) => items.OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            (SortField.Title, SortDirection.Descending) => items.OrderByDescending(i => i.Title, StringComparer.OrdinalIgnoreCase),
            (SortField.Relevance, SortDirection.Ascending) => items.OrderBy(i => i.RelevanceScore),
            _ => items.OrderByDescending(i => i.RelevanceScore)
        };
    }

    private sealed record ProviderFetchOutcome(
        IReadOnlyList<AggregatedItem> Items,
        ProviderExecutionStatus Status);
}
