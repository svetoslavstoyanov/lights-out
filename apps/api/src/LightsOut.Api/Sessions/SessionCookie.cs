using LightsOut.Api.Settings;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace LightsOut.Api.Sessions;

/// <summary>The cookie with the key of a session, as agreed in contracts/web.md of 002-accounts.</summary>
public sealed class SessionCookie(IOptions<ApiSettings> settings)
{
    private readonly bool _isHttps = settings.Value.WebUrl.StartsWith("https:", StringComparison.Ordinal);

    // Browsers accept the prefix only from this website itself and only over HTTPS.
    private string Name => _isHttps ? "__Host-session" : "session";

    /// <summary>
    /// The key as the browser sent it, or null. <c>Request.Cookies</c> would also accept the name in
    /// another case, for which not every browser checks the prefix, and an encoded key.
    /// </summary>
    public string? Read(HttpRequest request) =>
        CookieHeaderValue.TryParseList(request.Headers.Cookie, out var cookies)
            ? cookies.FirstOrDefault(one => one.Name.Equals(Name, StringComparison.Ordinal))?.Value.Value
            : null;
}
