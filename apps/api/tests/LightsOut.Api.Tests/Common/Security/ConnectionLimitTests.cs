using System.Text;

namespace LightsOut.Api.Tests.Common.Security;

public class ConnectionLimitTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path = "sign-ups")
    {
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");
        return await client.PostAsync(new Uri($"/api/v1/test/{path}", UriKind.Relative), content, Cancel);
    }

    [Fact]
    public async Task TheThreeLimitsCountSeparately()
    {
        await using var api = new TestApi();
        await using var app = api.WithControllers().WithEndpoints(
            _ => { }, settings: [("LIMIT_LOGINS", "1"), ("LIMIT_SIGN_UPS", "1"), ("LIMIT_EMAIL_REQUESTS", "1")]);
        using var client = app.ConnectFrom("127.0.0.1", "192.0.2.2");

        foreach (var path in new[] { "logins", "sign-ups", "email-requests" })
        {
            using var first = await SendAsync(client, path);
            using var second = await SendAsync(client, path);
            Assert.Equal((204, 429), ((int)first.StatusCode, (int)second.StatusCode));
        }
    }

    [Fact]
    public async Task ARecordThatCannotBeSavedChangesOnlyTheLog()
    {
        const string Address = "192.0.2.6";
        // No database answers there.
        await using var api = new TestApi();
        await using var app = api.WithControllers().WithEndpoints(_ => { }, settings: ("LIMIT_SIGN_UPS", "1"));
        using var client = app.ConnectFrom("127.0.0.1", Address);
        using var first = await SendAsync(client);
        Assert.Equal(204, (int)first.StatusCode);

        using var refused = await SendAsync(client);

        Assert.Equal(429, (int)refused.StatusCode);
        Assert.Contains("too_many_requests", await refused.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
        var failure = Assert.Single(api.Logs.Lines, line => !line.StartsWith("Information", StringComparison.Ordinal));
        Assert.Contains("A reached limit could not be recorded", failure, StringComparison.Ordinal);
        Assert.Matches(@"\[traceId, [0-9a-f]{32}\]", failure);
        Assert.All(
            api.Logs.Lines.Where(line => !line.Contains("Microsoft.Hosting.Lifetime", StringComparison.Ordinal)),
            line =>
            {
                Assert.DoesNotContain(Address, line, StringComparison.Ordinal);
                Assert.DoesNotContain("127.0.0.1", line, StringComparison.Ordinal);
            });
    }
}
