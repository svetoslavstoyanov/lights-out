using LightsOut.Api.Common.Settings;
using LightsOut.Api.Features.Sessions.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Tests.Features.Sessions.Contracts;

/// <summary>The parts of the cookie in contracts/web.md of 002-accounts.</summary>
public class SessionCookieTests
{
    private const string Http = "http://localhost";
    private const string Https = "https://web.test";

    private static string WrittenBy(string webUrl, Action<SessionCookie, HttpResponse> write)
    {
        var response = new DefaultHttpContext().Response;
        write(new SessionCookie(Options.Create(new ApiSettings { WebUrl = webUrl })), response);
        return Assert.Single(response.Headers.SetCookie)!;
    }

    [Theory]
    [InlineData(Http, false, "session=the-key; path=/; samesite=lax; httponly")]
    [InlineData(Http, true, "session=the-key; max-age=34560000; path=/; samesite=lax; httponly")]
    [InlineData(Https, false, "__Host-session=the-key; path=/; secure; samesite=lax; httponly")]
    [InlineData(Https, true, "__Host-session=the-key; max-age=34560000; path=/; secure; samesite=lax; httponly")]
    public void ItLastsUntilTheBrowserClosesOr400Days(string webUrl, bool stayLoggedIn, string expected) =>
        Assert.Equal(expected, WrittenBy(webUrl, (cookie, response) => cookie.Write(response, "the-key", stayLoggedIn)));

    // A browser ignores the removal of a cookie with the prefix without the same parts.
    [Theory]
    [InlineData(Http, "session=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/; samesite=lax; httponly")]
    [InlineData(Https, "__Host-session=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/; secure; samesite=lax; httponly")]
    public void RemovingItKeepsItsParts(string webUrl, string expected) =>
        Assert.Equal(expected, WrittenBy(webUrl, (cookie, response) => cookie.Remove(response)));
}
