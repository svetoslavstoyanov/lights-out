using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace LightsOut.Api.Tests.Common.Security;

public class VisitorAddressTests
{
    private const string Network = "10.20.0.0/16";

    [Theory]
    // This computer may tell the address of the visitor.
    [InlineData(null, "127.0.0.1", "192.0.2.1", "192.0.2.1")]
    [InlineData(null, "::1", "192.0.2.1", "192.0.2.1")]
    [InlineData(null, "::ffff:127.0.0.1", "192.0.2.1", "192.0.2.1")]
    [InlineData(Network, "127.0.0.1", "192.0.2.1", "192.0.2.1")]
    // So may the trusted network, but no one else.
    [InlineData(Network, "10.20.3.4", "192.0.2.1", "192.0.2.1")]
    [InlineData(Network, "::ffff:10.20.3.4", "192.0.2.1", "192.0.2.1")]
    [InlineData(Network, "10.21.3.4", "192.0.2.1", "10.21.3.4")]
    [InlineData(null, "10.20.3.4", "192.0.2.1", "10.20.3.4")]
    [InlineData(null, "127.0.0.2", "192.0.2.1", "127.0.0.2")]
    // Only the last address was added by the trusted server, even if that one looks trusted too.
    [InlineData(null, "127.0.0.1", "203.0.113.9, 192.0.2.1", "192.0.2.1")]
    [InlineData(null, "127.0.0.1", "203.0.113.9, 127.0.0.1", "127.0.0.1")]
    // IPv4 written as IPv6 is IPv4, and IPv6 stays whole.
    [InlineData(null, "127.0.0.1", "::ffff:198.51.100.1", "198.51.100.1")]
    [InlineData(null, "::ffff:198.51.100.1", null, "198.51.100.1")]
    [InlineData(null, "127.0.0.1", "2001:db8:1:2:3:4:5:6", "2001:db8:1:2:3:4:5:6")]
    // Nothing that could be used.
    [InlineData(null, "127.0.0.1", null, "127.0.0.1")]
    [InlineData(null, "127.0.0.1", "unknown", "127.0.0.1")]
    public async Task TheAddressOfTheVisitor(string? trustedNetwork, string caller, string? forwardedFor, string expected)
    {
        await using var api = new TestApi();
        await using var app = api.WithEndpoints(
            endpoints => endpoints.MapGet("/address", (HttpContext context) => $"{context.Connection.RemoteIpAddress}"),
            settings: trustedNetwork is null ? [] : [("TRUSTED_NETWORK", trustedNetwork)]);
        using var client = app.ConnectFrom(caller, forwardedFor);

        var address = await client.GetStringAsync(
            new Uri("/address", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(expected, address);
        Assert.All(api.Logs.Lines, line => Assert.DoesNotContain(forwardedFor ?? caller, line, StringComparison.Ordinal));
    }
}
