using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Settings;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Common.Security;

public enum AccountLimit
{
    NameChanges,
}

/// <summary>The limits for one account.</summary>
public sealed class AccountLimits(IOptions<ApiSettings> settings, Limits limits)
{
    /// <summary>Tries to change the display name, also those that are refused.</summary>
    public Limit NameChanges { get; } = limits.Create(settings.Value.LimitNameChanges, TimeSpan.FromHours(1));

    public Limit Of(AccountLimit limit) => limit switch
    {
        AccountLimit.NameChanges => NameChanges,
        _ => throw new ArgumentOutOfRangeException(nameof(limit)),
    };
}

/// <summary>
/// Refuses an account that is over this limit. Every request with a session counts, also one with
/// wrong fields. Only for a private action. It only names the limit and describes the refusal:
/// <see cref="AccountLimitExtensions.UseAccountLimits"/> does the work, before the request is read.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LimitEachAccountAttribute(AccountLimit limit) : Attribute, IApiResponseMetadataProvider
{
    public AccountLimit Limit => limit;

    string IApiResponseMetadataProvider.Description => "too_many_requests";

    Type IApiResponseMetadataProvider.Type => typeof(ApiError);

    int IApiResponseMetadataProvider.StatusCode => StatusCodes.Status429TooManyRequests;

    void IApiResponseMetadataProvider.SetContentTypes(MediaTypeCollection contentTypes) =>
        contentTypes.Add(MediaTypeNames.Application.ProblemJson);
}

public static class AccountLimitExtensions
{
    /// <summary>
    /// It must come after the sessions. It is no filter, because MVC reads the request and checks its
    /// fields before the filters of an action.
    /// </summary>
    public static void UseAccountLimits(this WebApplication app) =>
        app.Use(async (context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<LimitEachAccountAttribute>() is not { } metadata)
            {
                await next(context);
                return;
            }

            var limit = context.RequestServices.GetRequiredService<AccountLimits>().Of(metadata.Limit);
            var account = SignedInPlayer.AccountOf(context.User);
            var key = account.ToString();
            if (limit.TryEnter(key, out var wait))
            {
                await next(context);
                return;
            }

            await limit.RecordRefusalAsync(key, context.Connection.RemoteIpAddress!, account);
            await ApiErrors.TooManyRequests("too_many_requests", wait).ExecuteAsync(context);
        });
}
