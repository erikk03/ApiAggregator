using System.Net.Http.Json;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;

namespace ApiAggregator.Infrastructure.Integrations.HackerNews;

public sealed class HackerNewsApiProvider(HttpClient httpClient) : IExternalApiProvider
{
    public string Name => "HackerNews";
    public string Category => "news";

    public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default)
    {
        var encodedQuery = Uri.EscapeDataString(query);
        var url = $"search?query={encodedQuery}&tags=story&hitsPerPage={maxResults}";

        var response = await httpClient.GetFromJsonAsync<HackerNewsSearchResponse>(url, cancellationToken);
        if (response?.Hits is null || response.Hits.Count == 0)
        {
            return [];
        }

        return response.Hits
            .Where(hit => !string.IsNullOrWhiteSpace(hit.Title))
            .Select(MapToAggregatedItem)
            .ToList();
    }

    private AggregatedItem MapToAggregatedItem(HackerNewsHit hit)
    {
        var points = hit.Points ?? 0;
        var comments = hit.NumComments ?? 0;
        var author = hit.Author ?? "unknown";

        var metadata = new Dictionary<string, string>
        {
            ["author"] = author,
            ["points"] = points.ToString(),
            ["comments"] = comments.ToString()
        };

        return new AggregatedItem
        {
            Id = $"hn:{hit.ObjectId}",
            Source = Name,
            Category = Category,
            Title = hit.Title!,
            Summary = $"Posted by {author} ({points} points, {comments} comments)",
            Url = string.IsNullOrWhiteSpace(hit.Url)
                ? $"https://news.ycombinator.com/item?id={hit.ObjectId}"
                : hit.Url,
            PublishedAt = hit.CreatedAt,
            RelevanceScore = NormalizeScore(points),
            Metadata = metadata
        };
    }

    private static double NormalizeScore(int points) =>
        Math.Min(100.0, Math.Round(Math.Log10(Math.Max(0, points) + 1) * 25.0, 2));
}
