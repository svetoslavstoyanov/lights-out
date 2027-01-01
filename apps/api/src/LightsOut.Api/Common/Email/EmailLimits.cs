using LightsOut.Api.Common.Security;
using LightsOut.Api.Common.Settings;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Common.Email;

/// <summary>
/// The limits of emails to one address. The key is <c>Account.NormalizedEmail</c>. The notice of a
/// changed password and the final email after a deletion have no limit.
/// </summary>
public sealed class EmailLimits(IOptions<ApiSettings> settings, Limits limits)
{
    /// <summary>Emails after a password reset request.</summary>
    public Limit Resets { get; } = limits.Create(settings.Value.LimitResetEmailsPerAddress, TimeSpan.FromHours(1));

    /// <summary>
    /// Emails after a sign-up. Every sign-up counts here, also one for a confirmed account, so it must
    /// not share its places with <see cref="NewLinks"/>.
    /// </summary>
    public Limit SignUps { get; } = limits.Create(settings.Value.LimitOtherEmailsPerAddress, TimeSpan.FromHours(1));

    /// <summary>
    /// Emails after a request for a new confirmation link. Only unconfirmed accounts get one, so this
    /// limit differs between addresses and must not change what a sign-up does.
    /// </summary>
    public Limit NewLinks { get; } = limits.Create(settings.Value.LimitOtherEmailsPerAddress, TimeSpan.FromHours(1));
}
