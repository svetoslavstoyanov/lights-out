using System.Net.Mime;
using LightsOut.Api.Common.OpenApi;
using LightsOut.Api.Features.Status.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace LightsOut.Api.Features.Status;

[ApiController]
[Route("api/v1/status")]
[Tags("Status")]
public sealed class StatusController(IStatusService status) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    [EndpointName("getStatus")]
    [EndpointSummary("Report whether the API and database work")]
    [ProducesResponseType<StatusReport>(
        StatusCodes.Status200OK,
        MediaTypeNames.Application.Json,
        Description = "The API works. The database may still be unavailable.")]
    [ResponseHeader(StatusCodes.Status200OK, "Cache-Control", "Always no-store")]
    public async Task<Ok<StatusReport>> GetAsync()
    {
        var report = await status.GetReportAsync();
        Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(report);
    }
}
