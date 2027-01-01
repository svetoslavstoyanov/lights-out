using System.Net;
using System.Net.Mime;
using System.Net.Sockets;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Settings;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace LightsOut.Api.Common.Security;

public enum ConnectionLimit
{
    Logins,
    SignUps,
    EmailRequests,
}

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

    public Limit Of(ConnectionLimit limit) => limit switch
    {
        ConnectionLimit.Logins => Logins,
        ConnectionLimit.SignUps => SignUps,
        ConnectionLimit.EmailRequests => EmailRequests,
        _ => throw new ArgumentOutOfRangeException(nameof(limit)),
    };
}

/// <summary>
/// Refuses a connection that is over this limit. It runs after the <c>ValidationFilter</c>, which is global,
/// so a request that cannot be read or breaks a rule of its fields does not count.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LimitEachConnectionAttribute(ConnectionLimit limit)
    : Attribute, IAsyncActionFilter, IApiResponseMetadataProvider
{
    public string? Description { get; init; } = "too_many_requests";

    Type IApiResponseMetadataProvider.Type => typeof(ApiError);

    int IApiResponseMetadataProvider.StatusCode => StatusCodes.Status429TooManyRequests;

    void IApiResponseMetadataProvider.SetContentTypes(MediaTypeCollection contentTypes) =>
        contentTypes.Add(MediaTypeNames.Application.ProblemJson);

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (await ConnectionLimitExtensions.RefuseAsync(context.HttpContext, limits => limits.Of(limit)) is { } refusal)
        {
            context.Result = new RefusalResult(refusal);
            return;
        }

        await next();
    }
}

public static class ConnectionLimitExtensions
{
    public static void AddConnectionLimits(this IServiceCollection services)
    {
        services.AddScoped<ISecurityRecorder, SecurityRecorder>();
        services.AddSingleton<LimitRecorder>();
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

                return await RefuseAsync(http, choose) ?? await next(context);
            });

    /// <summary>Takes a place in the limit and returns null, or returns the refusal if there is none.</summary>
    internal static async Task<ProblemHttpResult?> RefuseAsync(HttpContext http, Func<ConnectionLimits, Limit> choose)
    {
        var limit = choose(http.RequestServices.GetRequiredService<ConnectionLimits>());
        var address = http.Connection.RemoteIpAddress!;
        var key = KeyOf(address);
        if (limit.TryEnter(key, out var wait))
        {
            return null;
        }

        await limit.RecordRefusalAsync(key, address);
        return ApiErrors.TooManyRequests("too_many_requests", wait);
    }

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
