using LightsOut.Api.Features.Sessions.Repositories;
using LightsOut.Api.Features.Sessions.Contracts;
using LightsOut.Api.Features.Sessions.Services;
using Microsoft.AspNetCore.Authentication;

namespace LightsOut.Api.Features.Sessions;

public static class SessionServices
{
    public static void AddSessions(this IServiceCollection services)
    {
        services.AddSingleton<SessionCookie>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<ILoginAttemptRepository, LoginAttemptRepository>();
        services.AddScoped<ISessionService, SessionService>();
        services.AddScoped<IAccountSessions, SessionService>();
        services.AddScoped<ILoginLock, LoginLock>();
        services.AddScoped<ILoginService, LoginService>();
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
