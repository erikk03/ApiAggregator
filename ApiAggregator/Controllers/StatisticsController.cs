using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ApiAggregator.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public sealed class StatisticsController(IStatisticsService statisticsService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<StatisticsResponse>(StatusCodes.Status200OK)]
    public ActionResult<StatisticsResponse> Get()
    {
        return Ok(statisticsService.GetStatistics());
    }
}
