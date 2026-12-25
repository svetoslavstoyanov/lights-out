using LightsOut.Api.Security;
using LightsOut.Api.Settings;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Email;

/// <summary>
/// The limits of emails to one address. The key is <c>Account.NormalizedEmail</c>. The notice of a
/// changed password has no limit.
/// </summary>
public sealed class EmailLimits(IOptions<ApiSettings> settings, TimeProvider time, SecurityRecorder recorder)
{
    /// <summary>Emails after a password reset request.</summary>
    public Limit Resets { get; } =
        new(settings.Value.LimitResetEmailsPerAddress, TimeSpan.FromHours(1), time, recorder);

    /// <summary>All others.</summary>
    public Limit Others { get; } =
        new(settings.Value.LimitOtherEmailsPerAddress, TimeSpan.FromHours(1), time, recorder);
}
