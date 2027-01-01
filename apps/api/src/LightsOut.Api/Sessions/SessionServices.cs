using Microsoft.AspNetCore.Authentication;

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
}
