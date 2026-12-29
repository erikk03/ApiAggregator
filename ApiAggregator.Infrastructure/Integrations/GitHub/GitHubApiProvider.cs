using System.Net.Http.Json;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;

namespace ApiAggregator.Infrastructure.Integrations.GitHub;

public sealed class GitHubApiProvider(HttpClient httpClient) : IExternalApiProvider
{
    public string Name => "GitHub";
    public string Category => "repositories";

    public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default)
    {
        var encodedQuery = Uri.EscapeDataString(query);
        var url = $"search/repositories?q={encodedQuery}&sort=stars&order=desc&per_page={maxResults}";

        var response = await httpClient.GetFromJsonAsync<GitHubSearchResponse>(url, cancellationToken);
        if (response?.Items is null || response.Items.Count == 0)
        {
            return [];
        }

        return response.Items
            .Select(MapToAggregatedItem)
            .ToList();
    }

    private AggregatedItem MapToAggregatedItem(GitHubRepositoryItem repo)
    {
        var metadata = new Dictionary<string, string>
        {
            ["stars"] = repo.StargazersCount.ToString()
        };

        if (!string.IsNullOrWhiteSpace(repo.Language))
        {
            metadata["language"] = repo.Language;
        }

        return new AggregatedItem
        {
            Id = $"github:{repo.Id}",
            Source = Name,
            Category = Category,
            Title = repo.FullName,
            Summary = repo.Description ?? string.Empty,
            Url = repo.HtmlUrl,
            PublishedAt = repo.PushedAt ?? repo.CreatedAt,
            RelevanceScore = NormalizeScore(repo.StargazersCount),
            Metadata = metadata
        };
    }

    private static double NormalizeScore(int stars) =>
        Math.Min(100.0, Math.Round(Math.Log10(Math.Max(0, stars) + 1) * 20.0, 2));
}
