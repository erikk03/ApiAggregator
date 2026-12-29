using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;

namespace ApiAggregator.Infrastructure.Integrations.Wikipedia;

public sealed partial class WikipediaApiProvider(HttpClient httpClient) : IExternalApiProvider
{
    public string Name => "Wikipedia";
    public string Category => "knowledge";

    public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default)
    {
        var encodedQuery = Uri.EscapeDataString(query);
        var url = $"w/api.php?action=query&list=search&srsearch={encodedQuery}&srlimit={maxResults}&format=json&utf8=1";

        var response = await httpClient.GetFromJsonAsync<WikipediaSearchResponse>(url, cancellationToken);
        var items = response?.Query?.Search;
        if (items is null || items.Count == 0)
        {
            return [];
        }

        return items
            .Select((item, index) => MapToAggregatedItem(item, index, items.Count))
            .ToList();
    }

    private AggregatedItem MapToAggregatedItem(WikipediaSearchItem item, int rankIndex, int totalCount)
    {
        var cleanSnippet = string.IsNullOrWhiteSpace(item.Snippet)
            ? string.Empty
            : WebUtility.HtmlDecode(HtmlTagRegex().Replace(item.Snippet, string.Empty));

        var encodedTitle = Uri.EscapeDataString(item.Title.Replace(' ', '_'));

        return new AggregatedItem
        {
            Id = $"wiki:{item.PageId}",
            Source = Name,
            Category = Category,
            Title = item.Title,
            Summary = cleanSnippet,
            Url = $"https://en.wikipedia.org/wiki/{encodedTitle}",
            PublishedAt = item.Timestamp,
            RelevanceScore = NormalizeRankScore(rankIndex, totalCount),
            Metadata = new Dictionary<string, string>
            {
                ["wordCount"] = item.WordCount.ToString()
            }
        };
    }

    private static double NormalizeRankScore(int rankIndex, int totalCount) =>
        Math.Max(10.0, Math.Round(100.0 - rankIndex * (80.0 / Math.Max(1, totalCount)), 2));

    [GeneratedRegex("<.*?>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();
}
