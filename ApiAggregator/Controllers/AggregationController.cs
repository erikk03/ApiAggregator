using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ApiAggregator.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public sealed class AggregationController(IAggregationService aggregationService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<AggregationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AggregationResponse>> Get(
        [FromQuery] AggregationQuery request,
        CancellationToken cancellationToken)
    {
        var result = await aggregationService.AggregateAsync(request, cancellationToken);
        return Ok(result);
    }
}
