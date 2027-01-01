using LightsOut.Api.Common.Settings;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace LightsOut.Api.Features.Sessions.Contracts;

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

    /// <summary>Gives the browser a key.</summary>
    public void Write(HttpResponse response, string key, bool stayLoggedIn)
    {
        var parts = Parts();
        // The most that browsers allow. The server ends the session long before.
        parts.MaxAge = stayLoggedIn ? TimeSpan.FromDays(400) : null;
        response.Cookies.Append(Name, key, parts);
    }

    public void Remove(HttpResponse response) => response.Cookies.Delete(Name, Parts());

    private CookieOptions Parts() => new()
    {
        Path = "/",
        HttpOnly = true,
        Secure = _isHttps,
        SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax,
    };
}
