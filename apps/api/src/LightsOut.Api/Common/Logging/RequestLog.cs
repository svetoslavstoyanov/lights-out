using System.Data.Common;
using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;

namespace LightsOut.Api.Common.Logging;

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
        // Its lines about a failure contain the message. UseRequestLog writes one without it.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", LogLevel.None);
        // Its line about a failed connection contains the server. The code that needs the database writes one.
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Connection", LogLevel.None);
        // So do its lines about changes that could not be saved and queries that failed.
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Update", LogLevel.None);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Query", LogLevel.None);
        // In development, a value that cannot be read would become an exception that is logged.
        builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
    }

    /// <summary>
    /// Writes the line of each request, and one more about an unexpected failure. It must come before
    /// everything that answers.
    /// </summary>
    public static void UseRequestLog(this WebApplication app) =>
        app.Use(async (context, next) =>
        {
            var start = Stopwatch.GetTimestamp();
            // Stays when an exception passes, because the server then answers 500 later.
            var status = StatusCodes.Status500InternalServerError;
            // ASP.NET Core takes it from `traceparent`, or makes a new one.
            var traceId = Activity.Current?.TraceId.ToString();
            try
            {
                await next(context);
                status = context.Response.StatusCode;
                if (context.Features.Get<IExceptionHandlerFeature>() is { } failure)
                {
                    LogFailure(app.Logger, Describe(failure.Error), traceId);
                }
            }
            catch (Exception exception) when (context.Response.HasStarted)
            {
                // Too late for an error answer, so the caller sees a broken connection. The web
                // server would do the same, but log the message.
                status = context.Response.StatusCode;
                LogFailure(app.Logger, Describe(exception), traceId);
                context.Abort();
            }
            finally
            {
                // The answer to an exception has no endpoint any more, so it is kept separately.
                var endpoint = context.GetEndpoint() ?? context.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
                LogRequest(
                    app.Logger,
                    context.Request.Method,
                    // The pattern, without its values. An unknown address has none.
                    PatternOf(endpoint),
                    status,
                    Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                    traceId);
            }
        });

    /// <summary>MVC removes the first slash.</summary>
    private static string? PatternOf(Endpoint? endpoint) =>
        endpoint is RouteEndpoint { RoutePattern.RawText: { } pattern } ? $"/{pattern.TrimStart('/')}" : null;

    /// <summary>
    /// The name and places in the code of an exception and its causes. Their messages stay out,
    /// because they may repeat an address, a password or a token. An error that PostgreSQL sent also
    /// has its code, such as 28P01 for a wrong password.
    /// </summary>
    internal static string Describe(Exception exception)
    {
        var errors = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            var code = current is DbException { SqlState: { } state } ? $" {state}" : "";
            errors.Add($"{current.GetType().FullName}{code}\n{current.StackTrace}");
        }

        return string.Join('\n', errors);
    }

    // The names are agreed in specs/001-project-setup/plan.md. The web server uses the same.
    [LoggerMessage(LogLevel.Information, "{method} {route} {status} {durationMs} ms, trace ID {traceId}")]
    private static partial void LogRequest(
        ILogger logger, string method, string? route, int status, double durationMs, string? traceId);

    [LoggerMessage(LogLevel.Error, "Unexpected failure, trace ID {traceId}: {errors}")]
    private static partial void LogFailure(ILogger logger, string errors, string? traceId);
}
