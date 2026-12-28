using LightsOut.Api.Security;
using LightsOut.Api.Settings;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Email;

/// <summary>
/// The limits of emails to one address. The key is <c>Account.NormalizedEmail</c>. The notice of a
/// changed password and the final email after a deletion have no limit.
/// </summary>
public sealed class EmailLimits(IOptions<ApiSettings> settings, TimeProvider time, SecurityRecorder recorder)
{
    /// <summary>Emails after a password reset request.</summary>
    public Limit Resets { get; } =
        new(settings.Value.LimitResetEmailsPerAddress, TimeSpan.FromHours(1), time, recorder);

    /// <summary>
    /// Emails after a sign-up. Every sign-up counts here, also one for a confirmed account, so it must
    /// not share its places with <see cref="NewLinks"/>.
    /// </summary>
    public Limit SignUps { get; } =
        new(settings.Value.LimitOtherEmailsPerAddress, TimeSpan.FromHours(1), time, recorder);

    /// <summary>
    /// Emails after a request for a new confirmation link. Only unconfirmed accounts get one, so this
    /// limit differs between addresses and must not change what a sign-up does.
    /// </summary>
    public Limit NewLinks { get; } =
        new(settings.Value.LimitOtherEmailsPerAddress, TimeSpan.FromHours(1), time, recorder);
}
