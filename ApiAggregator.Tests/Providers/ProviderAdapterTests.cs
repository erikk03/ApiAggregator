using System.Net;
using ApiAggregator.Infrastructure.Integrations.GitHub;
using ApiAggregator.Infrastructure.Integrations.HackerNews;
using ApiAggregator.Infrastructure.Integrations.Wikipedia;

namespace ApiAggregator.Tests.Providers;

public sealed class ProviderAdapterTests
{
    [Fact]
    public async Task GitHubApiProvider_MapsResponseToAggregatedItems()
    {
        const string json = """
        {
          "items": [
            {
              "id": 42,
              "full_name": "dotnet/runtime",
              "description": ".NET is a cross-platform runtime",
              "html_url": "https://github.com/dotnet/runtime",
              "stargazers_count": 15000,
              "language": "C#",
              "pushed_at": "2026-12-20T10:00:00Z",
              "created_at": "2019-01-01T00:00:00Z"
            }
          ]
        }
        """;

        using var httpClient = CreateHttpClient("https://api.github.com/", _ => StubHttpMessageHandler.JsonResponse(json));
        var sut = new GitHubApiProvider(httpClient);

        var items = await sut.FetchAsync("dotnet", 5);

        var item = Assert.Single(items);
        Assert.Equal("github:42", item.Id);
        Assert.Equal("GitHub", item.Source);
        Assert.Equal("repositories", item.Category);
        Assert.Equal("dotnet/runtime", item.Title);
        Assert.Equal("C#", item.Metadata?["language"]);
        Assert.Equal("15000", item.Metadata?["stars"]);
        Assert.InRange(item.RelevanceScore, 80, 100);
    }

    [Fact]
    public async Task HackerNewsApiProvider_MapsHitsAndFallsBackToItemUrlWhenMissing()
    {
        const string json = """
        {
          "hits": [
            {
              "objectID": "999111",
              "title": "Ask HN: Best .NET 10 features?",
              "url": null,
              "author": "devuser",
              "points": 120,
              "num_comments": 45,
              "created_at": "2026-12-25T15:30:00Z"
            },
            {
              "objectID": "999112",
              "title": "",
              "url": "https://example.com",
              "author": "ignored",
              "points": 10,
              "num_comments": 0,
              "created_at": "2026-12-25T15:30:00Z"
            }
          ]
        }
        """;

        using var httpClient = CreateHttpClient("https://hn.algolia.com/api/v1/", _ => StubHttpMessageHandler.JsonResponse(json));
        var sut = new HackerNewsApiProvider(httpClient);

        var items = await sut.FetchAsync("dotnet", 5);

        var item = Assert.Single(items);
        Assert.Equal("hn:999111", item.Id);
        Assert.Equal("https://news.ycombinator.com/item?id=999111", item.Url);
        Assert.Equal("news", item.Category);
        Assert.InRange(item.RelevanceScore, 50, 60);
    }

    [Fact]
    public async Task WikipediaApiProvider_StripsHtmlTagsAndDecodesEntities()
    {
        const string json = """
        {
          "query": {
            "search": [
              {
                "pageid": 12345,
                "title": "ASP.NET Core",
                "snippet": "An open-source <span class=\"searchmatch\">.NET</span> &amp; web framework.",
                "wordcount": 1500,
                "timestamp": "2026-12-10T08:00:00Z"
              }
            ]
          }
        }
        """;

        using var httpClient = CreateHttpClient("https://en.wikipedia.org/", _ => StubHttpMessageHandler.JsonResponse(json));
        var sut = new WikipediaApiProvider(httpClient);

        var items = await sut.FetchAsync("dotnet", 5);

        var item = Assert.Single(items);
        Assert.Equal("wiki:12345", item.Id);
        Assert.Equal("An open-source .NET & web framework.", item.Summary);
        Assert.Equal("https://en.wikipedia.org/wiki/ASP.NET_Core", item.Url);
        Assert.Equal(100.0, item.RelevanceScore);
    }

    [Fact]
    public async Task Provider_ThrowsHttpRequestException_OnNonSuccessStatusCode()
    {
        using var httpClient = CreateHttpClient("https://api.github.com/", _ =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var sut = new GitHubApiProvider(httpClient);

        await Assert.ThrowsAsync<HttpRequestException>(() => sut.FetchAsync("dotnet", 5));
    }

    private static HttpClient CreateHttpClient(string baseUrl, Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var client = new HttpClient(new StubHttpMessageHandler(responder));
        client.BaseAddress = new Uri(baseUrl);
        return client;
    }
}
