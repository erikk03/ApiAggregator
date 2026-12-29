using ApiAggregator.Core.Configuration;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using ApiAggregator.Core.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ApiAggregator.Tests.Services;

public sealed class AggregationServiceTests : IDisposable
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly IStatisticsService _statistics = Substitute.For<IStatisticsService>();

    private readonly IOptions<AggregationCacheOptions> _cacheOptions = Options.Create(new AggregationCacheOptions
    {
        FreshCacheDurationSeconds = 120,
        StaleFallbackCacheDurationSeconds = 1800
    });

    public void Dispose() => _cache.Dispose();

    [Fact]
    public async Task AggregateAsync_CallsAllProvidersInParallel_AndMergesResults()
    {
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var startedCount = 0;

        var providers = new[]
        {
            CreateConcurrentProvider("GitHub", "repositories", 90),
            CreateConcurrentProvider("HackerNews", "news", 70),
            CreateConcurrentProvider("Wikipedia", "knowledge", 80)
        };

        var sut = CreateSut(providers);

        var response = await sut.AggregateAsync(new AggregationQuery { Query = "dotnet" });

        Assert.Equal(3, response.TotalCount);
        Assert.Equal(3, response.Providers.Count);
        Assert.All(response.Providers, p => Assert.Equal(ProviderFetchStatus.Success, p.Status));
        Assert.Equal(["GitHub", "Wikipedia", "HackerNews"], response.Items.Select(i => i.Source).ToArray());
        return;

        IExternalApiProvider CreateConcurrentProvider(string name, string category, double score)
        {
            var provider = Substitute.For<IExternalApiProvider>();
            provider.Name.Returns(name);
            provider.Category.Returns(category);
            provider.FetchAsync("dotnet", 10, Arg.Any<CancellationToken>())
                .Returns(async _ =>
                {
                    if (Interlocked.Increment(ref startedCount) == 3)
                    {
                        barrier.TrySetResult();
                    }

                    await barrier.Task.WaitAsync(TimeSpan.FromSeconds(2));
                    return
                    [
                        CreateItem($"{name}:1", name, category, $"{name} Title", score, _timeProvider.GetUtcNow())
                    ];
                });
            return provider;
        }
    }

    [Fact]
    public async Task AggregateAsync_WhenOneProviderFails_ReturnsPartialResultsGracefully()
    {
        var github = CreateProvider("GitHub", "repositories",
            CreateItem("gh:1", "GitHub", "repositories", "dotnet/runtime", 95, _timeProvider.GetUtcNow()));

        var hackerNews = Substitute.For<IExternalApiProvider>();
        hackerNews.Name.Returns("HackerNews");
        hackerNews.Category.Returns("news");
        hackerNews.FetchAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Upstream 503"));

        var sut = CreateSut([github, hackerNews]);

        var response = await sut.AggregateAsync(new AggregationQuery { Query = "dotnet" });

        Assert.Equal(1, response.TotalCount);
        Assert.Single(response.Items);
        Assert.Equal("GitHub", response.Items[0].Source);

        var failedStatus = response.Providers.Single(p => p.ProviderName == "HackerNews");
        Assert.Equal(ProviderFetchStatus.Failed, failedStatus.Status);
        Assert.Equal(0, failedStatus.ItemCount);
        Assert.Contains("Upstream 503", failedStatus.ErrorMessage);
    }

    [Fact]
    public async Task AggregateAsync_WhenFreshCacheExpiresAndProviderFails_ReturnsStaleCacheFallback()
    {
        var cachedItem = CreateItem("gh:1", "GitHub", "repositories", "dotnet/aspnetcore", 92, _timeProvider.GetUtcNow());
        var github = Substitute.For<IExternalApiProvider>();
        github.Name.Returns("GitHub");
        github.Category.Returns("repositories");

        var callCount = 0;
        github.FetchAsync("dotnet", 10, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                callCount++;
                return callCount == 1
                    ? Task.FromResult<IReadOnlyList<AggregatedItem>>([cachedItem])
                    : Task.FromException<IReadOnlyList<AggregatedItem>>(new HttpRequestException("GitHub down"));
            });

        var sut = CreateSut([github]);

        var firstResponse = await sut.AggregateAsync(new AggregationQuery { Query = "dotnet" });
        Assert.Equal(ProviderFetchStatus.Success, firstResponse.Providers[0].Status);

        _cache.Remove("agg:fresh:GitHub:dotnet:10");

        var fallbackResponse = await sut.AggregateAsync(new AggregationQuery { Query = "dotnet" });

        Assert.Equal(1, fallbackResponse.TotalCount);
        Assert.Equal("dotnet/aspnetcore", fallbackResponse.Items[0].Title);
        Assert.Equal(ProviderFetchStatus.FallbackStaleCache, fallbackResponse.Providers[0].Status);
        Assert.Contains("GitHub down", fallbackResponse.Providers[0].ErrorMessage);
    }

    [Fact]
    public async Task AggregateAsync_ServesFreshCacheOnSecondCall_WithoutCallingProviderOrRecordingStats()
    {
        var github = CreateProvider("GitHub", "repositories",
            CreateItem("gh:1", "GitHub", "repositories", "dotnet/runtime", 95, _timeProvider.GetUtcNow()));

        var sut = CreateSut([github]);

        var first = await sut.AggregateAsync(new AggregationQuery { Query = "dotnet" });
        var second = await sut.AggregateAsync(new AggregationQuery { Query = "dotnet" });

        Assert.Equal(ProviderFetchStatus.Success, first.Providers[0].Status);
        Assert.Equal(ProviderFetchStatus.Cached, second.Providers[0].Status);
        Assert.Equal(0, second.Providers[0].ElapsedMs);

        await github.Received(1).FetchAsync("dotnet", 10, Arg.Any<CancellationToken>());
        _statistics.Received(1).RecordRequest("GitHub", Arg.Any<long>());
    }

    [Fact]
    public async Task AggregateAsync_FiltersByCategorySourceAndDateRange_AndSkipsUnselectedProviders()
    {
        var oldDate = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var recentDate = new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);

        var github = CreateProvider("GitHub", "repositories",
            CreateItem("gh:1", "GitHub", "repositories", "Old Repo", 80, oldDate),
            CreateItem("gh:2", "GitHub", "repositories", "New Repo", 85, recentDate));

        var hackerNews = CreateProvider("HackerNews", "news",
            CreateItem("hn:1", "HackerNews", "news", "HN Story", 90, recentDate));

        var sut = CreateSut([github, hackerNews]);

        var response = await sut.AggregateAsync(new AggregationQuery
        {
            Query = "dotnet",
            Category = "repositories",
            FromDate = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ToDate = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero)
        });

        Assert.Single(response.Items);
        Assert.Equal("New Repo", response.Items[0].Title);
        Assert.Single(response.Providers);
        await hackerNews.DidNotReceive().FetchAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(SortField.Date, SortDirection.Ascending, new[] { "Beta", "Alpha", "Gamma" })]
    [InlineData(SortField.Date, SortDirection.Descending, new[] { "Gamma", "Alpha", "Beta" })]
    [InlineData(SortField.Title, SortDirection.Ascending, new[] { "Alpha", "Beta", "Gamma" })]
    [InlineData(SortField.Title, SortDirection.Descending, new[] { "Gamma", "Beta", "Alpha" })]
    [InlineData(SortField.Relevance, SortDirection.Ascending, new[] { "Gamma", "Alpha", "Beta" })]
    [InlineData(SortField.Relevance, SortDirection.Descending, new[] { "Beta", "Alpha", "Gamma" })]
    public async Task AggregateAsync_SortsItemsByRequestedFieldAndDirection(
        SortField sortBy,
        SortDirection sortOrder,
        string[] expectedOrder)
    {
        var provider = CreateProvider("GitHub", "repositories",
            CreateItem("1", "GitHub", "repositories", "Alpha", 50, new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)),
            CreateItem("2", "GitHub", "repositories", "Beta", 90, new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            CreateItem("3", "GitHub", "repositories", "Gamma", 20, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        var sut = CreateSut([provider]);

        var response = await sut.AggregateAsync(new AggregationQuery
        {
            Query = "dotnet",
            SortBy = sortBy,
            SortOrder = sortOrder
        });

        Assert.Equal(expectedOrder, response.Items.Select(i => i.Title).ToArray());
    }

    [Fact]
    public async Task AggregateAsync_ThrowsArgumentException_WhenQueryIsEmptyOrDateRangeInvalid()
    {
        var sut = CreateSut([]);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            sut.AggregateAsync(new AggregationQuery { Query = "   " }));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            sut.AggregateAsync(new AggregationQuery
            {
                Query = "dotnet",
                FromDate = new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero),
                ToDate = new DateTimeOffset(2025, 5, 1, 0, 0, 0, TimeSpan.Zero)
            }));
    }

    [Fact]
    public async Task AggregateAsync_PropagatesCancellation_WhenClientCancels()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var provider = Substitute.For<IExternalApiProvider>();
        provider.Name.Returns("GitHub");
        provider.Category.Returns("repositories");
        provider.FetchAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        var sut = CreateSut([provider]);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.AggregateAsync(new AggregationQuery { Query = "dotnet" }, cts.Token));
    }

    private AggregationService CreateSut(IEnumerable<IExternalApiProvider> providers) =>
        new(providers, _cache, _cacheOptions, _statistics, _timeProvider, NullLogger<AggregationService>.Instance);

    private static IExternalApiProvider CreateProvider(string name, string category, params AggregatedItem[] items)
    {
        var provider = Substitute.For<IExternalApiProvider>();
        provider.Name.Returns(name);
        provider.Category.Returns(category);
        provider.FetchAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<AggregatedItem>>(items));
        return provider;
    }

    private static AggregatedItem CreateItem(
        string id,
        string source,
        string category,
        string title,
        double relevance,
        DateTimeOffset publishedAt) =>
        new()
        {
            Id = id,
            Source = source,
            Category = category,
            Title = title,
            Summary = "Summary",
            Url = "https://example.com",
            PublishedAt = publishedAt,
            RelevanceScore = relevance
        };
}
