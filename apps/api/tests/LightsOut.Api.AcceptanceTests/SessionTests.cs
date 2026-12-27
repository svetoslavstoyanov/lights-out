using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// US2-AS1 to AS5 and AS8 and the end of US1-AS2: <c>logIn</c>, <c>logOut</c> and
/// <c>getAccount</c>. The login lock, the limit of a connection and the comparison of answers for
/// all addresses are in LoginLockTests.
///
/// What no endpoint shows is read from the table "Sessions" of data-model.md.
/// </summary>
[Trait("Needs", "Docker")]
public class SessionTests(TestServices services)
{
    private const string HttpsWebUrl = "https://web.test";
    private const string WrongPassword = "not-the-password-of-sign-up";

    private static readonly string[] InvalidCodes = ["validation_failed", "bad_request"];

    private static readonly TimeSpan ShortIdle = TimeSpan.FromHours(24);
    private static readonly TimeSpan LongIdle = TimeSpan.FromDays(14);
    private static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(400);
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(2);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Logging in

    [Fact(DisplayName = "US1AS2 after confirming through the link the player can log in, and not before")]
    public async Task US1AS2AfterConfirmingThePlayerCanLogIn()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        var token = (await host.SignUpAndWaitForEmailAsync(details)).TokenFor(AccountRequests.ConfirmEmailPage);
        using var client = host.Connect();
        using var before = await LogInAsync(client, details.Email, details.Password);
        await AssertErrorAsync(before, 401, "invalid_credentials");
        using var confirmed = await client.ConfirmEmailAsync(token, details.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        using var response = await LogInAsync(client, details.Email, details.Password);

        await AssertNoContentAsync(response);
        await AssertOwnAccountAsync(client, details);
    }

    [Fact(DisplayName = "US2-AS1 FR-007 the right details log the player in, and the login is recorded")]
    public async Task US2AS1TheRightDetailsLogIn()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        using var client = host.Connect("192.0.2.140");

        using var response = await LogInAsync(client, player.Email, player.Password);

