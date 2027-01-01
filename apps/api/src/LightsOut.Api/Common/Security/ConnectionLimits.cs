using System.Net;
using System.Net.Mime;
using System.Net.Sockets;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Settings;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace LightsOut.Api.Common.Security;

/// <summary>The limits for one connection.</summary>
public sealed class ConnectionLimits(IOptions<ApiSettings> settings, Limits limits)
{
    /// <summary>
    /// Login attempts, and passwords that confirm an email address, a change of the password or a deletion.
    /// </summary>
    public Limit Logins { get; } = limits.Create(settings.Value.LimitLogins, TimeSpan.FromMinutes(15));

    public Limit SignUps { get; } = limits.Create(settings.Value.LimitSignUps, TimeSpan.FromHours(1));

    /// <summary>Requests for a confirmation or reset email.</summary>
    public Limit EmailRequests { get; } = limits.Create(settings.Value.LimitEmailRequests, TimeSpan.FromHours(1));
}

public static class ConnectionLimitExtensions
{
    public static void AddConnectionLimits(this IServiceCollection services)
    {
        services.AddSingleton<SecurityRecorder>();
        services.AddSingleton<Limits>();
        services.AddSingleton<ConnectionLimits>();
    }

    /// <summary>
    /// Refuses a connection that is over this limit. .NET checks the request model before every
    /// filter, so a request that breaks a rule there does not count.
    /// </summary>
    public static RouteHandlerBuilder LimitEachConnection(
        this RouteHandlerBuilder endpoint, Func<ConnectionLimits, Limit> choose) =>
        endpoint
            .DescribeTooManyRequests()
            .AddEndpointFilter(async (context, next) =>
            {
                var http = context.HttpContext;
                // Without a body or with an unreadable value, .NET still runs the filters, but not the endpoint.
                if (http.Response.StatusCode >= StatusCodes.Status400BadRequest)
                {
                    return await next(context);
                }

                var limit = choose(http.RequestServices.GetRequiredService<ConnectionLimits>());
                var address = http.Connection.RemoteIpAddress!;
                var key = KeyOf(address);
                if (limit.TryEnter(key, out var wait))
                {
                    return await next(context);
                }

                await limit.RecordRefusalAsync(key, address);
                return ApiErrors.TooManyRequests("too_many_requests", wait);
            });

    /// <summary>Describes the refusal of a limit, for a connection or an account.</summary>
    internal static RouteHandlerBuilder DescribeTooManyRequests(this RouteHandlerBuilder endpoint) =>
        endpoint
            .Produces<ApiError>(StatusCodes.Status429TooManyRequests, MediaTypeNames.Application.ProblemJson)
            .AddOpenApiOperationTransformer((operation, _, _) =>
            {
                var refusal = (OpenApiResponse)operation.Responses!["429"];
                refusal.Description = "too_many_requests";
                refusal.Headers = new Dictionary<string, IOpenApiHeader>
                {
                    ["Retry-After"] = new OpenApiHeader
                    {
                        Description = "Seconds until the next try",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                    },
                };
                return Task.CompletedTask;
            });

    /// <summary>One home usually has all IPv6 addresses with the same first 64 bits, so they count as one.</summary>
    private static string KeyOf(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            bytes.AsSpan(8).Clear();
        }

        return new IPAddress(bytes).ToString();
    }
}
