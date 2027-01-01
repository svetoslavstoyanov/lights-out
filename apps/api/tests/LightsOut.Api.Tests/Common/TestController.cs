using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using FluentValidation;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Common.Validation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Common;

public sealed class Team
{
    public string? Name { get; init; }

    public int Size { get; init; } = 1;

    [JsonPropertyName("base")]
    public Place HomeBase { get; init; } = new();

    public List<Driver> Drivers { get; init; } = [];
}

/// <summary>Each rule but one names its code.</summary>
public sealed class TeamRules : AbstractValidator<Team>
{
    public TeamRules()
    {
        RuleFor(team => team.Name).MinimumLength(3).WithErrorCode("too_short");
        RuleFor(team => team.Size).InclusiveBetween(1, 10);
        RuleFor(team => team.HomeBase.CityName).MaximumLength(5).WithErrorCode("too_long");
        RuleForEach(team => team.Drivers).ChildRules(driver =>
            driver.RuleFor(one => one.ShortName).MinimumLength(3).WithErrorCode("too_short"));
    }
}

public sealed class Ticket : RequestWithEmail
{
    [RequiredField]
    public string? Code { get; init; }

    [EmailField]
    public string? CopyTo { get; init; }
}

public sealed class TicketRules : AbstractValidator<Ticket>
{
    public TicketRules()
    {
        RuleFor(ticket => ticket.Code).IsGiven().DependentRules(() =>
            RuleFor(ticket => ticket.Code)
                .MinimumLength(3).WithErrorCode("too_short")
                .Matches("^[a-z]+$").WithErrorCode("invalid_characters"));
        Include(new EmailRules());
    }
}

public sealed record Place(string CityName = "");

public sealed record Driver([property: JsonPropertyName("nick")] string ShortName);

/// <summary>For what every controller does. Only an app that <see cref="TestControllers"/> changed has it.</summary>
[ApiController]
[SuppressMessage("Performance", "CA1822", Justification = "MVC does not find a static action.")]
[Route("api/v1/test")]
public sealed class TestController : ControllerBase
{
    [HttpPost("teams")]
    [AllowAnonymous]
    public Ok<string> Add(Team team) => TypedResults.Ok(team.Name);

    [HttpPost("small")]
    [AllowAnonymous]
    [RequestSizeLimit(10)]
    public NoContent AddSmall(Team team) => TypedResults.NoContent();

    [HttpPost("tickets")]
    [LimitEachConnection(ConnectionLimit.Logins)]
    [AllowAnonymous]
    public NoContent AddTicket(Ticket ticket) => TypedResults.NoContent();

    [HttpPost("limited")]
    [LimitEachAccount(AccountLimit.NameChanges)]
    public NoContent AddLimited(Team team) => TypedResults.NoContent();

    [HttpPost("private")]
    public NoContent AddPrivate(Team team) => TypedResults.NoContent();
}

internal static class TestControllers
{
    /// <summary>The API with the controllers of this project.</summary>
    public static WebApplicationFactory<Program> WithControllers(this WebApplicationFactory<Program> api) =>
        api.WithWebHostBuilder(builder => builder
            .UseSetting(WebHostDefaults.ServerUrlsKey, "http://127.0.0.1:0")
            .ConfigureServices(services =>
            {
                services.AddValidators(typeof(TestController).Assembly);
                services.AddControllers().AddApplicationPart(typeof(TestController).Assembly);
            }));
}
