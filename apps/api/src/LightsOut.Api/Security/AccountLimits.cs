using LightsOut.Api.Errors;
using LightsOut.Api.Sessions;
using LightsOut.Api.Settings;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Security;

/// <summary>The limits for one account.</summary>
public sealed class AccountLimits(IOptions<ApiSettings> settings, TimeProvider time, SecurityRecorder recorder)
{
    /// <summary>Tries to change the display name, also those that are refused.</summary>
    public Limit NameChanges { get; } =
        new(settings.Value.LimitNameChanges, TimeSpan.FromHours(1), time, recorder);
}

public static class AccountLimitExtensions
{
    /// <summary>
    /// Refuses an account that is over this limit. Every request with a session counts, also one with
    /// wrong fields. Only for a private endpoint.
    /// </summary>
    public static RouteHandlerBuilder LimitEachAccount(
        this RouteHandlerBuilder endpoint, Func<AccountLimits, Limit> choose) =>
        endpoint
            .DescribeTooManyRequests()
            .WithMetadata(new AccountLimit(choose));

    /// <summary>
    /// It must come after the sessions. It is no endpoint filter, because .NET reads the request and
    /// checks its model before every filter.
    /// </summary>
    public static void UseAccountLimits(this WebApplication app) =>
        app.Use(async (context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<AccountLimit>() is not { } metadata)
            {
                await next(context);
                return;
            }

            var limit = metadata.Choose(context.RequestServices.GetRequiredService<AccountLimits>());
            var account = SessionHandler.AccountOf(context.User);
            var key = account.ToString();
            if (limit.TryEnter(key, out var wait))
            {
                await next(context);
                return;
            }

            await limit.RecordRefusalAsync(key, context.Connection.RemoteIpAddress!, account);
            await ApiErrors.TooManyRequests("too_many_requests", wait).ExecuteAsync(context);
        });

    private sealed record AccountLimit(Func<AccountLimits, Limit> Choose);
}
