using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LightsOut.Api.Tests;

public class StartupTests
{
    [Fact]
    public async Task UnknownPathAnswersNotFound()
    {
        await using var api = new WebApplicationFactory<Program>();
        using var client = api.CreateClient();

        using var response = await client.GetAsync(
            new Uri("/unknown", UriKind.Relative),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
