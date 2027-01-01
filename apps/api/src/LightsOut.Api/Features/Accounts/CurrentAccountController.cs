using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace LightsOut.Api.Features.Accounts;

/// <summary>What logged-in players do with their own account.</summary>
[ApiController]
[Route("api/v1")]
[Tags("Accounts")]
public sealed class CurrentAccountController(IAccountService accounts) : ControllerBase
{
    [HttpGet("account")]
    [EndpointName("getAccount")]
    [EndpointSummary("The account of the logged-in player")]
    [ProducesResponseType<AccountDetails>(
        StatusCodes.Status200OK, MediaTypeNames.Application.Json, Description = "The account")]
    public async Task<Results<Ok<AccountDetails>, ProblemHttpResult>> GetAsync() =>
        await accounts.FindAsync(SignedInPlayer.AccountOf(User)) is { } account
            ? TypedResults.Ok(account)
            // It can be deleted after its session was found.
            : ApiErrors.Problem(StatusCodes.Status401Unauthorized, "not_logged_in");
}
