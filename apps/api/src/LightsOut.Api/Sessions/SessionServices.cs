using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace LightsOut.Api.Sessions;

public static class SessionServices
{
    public static void AddSessions(this IServiceCollection services)
    {
        services.AddSingleton<SessionStore>();
        services.AddSingleton<SessionCookie>();
        services.AddScoped<LogIns>();
        services.AddAuthentication(SessionHandler.Name)
            .AddScheme<AuthenticationSchemeOptions, SessionHandler>(SessionHandler.Name, configureOptions: null);
        services.AddAuthorization();
    }

    /// <summary>
    /// It must come after the request log and the errors. ASP.NET Core would otherwise add both parts
    /// itself, before them.
    /// </summary>
    public static void UseSessions(this WebApplication app)
    {
        app.UseAuthentication();
        app.UseAuthorization();
    }

    /// <summary>
    /// The group of all endpoints. Each one needs a session, which is checked before its request is read
    /// and before its limits. A public one says so with <c>AllowAnonymous()</c>.
    /// </summary>
    public static RouteGroupBuilder MapApiGroup(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1").RequireAuthorization();
        // After everything that the endpoint says about itself.
        ((IEndpointConventionBuilder)group).Finally(endpoint =>
        {
            if (NeedsSession(endpoint.Metadata))
            {
                endpoint.Metadata.Add(new ProducesResponseTypeMetadata(
                    StatusCodes.Status401Unauthorized, typeof(ApiError), [MediaTypeNames.Application.ProblemJson]));
            }
        });
        return group;
    }

    /// <summary>Whether an endpoint with this metadata is private.</summary>
    internal static bool NeedsSession(IEnumerable<object> metadata) =>
        metadata.Any(one => one is IAuthorizeData) && !metadata.Any(one => one is IAllowAnonymous);
}
