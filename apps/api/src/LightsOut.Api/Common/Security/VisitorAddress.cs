using System.Net;
using LightsOut.Api.Common.Settings;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Common.Security;

/// <summary>
/// Finds the visitor's address, which the web server passes on in <c>X-Forwarded-For</c>. Everyone
/// could send that header, so it counts only from this computer and from TRUSTED_NETWORK.
/// </summary>
public static class VisitorAddress
{
    public static void AddVisitorAddress(this IServiceCollection services) =>
        services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<ApiSettings>>((options, settings) =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
            // The last address, which the trusted server added. The visitor may have sent the others.
            options.ForwardLimit = 1;
            // By default, the whole network 127.0.0.0/8 is trusted.
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            options.KnownProxies.Add(IPAddress.Loopback);
            options.KnownProxies.Add(IPAddress.IPv6Loopback);
            if (settings.Value.TrustedNetwork is { } network)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });

    /// <summary>
    /// Everything after this finds the visitor in <c>HttpContext.Connection.RemoteIpAddress</c>, and
    /// an IPv4 address always as IPv4.
    /// </summary>
    public static void UseVisitorAddress(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.Use((context, next) =>
        {
            if (context.Connection.RemoteIpAddress is { IsIPv4MappedToIPv6: true } address)
            {
                context.Connection.RemoteIpAddress = address.MapToIPv4();
            }

            return next(context);
        });
    }
}
