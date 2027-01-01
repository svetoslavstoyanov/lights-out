using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Common.Security;

/// <summary>Endpoints of a test, and callers from other addresses. The test server itself has none.</summary>
internal static class TestConnections
{
    private const string RemoteAddressHeader = "Test-Remote-Address";

    public static WebApplicationFactory<Program> WithEndpoints(
        this WebApplicationFactory<Program> api,
        Action<IEndpointRouteBuilder> endpoints,
        TimeProvider? clock = null,
        params (string Name, string Value)[] settings) =>
        api.WithWebHostBuilder(builder =>
        {
            foreach (var (name, value) in settings)
            {
                builder.UseSetting(name, value);
            }

            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter>(new Startup(endpoints));
                services.AddSingleton(clock ?? TimeProvider.System);
            });
        });

    /// <summary>A caller at this address, such as the web server on this computer.</summary>
    public static HttpClient ConnectFrom(
        this WebApplicationFactory<Program> api, string remoteAddress, string? forwardedFor = null)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(RemoteAddressHeader, remoteAddress);
        if (forwardedFor is not null)
        {
            client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
        }

        return client;
    }

    private sealed class Startup(Action<IEndpointRouteBuilder> endpoints) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use((context, rest) =>
                {
                    context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[RemoteAddressHeader]!);
                    return rest(context);
                });
                next(app);
                app.UseEndpoints(endpoints);
            };
    }
}
