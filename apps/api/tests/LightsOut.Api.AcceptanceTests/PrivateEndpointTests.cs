using LightsOut.Api.AcceptanceTests.Support;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>002 FR-014: every endpoint needs a session, unless it is public on purpose.</summary>
[Trait("Needs", "Docker")]
public class PrivateEndpointTests(TestServices services)
{
    /// <summary>A new public endpoint is added here on purpose, after a look at what it shows.</summary>
    private static readonly string[] Public =
    [
        "GET /api/v1/sessions/current",
        "GET /api/v1/status",
        "POST /api/v1/accounts",
        "POST /api/v1/confirmation-emails",
        "POST /api/v1/email-confirmations",
        "POST /api/v1/email-link-checks",
        "POST /api/v1/password-reset-emails",
        "POST /api/v1/password-resets",
        "POST /api/v1/sessions",
    ];

    private static readonly string[] Bodies = ["{}", "{", "", """{"password":"a-password-of-enough-length"}"""];

    [Fact(DisplayName = "002 FR-014 every endpoint but the public ones answers only not_logged_in without a session, whatever the body")]
    public async Task OnlyTheKnownEndpointsArePublic()
    {
        await using var host = await services.StartHostAsync();
        using var client = host.Connect();
        var open = new List<string>();
        // No WWW-Authenticate, because a session begins at the login page of the web app.
        var refusal = RawRequests.Error(401, "not_logged_in");

        foreach (var operation in ApiDescription.Operations)
        {
            var answers = new List<string>();
            foreach (var cookie in new[] { null, $"session={new string('A', 43)}" })
            {
                foreach (var body in operation.HasBody ? Bodies : [])
                {
                    answers.Add((await client.SendRawAsync(operation.Method, operation.Path, body, cookie: cookie)).Text);
                }

                answers.Add((await client.SendRawAsync(operation.Method, operation.Path, cookie: cookie)).Text);
            }

            if (answers.Contains(refusal))
            {
                Assert.All(answers, answer => Assert.Equal($"{operation} {refusal}", $"{operation} {answer}"));
            }
            else
            {
                open.Add(operation.ToString());
            }
        }

        Assert.Equal(Public, open.Order(StringComparer.Ordinal));
    }

    // The test above sees only what is described.
    [Fact(DisplayName = "002 FR-014 no endpoint is missing in the published description")]
    public async Task EveryEndpointIsDescribed()
    {
        await using var host = await services.StartHostAsync();

        var endpoints = host.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"])
                .Select(method => $"{method} /{endpoint.RoutePattern.RawText?.Trim('/')}"));

        Assert.Equal(
            ApiDescription.Operations.Select(one => one.ToString()).Order(StringComparer.Ordinal),
            endpoints.Distinct().Order(StringComparer.Ordinal));
    }
}
