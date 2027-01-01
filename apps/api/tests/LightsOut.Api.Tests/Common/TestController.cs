using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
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

    [HttpPost("private")]
    public NoContent AddPrivate(Team team) => TypedResults.NoContent();
}

internal static class TestControllers
{
    /// <summary>The API with the controllers of this project.</summary>
    public static WebApplicationFactory<Program> WithControllers(this WebApplicationFactory<Program> api) =>
        api.WithWebHostBuilder(builder => builder
            .UseSetting(WebHostDefaults.ServerUrlsKey, "http://127.0.0.1:0")
            .ConfigureServices(services => services.AddControllers().AddApplicationPart(typeof(TestController).Assembly)));
}
