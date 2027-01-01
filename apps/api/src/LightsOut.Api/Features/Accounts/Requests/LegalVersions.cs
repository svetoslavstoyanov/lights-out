namespace LightsOut.Api.Features.Accounts.Requests;

/// <summary>
/// The current versions, which a sign-up must accept. The web app has them too, and a test of the
/// sign-up form finds a difference.
/// </summary>
public static class LegalVersions
{
    public const string Terms = "2026-12-25";
    public const string Privacy = "2026-12-28";
}
