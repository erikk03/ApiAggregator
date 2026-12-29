using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Interfaces;

public interface IExternalApiProvider
{
    string Name { get; }
    string Category { get; }

    Task<IReadOnlyList<AggregatedItem>> FetchAsync(
        string query,
        int maxResults,
        CancellationToken cancellationToken = default);
}
