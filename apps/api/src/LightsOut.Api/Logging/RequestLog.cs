using System.Diagnostics;

namespace LightsOut.Api.Logging;

/// <summary>
/// The logs: JSON lines on standard output, one for each request. Headers, bodies, query strings
/// and addresses are never logged, because they may hold passwords, tokens and personal data.
/// </summary>
public static partial class RequestLog
{
    public static void AddLogs(this WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();
        // Scopes stay off, which is the default: ASP.NET Core puts the address into one.
        builder.Logging.AddJsonConsole(options =>
        {
            options.UseUtcTimestamp = true;
            options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        });
        // Its own lines about each request contain the query string.
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        // In development, a value that cannot be read would become an exception that is logged.
        builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
    }

    /// <summary>Writes the line of each request. It must come before everything that answers.</summary>
    public static void UseRequestLog(this WebApplication app) =>
        app.Use(async (context, next) =>
        {
            var start = Stopwatch.GetTimestamp();
            // Stays when an exception passes, because the server then answers 500 later.
            var status = StatusCodes.Status500InternalServerError;
            try
            {
                await next(context);
                status = context.Response.StatusCode;
            }
            finally
            {
                LogRequest(
                    app.Logger,
                    context.Request.Method,
                    // The pattern, without its values. An unknown address has none.
                    (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText,
                    status,
                    Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                    // ASP.NET Core takes it from `traceparent`, or makes a new one.
                    Activity.Current?.TraceId.ToString());
            }
        });

    // The names are agreed in specs/001-project-setup/plan.md. The web server uses the same.
    [LoggerMessage(LogLevel.Information, "{method} {route} {status} {durationMs} ms, trace ID {traceId}")]
    private static partial void LogRequest(
        ILogger logger, string method, string? route, int status, double durationMs, string? traceId);
}