        await AssertNoContentAsync(response);
        Assert.NotEmpty(SessionCookie(response).Value.ToString());
        await AssertOwnAccountAsync(client, player);
        var record = Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "loggedIn");
        Assert.Equal("192.0.2.140", record.IpAddress);
        Assert.Equal(await AccountIdAsync(host, player), record.AccountId);
        Assert.InRange(record.At, before, host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1));
    }

    [Theory(DisplayName = "US2-AS1 the email address counts without regard to case and to spaces around it")]
    [InlineData("upper")]
    [InlineData("spaces")]
    public async Task US2AS1TheAddressCountsWithoutRegardToCase(string written)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var email = written == "upper" ? player.Email.ToUpperInvariant() : $"  {player.Email} ";
        using var client = host.Connect();

        using var response = await LogInAsync(client, email, player.Password);

        await AssertNoContentAsync(response);
        // As it was typed at sign-up, not at login.
        await AssertOwnAccountAsync(client, player);
    }

    // Wrong details

    [Theory(DisplayName = "US2-AS2 wrong details get one general answer and no session")]
    [InlineData("wrong password")]
    [InlineData("unknown address")]
    [InlineData("other case")]
    [InlineData("space added")]
    [InlineData("short")]
    [InlineData("pässwörd-with-other-letters")]
    public async Task US2AS2WrongDetailsAreRefused(string wrong)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var (email, password) = wrong switch
        {
            "wrong password" => (player.Email, WrongPassword),
            "unknown address" => (TestData.NewEmail(), player.Password),
            "other case" => (player.Email, player.Password.ToUpperInvariant()),
            "space added" => (player.Email, player.Password + " "),
            _ => (player.Email, wrong),
        };
        using var client = host.Connect("192.0.2.141");

        using var response = await LogInAsync(client, email, password);

        await AssertErrorAsync(response, 401, "invalid_credentials");
        Assert.False(response.Headers.Contains("Set-Cookie"), "a refused login sets a cookie");
        Assert.Equal(0, await SessionCountAsync(host));
        var records = await host.SecurityRecordsAsync();
        Assert.DoesNotContain(records, one => one.Type == "loggedIn");
        var record = Assert.Single(records, one => one.Type == "loginFailed");
        Assert.Equal("192.0.2.141", record.IpAddress);
        Assert.Equal(wrong == "unknown address" ? null : await AccountIdAsync(host, player), record.AccountId);
        Assert.DoesNotContain(email, record.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(password, record.Text, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "US2-AS2 a login with a missing or wrong field is refused and starts no session")]
    [InlineData("""{"password":"{p}","stayLoggedIn":false}""", "email", "required")]
    [InlineData("""{"email":"","password":"{p}","stayLoggedIn":false}""", "email", "required")]
    [InlineData("""{"email":"not-an-address","password":"{p}","stayLoggedIn":false}""", "email", "invalid_email")]
    [InlineData("""{"email":"{250}@test.example","password":"{p}","stayLoggedIn":false}""", "email", "too_long")]
    [InlineData("""{"email":"{e}","stayLoggedIn":false}""", "password", "required")]
    [InlineData("""{"email":"{e}","password":"","stayLoggedIn":false}""", "password", "required")]
    [InlineData("""{"email":"{e}","password":"{129}","stayLoggedIn":false}""", "password", "too_long")]
    [InlineData("""{"email":"{e}","password":"{p}"}""", "stayLoggedIn", null)]
    public async Task US2AS2WrongFieldsAreRefused(string body, string field, string? code)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var filled = body
            .Replace("{e}", player.Email, StringComparison.Ordinal)
            .Replace("{p}", player.Password, StringComparison.Ordinal)
            .Replace("{129}", new string('a', 129), StringComparison.Ordinal)
            .Replace("{250}", new string('a', 250), StringComparison.Ordinal);
        using var client = host.Connect();
        using var content = new StringContent(filled, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri("/api/v1/sessions", UriKind.Relative), content, Cancel);

        var error = await ReadErrorAsync(response, 400);
        if (code is null)
        {
            // The contract requires the field but names no code for a missing choice.
            Assert.Contains(error.GetProperty("code").GetString(), InvalidCodes);
        }
        else
        {
            Assert.Equal("validation_failed", error.GetProperty("code").GetString());
            Assert.Contains(
                code, error.GetProperty("errors").GetProperty(field).EnumerateArray().Select(one => one.GetString()));
        }

        Assert.False(response.Headers.Contains("Set-Cookie"), "a refused login sets a cookie");
        Assert.Equal(0, await SessionCountAsync(host));
    }

    [Fact(DisplayName = "US2-AS3 FR-004 the right password of an unconfirmed account gets the same whole answer as wrong details")]
    public async Task US2AS3AnUnconfirmedAccountCannotLogIn()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(details);
        using var client = host.Connect("192.0.2.142");
        using var wrong = await LogInAsync(client, details.Email, WrongPassword);
        await AssertErrorAsync(wrong, 401, "invalid_credentials");

        using var right = await LogInAsync(client, details.Email, details.Password, stayLoggedIn: true);

        await AssertErrorAsync(right, 401, "invalid_credentials");
        Assert.Equal(await wrong.WholeAnswerAsync(), await right.WholeAnswerAsync());
        Assert.False(right.Headers.Contains("Set-Cookie"), "an unconfirmed account gets a cookie");
        Assert.Equal(0, await SessionCountAsync(host));
        var records = await host.SecurityRecordsAsync();
        Assert.DoesNotContain(records, one => one.Type == "loggedIn");
        var failed = records.Where(one => one.Type == "loginFailed").ToArray();
        Assert.Equal(2, failed.Length);
        var account = await AccountIdAsync(host, details);
        Assert.All(failed, one => Assert.Equal((account, "192.0.2.142"), (one.AccountId!.Value, one.IpAddress)));
    }

    // The cookie

    [Theory(DisplayName = "US2-AS4 FR-012 the session cookie has the parts of contracts/web.md, with and without HTTPS")]
    [InlineData(TestHost.WebUrl, false)]
    [InlineData(TestHost.WebUrl, true)]
    [InlineData(HttpsWebUrl, false)]
    [InlineData(HttpsWebUrl, true)]
    public async Task US2AS4TheCookieHasItsParts(string webUrl, bool stayLoggedIn)
    {
        await using var host = await StartAsync(webUrl);
        var player = await ConfirmedAsync(host);
        var https = webUrl == HttpsWebUrl;
        using var client = host.Connect();
        var before = host.Clock.GetUtcNow();

        using var response = await LogInAsync(client, player.Email, player.Password, stayLoggedIn);

        await AssertNoContentAsync(response);
        var cookie = SessionCookie(response);
        Assert.Equal(https ? "__Host-session" : "session", cookie.Name.ToString());
        Assert.Equal(https, cookie.Secure);
        Assert.True(cookie.HttpOnly, "page scripts can read the cookie");
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Lax, cookie.SameSite);
        Assert.Equal("/", cookie.Path.ToString());
        Assert.False(cookie.Domain.HasValue, "the cookie has a Domain");
        if (stayLoggedIn)
        {
            Assert.True(cookie.MaxAge is not null || cookie.Expires is not null, "the cookie ends with the browser");
            if (cookie.MaxAge is { } age)
            {
                Assert.Equal(CookieLifetime, age);
            }

            if (cookie.Expires is { } expires)
            {
                Assert.InRange(
                    expires, before + CookieLifetime - Margin, host.Clock.GetUtcNow() + CookieLifetime + Margin);
            }
        }
        else
        {
            Assert.Null(cookie.MaxAge);
            Assert.Null(cookie.Expires);
        }

        // The key works as this cookie.
        using var account = await GetAccountAsync(host, CookiePair(cookie));
        Assert.Equal(HttpStatusCode.OK, account.StatusCode);
    }

    [Fact(DisplayName = "FR-012 over HTTPS a key in a cookie without the __Host- prefix is refused")]
    public async Task FR012OverHttpsOnlyTheHostCookieCounts()
    {
        await using var host = await StartAsync(HttpsWebUrl);
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player);

        using var response = await GetAccountAsync(host, $"session={session.Value}");

        await AssertErrorAsync(response, 401, "not_logged_in");
    }

    [Fact(DisplayName = "US2-AS4 FR-008 with Stay logged in the player is still logged in after reopening the browser days later")]
    public async Task US2AS4StayLoggedInOutlivesTheBrowser()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player, stayLoggedIn: true);
        host.Clock.Advance(TimeSpan.FromDays(10));

        // A new client has nothing but the cookie that the browser kept.
        using var response = await GetAccountAsync(host, session.Pair);

        await AssertAccountAsync(response, player);
    }

    // The end of a session

    [Theory(DisplayName = "US2-AS8 FR-008 a session still works just before its time without activity has passed")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US2AS8ASessionLastsItsIdleTime(bool stayLoggedIn)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player, stayLoggedIn);

        host.Clock.Advance(IdleOf(stayLoggedIn) - Margin);

        using var response = await GetAccountAsync(host, session.Pair);
        await AssertAccountAsync(response, player);
    }

    [Theory(DisplayName = "US2-AS8 FR-008 a session ends after 24 hours without activity, with Stay logged in after 14 days, and stays ended")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US2AS8ASessionEndsWithoutActivity(bool stayLoggedIn)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player, stayLoggedIn);

        host.Clock.Advance(IdleOf(stayLoggedIn) + TimeSpan.FromSeconds(1));

        // A refused request is not activity, so the second one is refused too.
        for (var request = 0; request < 2; request++)
        {
            using var response = await GetAccountAsync(host, session.Pair);
            await AssertErrorAsync(response, 401, "not_logged_in");
        }

        using var logOut = await LogOutAsync(host, session.Pair);
        await AssertErrorAsync(logOut, 401, "not_logged_in");
    }

    [Theory(DisplayName = "US2-AS8 FR-008 activity keeps a session alive, and its time counts from the last activity")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US2AS8ActivityKeepsASessionAlive(bool stayLoggedIn)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player, stayLoggedIn);
        var idle = IdleOf(stayLoggedIn);

        // Three times almost the whole idle time, so the session is far older than it.
        for (var visit = 0; visit < 3; visit++)
        {
            host.Clock.Advance(idle - Margin);
            using var response = await GetAccountAsync(host, session.Pair);
            await AssertAccountAsync(response, player);
        }

        host.Clock.Advance(idle + TimeSpan.FromSeconds(1));
        using var late = await GetAccountAsync(host, session.Pair);
        await AssertErrorAsync(late, 401, "not_logged_in");
    }

    [Fact(DisplayName = "US2-AS8 FR-008 requests that need no login are no activity")]
    public async Task US2AS8PublicRequestsAreNoActivity()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player);

        // A browser sends its cookie with every request, also with the public ones.
        host.Clock.Advance(ShortIdle - Margin);
        using var status = await SendWithCookieAsync(host, HttpMethod.Get, "/api/v1/status", session.Pair);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        using var client = host.Connect();
        client.DefaultRequestHeaders.Add("Cookie", session.Pair);
        using var asked = await client.PostAsJsonAsync(
            "/api/v1/confirmation-emails", new { email = player.Email }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);

        host.Clock.Advance(Margin + TimeSpan.FromSeconds(1));
        using var late = await GetAccountAsync(host, session.Pair);
        await AssertErrorAsync(late, 401, "not_logged_in");
    }

    [Fact(DisplayName = "FR-008 the last activity is written only when it is more than one minute old")]
    public async Task FR008ActivityIsWrittenAtMostOnceAMinute()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player);
        var first = Assert.Single(await SessionsAsync(host));
        Assert.False(first.StayLoggedIn);
        Assert.InRange(first.LastActivityAt - first.StartedAt, TimeSpan.Zero, TimeSpan.FromSeconds(1));

        host.Clock.Advance(TimeSpan.FromSeconds(30));
        using var soon = await GetAccountAsync(host, session.Pair);
        Assert.Equal(HttpStatusCode.OK, soon.StatusCode);
        Assert.Equal(first, Assert.Single(await SessionsAsync(host)));

        host.Clock.Advance(TimeSpan.FromSeconds(31));
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        using var later = await GetAccountAsync(host, session.Pair);
        Assert.Equal(HttpStatusCode.OK, later.StatusCode);

        var updated = Assert.Single(await SessionsAsync(host));
        Assert.InRange(updated.LastActivityAt, before, host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1));
        Assert.Equal(first.StartedAt, updated.StartedAt);
    }

    [Fact(DisplayName = "FR-008 the hourly cleanup deletes sessions that have ended and keeps the others")]
    public async Task FR008EndedSessionsAreDeleted()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var shortOne = await LogInPlayerAsync(host, player);
        var longOne = await LogInPlayerAsync(host, player, stayLoggedIn: true);
        Assert.Equal(2, await SessionCountAsync(host));

        host.Clock.Advance(ShortIdle + Margin);

        var waited = Stopwatch.StartNew();
        var sinceHour = Stopwatch.StartNew();
        while (await SessionCountAsync(host) != 1)
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), "the ended session is kept");
            // Should the next run not have been planned yet when the clock moved, another hour starts it.
            if (sinceHour.Elapsed > TimeSpan.FromSeconds(2))
            {
                host.Clock.Advance(TimeSpan.FromHours(1));
                sinceHour.Restart();
            }

            await Task.Delay(100, Cancel);
        }

        using var kept = await GetAccountAsync(host, longOne.Pair);
        await AssertAccountAsync(kept, player);
        using var gone = await GetAccountAsync(host, shortOne.Pair);
        await AssertErrorAsync(gone, 401, "not_logged_in");
    }

    // Logging out

    [Fact(DisplayName = "US2-AS5 FR-007 logging out ends the session at once, also for a copy of its cookie, and is recorded")]
    public async Task US2AS5LoggingOutEndsTheSession()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        using var browser = host.Connect("192.0.2.150");
        using var login = await LogInAsync(browser, player.Email, player.Password, stayLoggedIn: true);
        await AssertNoContentAsync(login);
        var copy = CookiePair(SessionCookie(login));
        using var works = await GetAccountAsync(host, copy);
        await AssertAccountAsync(works, player);

        using var response = await browser.DeleteAsync(new Uri("/api/v1/sessions/current", UriKind.Relative), Cancel);

        await AssertNoContentAsync(response);
        Assert.Equal(0, await SessionCountAsync(host));
        using var sameBrowser = await browser.GetAsync(new Uri("/api/v1/account", UriKind.Relative), Cancel);
        await AssertErrorAsync(sameBrowser, 401, "not_logged_in");
        using var copied = await GetAccountAsync(host, copy);
        await AssertErrorAsync(copied, 401, "not_logged_in");
        using var again = await LogOutAsync(host, copy);
        await AssertErrorAsync(again, 401, "not_logged_in");
        var record = Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "loggedOut");
        Assert.Equal("192.0.2.150", record.IpAddress);
        Assert.Equal(await AccountIdAsync(host, player), record.AccountId);
    }

    [Theory(DisplayName = "US2-AS5 logging out removes the cookie, with and without HTTPS")]
    [InlineData(TestHost.WebUrl)]
    [InlineData(HttpsWebUrl)]
    public async Task US2AS5LoggingOutRemovesTheCookie(string webUrl)
    {
        await using var host = await StartAsync(webUrl);
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player, stayLoggedIn: true);
        var https = webUrl == HttpsWebUrl;

        using var response = await LogOutAsync(host, session.Pair);

        await AssertNoContentAsync(response);
        var cookie = SessionCookie(response);
        Assert.Equal(https ? "__Host-session" : "session", cookie.Name.ToString());
        Assert.Empty(cookie.Value.ToString());
        Assert.True(
            cookie.MaxAge <= TimeSpan.Zero || cookie.Expires < DateTimeOffset.UtcNow,
            "the browser keeps the cookie");
        // A browser ignores a removal of a __Host- cookie without these.
        Assert.Equal("/", cookie.Path.ToString());
        Assert.Equal(https, cookie.Secure);
        Assert.False(cookie.Domain.HasValue, "the cookie has a Domain");
    }

    [Fact(DisplayName = "US2-AS5 another browser of the same player stays logged in")]
    public async Task US2AS5AnotherBrowserStaysLoggedIn()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var first = await LogInPlayerAsync(host, player);
        var second = await LogInPlayerAsync(host, player);
        Assert.NotEqual(first.Value, second.Value);

        using var response = await LogOutAsync(host, first.Pair);

        await AssertNoContentAsync(response);
        using var ended = await GetAccountAsync(host, first.Pair);
        await AssertErrorAsync(ended, 401, "not_logged_in");
        using var other = await GetAccountAsync(host, second.Pair);
        await AssertAccountAsync(other, player);
    }

    [Theory(DisplayName = "FR-014 logging out without a valid session answers not_logged_in and records nothing")]
    [InlineData(null)]
    [InlineData("session=made-up-key")]
    public async Task FR014LoggingOutWithoutASession(string? cookie)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player);

        using var response = await LogOutAsync(host, cookie);

        await AssertErrorAsync(response, 401, "not_logged_in");
        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "loggedOut");
        using var still = await GetAccountAsync(host, session.Pair);
        await AssertAccountAsync(still, player);
    }

    // A new key for every login

    [Fact(DisplayName = "FR-007 a login ends the old session of the same browser and gives a new key")]
    public async Task FR007ALoginEndsTheOldSessionOfTheBrowser()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var other = await ConfirmedAsync(host);
        using var browser = host.Connect();
        var keys = new List<string>();

        // The same player again, and then another player in the same browser.
        foreach (var who in new[] { player, player, other })
        {
            using var response = await LogInAsync(browser, who.Email, who.Password);
            await AssertNoContentAsync(response);
            keys.Add(CookiePair(SessionCookie(response)));
        }

        Assert.Equal(3, keys.Distinct().Count());
        Assert.Equal(1, await SessionCountAsync(host));
        foreach (var old in keys.Take(2))
        {
            using var response = await GetAccountAsync(host, old);
            await AssertErrorAsync(response, 401, "not_logged_in");
        }

        await AssertOwnAccountAsync(browser, other);
    }

    [Fact(DisplayName = "FR-007 a login never takes over a key that the browser brought")]
    public async Task FR007ALoginDoesNotTakeOverAKey()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var planted = "session=" + new string('A', 43);
        using var client = host.Connect();
        using var request = LogInRequest(player.Email, player.Password, stayLoggedIn: false);
        request.Headers.Add("Cookie", planted);

        using var response = await client.SendAsync(request, Cancel);

        await AssertNoContentAsync(response);
        var cookie = SessionCookie(response);
        Assert.NotEqual(planted, CookiePair(cookie));
        // A random key of 256 bits needs at least this many characters.
        Assert.True(cookie.Value.Length >= 43, $"the key has only {cookie.Value.Length} characters");
        using var withPlanted = await GetAccountAsync(host, planted);
        await AssertErrorAsync(withPlanted, 401, "not_logged_in");
    }

    // Private requests

    [Theory(DisplayName = "FR-014 a missing, wrong or changed key answers not_logged_in")]
    [InlineData("missing")]
    [InlineData("empty")]
    [InlineData("made up")]
    [InlineData("changed")]
    [InlineData("shortened")]
    [InlineData("lengthened")]
    public async Task FR014OnlyTheRightKeyCounts(string kind)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var session = await LogInPlayerAsync(host, player);
        var key = session.Value;
        var cookie = kind switch
        {
            "missing" => null,
            "empty" => "session=",
            "made up" => $"session={new string('b', key.Length)}",
            "changed" => $"session={(key[0] == 'A' ? 'B' : 'A')}{key[1..]}",
            "shortened" => $"session={key[..^4]}",
            _ => $"session={key}AAAA",
        };

        using var response = await GetAccountAsync(host, cookie);

        await AssertErrorAsync(response, 401, "not_logged_in");
        using var right = await GetAccountAsync(host, session.Pair);
        await AssertAccountAsync(right, player);
    }

    [Fact(DisplayName = "FR-014 FR-015 each of two players gets only their own account data")]
    public async Task FR014EachPlayerGetsOnlyTheirOwnData()
    {
        await using var host = await services.StartHostAsync();
        var one = await ConfirmedAsync(host);
        var two = await ConfirmedAsync(host);
        using var first = host.Connect();
        using var second = host.Connect();
        using var firstLogin = await LogInAsync(first, one.Email, one.Password);
        await AssertNoContentAsync(firstLogin);
        using var secondLogin = await LogInAsync(second, two.Email, two.Password);
        await AssertNoContentAsync(secondLogin);

        // In turns and at the same moment.
        await AssertOwnAccountAsync(first, one);
        await AssertOwnAccountAsync(second, two);
        await Task.WhenAll(Enumerable.Range(0, 10).SelectMany(_ => new[]
        {
            AssertOwnAccountAsync(first, one),
            AssertOwnAccountAsync(second, two),
        }));

        // What a request says about the other player changes nothing.
        using var asking = await first.GetAsync(
            new Uri($"/api/v1/account?email={Uri.EscapeDataString(two.Email)}", UriKind.Relative), Cancel);
        await AssertAccountAsync(asking, one);
    }

    [Fact(DisplayName = "FR-012 FR-020 the key is in no answer, log line or security record, and the database holds only its hash")]
    public async Task FR012TheKeyStaysInTheCookie()
    {
        var logs = new Logs();
        await using var host = await services.StartHostAsync(
            services: all => all.AddSingleton<ILoggerProvider>(logs));
        var player = await ConfirmedAsync(host);
        using var browser = host.Connect();
        var bodies = new List<string>();

        using var login = await LogInAsync(browser, player.Email, player.Password);
        await AssertNoContentAsync(login);
        var key = SessionCookie(login).Value.ToString();
        var plain = Uri.UnescapeDataString(key);
        bodies.Add(await login.Content.ReadAsStringAsync(Cancel));
        using var account = await browser.GetAsync(new Uri("/api/v1/account", UriKind.Relative), Cancel);
        await AssertAccountAsync(account, player);
        bodies.Add(await account.Content.ReadAsStringAsync(Cancel));

        var stored = await SessionRowAsync(host);
        using var withStoredHash = await GetAccountAsync(host, $"session={Convert.ToHexString(stored.KeyHash)}");
        await AssertErrorAsync(withStoredHash, 401, "not_logged_in");
        Assert.Contains(FormsOf(plain), form => stored.KeyHash.AsSpan().SequenceEqual(SHA256.HashData(form)));
        Assert.DoesNotContain(plain, stored.Text, StringComparison.Ordinal);
        // PostgreSQL writes bytes in hex.
        Assert.All(FormsOf(plain), form =>
            Assert.DoesNotContain(Convert.ToHexString(form), stored.Text, StringComparison.OrdinalIgnoreCase));

        using var logOut = await browser.DeleteAsync(new Uri("/api/v1/sessions/current", UriKind.Relative), Cancel);
        await AssertNoContentAsync(logOut);
        bodies.Add(await logOut.Content.ReadAsStringAsync(Cancel));
        using var refused = await GetAccountAsync(host, $"session={key}");
        await AssertErrorAsync(refused, 401, "not_logged_in");
        bodies.Add(await refused.Content.ReadAsStringAsync(Cancel));
        // A normal stop writes what waits.
        await host.DisposeAsync();

        var records = await host.SecurityRecordsAsync();
        Assert.Contains(records, one => one.Type == "loggedIn");
        Assert.Contains(records, one => one.Type == "loggedOut");
        // The log has the requests, so it was recorded.
        Assert.Contains(logs.Lines, line => line.Contains("/api/v1/sessions", StringComparison.Ordinal));
        foreach (var text in bodies.Concat(records.Select(one => one.Text)).Concat(logs.Lines))
        {
            Assert.DoesNotContain(plain, text, StringComparison.Ordinal);
            Assert.DoesNotContain(key, text, StringComparison.Ordinal);
            Assert.DoesNotContain(Convert.ToHexString(stored.KeyHash), text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.All(logs.Lines, line => Assert.DoesNotContain(player.Password, line, StringComparison.Ordinal));
        Assert.All(logs.Lines, line => Assert.DoesNotContain(player.Email, line, StringComparison.OrdinalIgnoreCase));
    }

    // Helpers

    /// <summary>A session as a browser keeps it: the value of the cookie and the pair that it sends back.</summary>
    private sealed record Session(string Pair, string Value);

    /// <summary>One row of the sessions, without its key.</summary>
    private sealed record SessionTimes(bool StayLoggedIn, DateTime StartedAt, DateTime LastActivityAt);

    private static TimeSpan IdleOf(bool stayLoggedIn) => stayLoggedIn ? LongIdle : ShortIdle;

    private Task<TestHost> StartAsync(string webUrl) =>
        services.StartHostAsync(new Dictionary<string, string> { ["WEB_URL"] = webUrl });

    private static async Task<SignUpDetails> ConfirmedAsync(TestHost host)
    {
        var details = SignUpDetails.New();
        var email = await host.SignUpAndWaitForEmailAsync(details);
        using var client = host.Connect();
        using var response = await client.ConfirmEmailAsync(
            email.TokenFor(AccountRequests.ConfirmEmailPage), details.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return details;
    }

    private static HttpRequestMessage LogInRequest(string email, string password, bool stayLoggedIn) =>
        new(HttpMethod.Post, new Uri("/api/v1/sessions", UriKind.Relative))
        {
            Content = JsonContent.Create(new { email, password, stayLoggedIn }),
        };

    private static async Task<HttpResponseMessage> LogInAsync(
        HttpClient client, string email, string password, bool stayLoggedIn = false)
    {
        using var request = LogInRequest(email, password, stayLoggedIn);
        return await client.SendAsync(request, Cancel);
    }

    /// <summary>Logs in from a browser of its own, which the test then forgets but for the cookie.</summary>
    private static async Task<Session> LogInPlayerAsync(TestHost host, SignUpDetails player, bool stayLoggedIn = false)
    {
        using var client = host.Connect();
        using var response = await LogInAsync(client, player.Email, player.Password, stayLoggedIn);
        await AssertNoContentAsync(response);
        var cookie = SessionCookie(response);
        return new(CookiePair(cookie), cookie.Value.ToString());
    }

    /// <summary>Sends a request from a client that has nothing but this cookie.</summary>
    private static async Task<HttpResponseMessage> SendWithCookieAsync(
        TestHost host, HttpMethod method, string path, string? cookie)
    {
        using var client = host.Connect();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return await client.SendAsync(request, Cancel);
    }

    private static Task<HttpResponseMessage> GetAccountAsync(TestHost host, string? cookie) =>
        SendWithCookieAsync(host, HttpMethod.Get, "/api/v1/account", cookie);

    private static Task<HttpResponseMessage> LogOutAsync(TestHost host, string? cookie) =>
        SendWithCookieAsync(host, HttpMethod.Delete, "/api/v1/sessions/current", cookie);

    private static SetCookieHeaderValue SessionCookie(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies), "the answer sets no cookie");
        return SetCookieHeaderValue.Parse(Assert.Single(cookies));
    }

    private static string CookiePair(SetCookieHeaderValue cookie) => $"{cookie.Name}={cookie.Value}";

    private static void AssertNoStore(HttpResponseMessage response) =>
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");

    private static async Task AssertNoContentAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertNoStore(response);
        Assert.Empty(await response.Content.ReadAsStringAsync(Cancel));
    }

    private static async Task<JsonElement> ReadErrorAsync(HttpResponseMessage response, int status)
    {
        Assert.Equal(status, (int)response.StatusCode);
        AssertNoStore(response);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal(status, error.GetProperty("status").GetInt32());
        return error;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, int status, string code)
    {
        var error = await ReadErrorAsync(response, status);
        Assert.Equal(code, error.GetProperty("code").GetString());
    }

    /// <summary>The display name and email address of this player, and nothing else.</summary>
    private static async Task AssertAccountAsync(HttpResponseMessage response, SignUpDetails player)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        var account = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal(
            ["displayName", "email"],
            account.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal));
        Assert.Equal(player.DisplayName, account.GetProperty("displayName").GetString());
        Assert.Equal(player.Email, account.GetProperty("email").GetString());
    }

    private static async Task AssertOwnAccountAsync(HttpClient browser, SignUpDetails player)
    {
        using var response = await browser.GetAsync(new Uri("/api/v1/account", UriKind.Relative), Cancel);
        await AssertAccountAsync(response, player);
    }

    /// <summary>The bytes that a key may be: its text, or what the text encodes.</summary>
    private static List<byte[]> FormsOf(string key)
    {
        var forms = new List<byte[]> { Encoding.UTF8.GetBytes(key) };
        var base64 = key.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight((base64.Length + 3) / 4 * 4, '=');
        var buffer = new byte[base64.Length];
        if (Convert.TryFromBase64String(base64, buffer, out var length))
        {
            forms.Add(buffer[..length]);
        }

        if (key.Length % 2 == 0 && key.All(char.IsAsciiHexDigit))
        {
            forms.Add(Convert.FromHexString(key));
        }

        return forms;
    }

    private static async Task<Guid> AccountIdAsync(TestHost host, SignUpDetails player)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(
            """SELECT "Id" FROM "Accounts" WHERE "UserName" = @name""", database);
        query.Parameters.AddWithValue("name", player.DisplayName);
        return (Guid)(await query.ExecuteScalarAsync(Cancel))!;
    }

    private static async Task<long> SessionCountAsync(TestHost host)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand("""SELECT count(*) FROM "Sessions" """, database);
        return (long)(await query.ExecuteScalarAsync(Cancel))!;
    }

    private static async Task<IReadOnlyList<SessionTimes>> SessionsAsync(TestHost host)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(
            """SELECT "StayLoggedIn", "StartedAt", "LastActivityAt" FROM "Sessions" """, database);
        await using var rows = await query.ExecuteReaderAsync(Cancel);
        var sessions = new List<SessionTimes>();
        while (await rows.ReadAsync(Cancel))
        {
            sessions.Add(new(rows.GetBoolean(0), rows.GetDateTime(1), rows.GetDateTime(2)));
        }

        return sessions;
    }

    /// <summary>The hash and the whole row, as JSON, of the only session.</summary>
    private static async Task<(byte[] KeyHash, string Text)> SessionRowAsync(TestHost host)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(
            """SELECT s."KeyHash", row_to_json(s)::text FROM "Sessions" AS s""", database);
        await using var rows = await query.ExecuteReaderAsync(Cancel);
        Assert.True(await rows.ReadAsync(Cancel), "there is no session");
        var row = (await rows.GetFieldValueAsync<byte[]>(0, Cancel), rows.GetString(1));
        Assert.False(await rows.ReadAsync(Cancel), "there are more sessions");
        return row;
    }

    /// <summary>Every log line of one host, with the text of an exception.</summary>
    private sealed class Logs : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }
}
