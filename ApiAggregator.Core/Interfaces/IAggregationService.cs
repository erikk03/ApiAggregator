using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Interfaces;

public interface IAggregationService
{
    Task<AggregationResponse> AggregateAsync(
        AggregationQuery query,
        CancellationToken cancellationToken = default);
}
