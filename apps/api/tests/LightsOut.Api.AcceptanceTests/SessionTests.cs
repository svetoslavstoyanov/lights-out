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

    private static readonly TimeSpan ShortIdle = TimeSpan.FromHours(24);
    private static readonly TimeSpan LongIdle = TimeSpan.FromDays(14);
    private static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(400);
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(2);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Logging in

    [Fact(DisplayName = "US2-AS1 FR-007 the right details log the player in, whatever the case of the address, and the login is recorded")]
    public async Task US2AS1TheRightDetailsLogIn()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        using var client = host.Connect("192.0.2.140");

        using var response = await client.LogInAsync($"  {player.Email.ToUpperInvariant()} ", player.Password);

        await response.AssertNoContentAsync();
        Assert.NotEmpty(response.SessionCookie().Value.ToString());
        await AssertOwnAccountAsync(client, player);
        var record = Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "loggedIn");
        Assert.Equal("192.0.2.140", record.IpAddress);
        Assert.Equal(await host.AccountIdAsync(player), record.AccountId);
        Assert.InRange(record.At, before, host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1));
    }

    // Wrong details

    [Theory(DisplayName = "US2-AS2 wrong details get one general answer and no session")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US2AS2WrongDetailsAreRefused(bool unknownAddress)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var (email, password) = unknownAddress ? (TestData.NewEmail(), player.Password) : (player.Email, WrongPassword);
        using var client = host.Connect("192.0.2.141");

        using var response = await client.LogInAsync(email, password);

        await response.AssertErrorAsync(401, "invalid_credentials");
        Assert.False(response.Headers.Contains("Set-Cookie"), "a refused login sets a cookie");
        Assert.Equal(0, await host.CountRowsAsync("Sessions"));
        var records = await host.SecurityRecordsAsync();
        Assert.DoesNotContain(records, one => one.Type == "loggedIn");
        var record = Assert.Single(records, one => one.Type == "loginFailed");
        Assert.Equal("192.0.2.141", record.IpAddress);
        Assert.Equal(unknownAddress ? null : await host.AccountIdAsync(player), record.AccountId);
        Assert.DoesNotContain(email, record.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(password, record.Text, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "US2-AS3 FR-004 the right password of an unconfirmed account gets the same whole answer as wrong details")]
    public async Task US2AS3AnUnconfirmedAccountCannotLogIn()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(details);
        using var client = host.Connect("192.0.2.142");
        using var wrong = await client.LogInAsync(details.Email, WrongPassword);
        await wrong.AssertErrorAsync(401, "invalid_credentials");

        using var right = await client.LogInAsync(details.Email, details.Password, stayLoggedIn: true);

        await right.AssertErrorAsync(401, "invalid_credentials");
        Assert.Equal(await wrong.WholeAnswerAsync(), await right.WholeAnswerAsync());
        Assert.False(right.Headers.Contains("Set-Cookie"), "an unconfirmed account gets a cookie");
        Assert.Equal(0, await host.CountRowsAsync("Sessions"));
        var records = await host.SecurityRecordsAsync();
        Assert.DoesNotContain(records, one => one.Type == "loggedIn");
        var failed = records.Where(one => one.Type == "loginFailed").ToArray();
        Assert.Equal(2, failed.Length);
        var account = await host.AccountIdAsync(details);
        Assert.All(failed, one => Assert.Equal((account, "192.0.2.142"), (one.AccountId!.Value, one.IpAddress)));
    }

    // The cookie

    [Theory(DisplayName = "US2-AS4 FR-012 the session cookie has the parts of contracts/web.md, with and without HTTPS")]
    [InlineData(TestHost.WebUrl, false)]
    [InlineData(HttpsWebUrl, true)]
    public async Task US2AS4TheCookieHasItsParts(string webUrl, bool stayLoggedIn)
    {
        await using var host = await StartAsync(webUrl);
        var player = await host.ConfirmedPlayerAsync();
        var https = webUrl == HttpsWebUrl;
        using var client = host.Connect();
        var before = host.Clock.GetUtcNow();

        using var response = await client.LogInAsync(player.Email, player.Password, stayLoggedIn);

        await response.AssertNoContentAsync();
        var cookie = response.SessionCookie();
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
        using var account = await host.GetAccountAsync(cookie.CookiePair());
        Assert.Equal(HttpStatusCode.OK, account.StatusCode);
    }

    [Fact(DisplayName = "FR-012 over HTTPS a key in a cookie without the __Host- prefix is refused")]
    public async Task FR012OverHttpsOnlyTheHostCookieCounts()
    {
        await using var host = await StartAsync(HttpsWebUrl);
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);

        using var response = await host.GetAccountAsync($"session={session.Value}");

        await response.AssertErrorAsync(401, "not_logged_in");
    }

    // The end of a session

    [Theory(DisplayName = "US2-AS8 FR-008 a session ends after 24 hours without activity, with Stay logged in after 14 days, and stays ended")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US2AS8ASessionEndsWithoutActivity(bool stayLoggedIn)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player, stayLoggedIn);

        host.Clock.Advance(IdleOf(stayLoggedIn) + TimeSpan.FromSeconds(1));

        // A refused request is not activity, so the second one is refused too.
        for (var request = 0; request < 2; request++)
        {
            using var response = await host.GetAccountAsync(session.Pair);
            await response.AssertErrorAsync(401, "not_logged_in");
        }

        using var logOut = await LogOutAsync(host, session.Pair);
        await logOut.AssertErrorAsync(401, "not_logged_in");
    }

    [Theory(DisplayName = "US2-AS8 FR-008 activity keeps a session alive, and its time counts from the last activity")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US2AS8ActivityKeepsASessionAlive(bool stayLoggedIn)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player, stayLoggedIn);
        var idle = IdleOf(stayLoggedIn);

        // Three times almost the whole idle time, so the session is far older than it.
        for (var visit = 0; visit < 3; visit++)
        {
            host.Clock.Advance(idle - Margin);
            using var response = await host.GetAccountAsync(session.Pair);
            await AssertAccountAsync(response, player);
        }

        host.Clock.Advance(idle + TimeSpan.FromSeconds(1));
        using var late = await host.GetAccountAsync(session.Pair);
        await late.AssertErrorAsync(401, "not_logged_in");
    }

    [Fact(DisplayName = "US2-AS8 FR-008 requests that need no login are no activity")]
    public async Task US2AS8PublicRequestsAreNoActivity()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);

        // A browser sends its cookie with every request, also with the public ones.
        host.Clock.Advance(ShortIdle - Margin);
        using var status = await host.SendWithCookieAsync(HttpMethod.Get, "/api/v1/status", session.Pair);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        using var client = host.Connect();
        client.DefaultRequestHeaders.Add("Cookie", session.Pair);
        using var asked = await client.PostAsJsonAsync(
            "/api/v1/confirmation-emails", new { email = player.Email }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);

        host.Clock.Advance(Margin + TimeSpan.FromSeconds(1));
        using var late = await host.GetAccountAsync(session.Pair);
        await late.AssertErrorAsync(401, "not_logged_in");
    }

    [Fact(DisplayName = "FR-008 the hourly cleanup deletes sessions that have ended and keeps the others")]
    public async Task FR008EndedSessionsAreDeleted()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var shortOne = await host.LogInPlayerAsync(player);
        var longOne = await host.LogInPlayerAsync(player, stayLoggedIn: true);
        Assert.Equal(2, await host.CountRowsAsync("Sessions"));

        host.Clock.Advance(ShortIdle + Margin);

        await host.ForCleanupAsync(
            async () => await host.CountRowsAsync("Sessions") == 1, "the ended session is kept");

        using var kept = await host.GetAccountAsync(longOne.Pair);
        await AssertAccountAsync(kept, player);
        using var gone = await host.GetAccountAsync(shortOne.Pair);
        await gone.AssertErrorAsync(401, "not_logged_in");
    }

    // Logging out

    [Fact(DisplayName = "US2-AS5 FR-007 logging out ends the session at once, also for a copy of its cookie, and is recorded")]
    public async Task US2AS5LoggingOutEndsTheSession()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        using var browser = host.Connect("192.0.2.150");
        using var login = await browser.LogInAsync(player.Email, player.Password, stayLoggedIn: true);
        await login.AssertNoContentAsync();
        var copy = login.SessionCookie().CookiePair();
        var elsewhere = await host.LogInPlayerAsync(player);
        using var works = await host.GetAccountAsync(copy);
        await AssertAccountAsync(works, player);

        using var response = await browser.DeleteAsync(new Uri("/api/v1/sessions/current", UriKind.Relative), Cancel);

        await response.AssertNoContentAsync();
        // The session of another browser goes on.
        Assert.Equal(1, await host.CountRowsAsync("Sessions"));
        using var other = await host.GetAccountAsync(elsewhere.Pair);
        await AssertAccountAsync(other, player);
        using var sameBrowser = await browser.GetAsync(new Uri("/api/v1/account", UriKind.Relative), Cancel);
        await sameBrowser.AssertErrorAsync(401, "not_logged_in");
        using var copied = await host.GetAccountAsync(copy);
        await copied.AssertErrorAsync(401, "not_logged_in");
        using var again = await LogOutAsync(host, copy);
        await again.AssertErrorAsync(401, "not_logged_in");
        var record = Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "loggedOut");
        Assert.Equal("192.0.2.150", record.IpAddress);
        Assert.Equal(await host.AccountIdAsync(player), record.AccountId);
    }

    [Theory(DisplayName = "US2-AS5 logging out removes the cookie, with and without HTTPS")]
    [InlineData(TestHost.WebUrl)]
    [InlineData(HttpsWebUrl)]
    public async Task US2AS5LoggingOutRemovesTheCookie(string webUrl)
    {
        await using var host = await StartAsync(webUrl);
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player, stayLoggedIn: true);
        var https = webUrl == HttpsWebUrl;

        using var response = await LogOutAsync(host, session.Pair);

        await response.AssertNoContentAsync();
        var cookie = response.SessionCookie();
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

    [Theory(DisplayName = "FR-014 logging out without a valid session answers not_logged_in and records nothing")]
    [InlineData(null)]
    [InlineData("session=made-up-key")]
    public async Task FR014LoggingOutWithoutASession(string? cookie)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);

        using var response = await LogOutAsync(host, cookie);

        await response.AssertErrorAsync(401, "not_logged_in");
        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "loggedOut");
        using var still = await host.GetAccountAsync(session.Pair);
        await AssertAccountAsync(still, player);
    }

    // A new key for every login

    [Fact(DisplayName = "FR-007 a login ends the old session of the same browser and gives a new key")]
    public async Task FR007ALoginEndsTheOldSessionOfTheBrowser()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.ConfirmedPlayerAsync();
        using var browser = host.Connect();
        var keys = new List<string>();

        // The same player again, and then another player in the same browser.
        foreach (var who in new[] { player, player, other })
        {
            using var response = await browser.LogInAsync(who.Email, who.Password);
            await response.AssertNoContentAsync();
            keys.Add(response.SessionCookie().CookiePair());
        }

        Assert.Equal(3, keys.Distinct().Count());
        Assert.Equal(1, await host.CountRowsAsync("Sessions"));
        foreach (var old in keys.Take(2))
        {
            using var response = await host.GetAccountAsync(old);
            await response.AssertErrorAsync(401, "not_logged_in");
        }

        await AssertOwnAccountAsync(browser, other);
    }

    [Fact(DisplayName = "FR-007 a login never takes over a key that the browser brought")]
    public async Task FR007ALoginDoesNotTakeOverAKey()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var planted = "session=" + new string('A', 43);
        using var client = host.Connect();
        using var request = AccountRequests.LogInRequest(player.Email, player.Password, stayLoggedIn: false);
        request.Headers.Add("Cookie", planted);

        using var response = await client.SendAsync(request, Cancel);

        await response.AssertNoContentAsync();
        var cookie = response.SessionCookie();
        Assert.NotEqual(planted, cookie.CookiePair());
        // A random key of 256 bits needs at least this many characters.
        Assert.True(cookie.Value.Length >= 43, $"the key has only {cookie.Value.Length} characters");
        using var withPlanted = await host.GetAccountAsync(planted);
        await withPlanted.AssertErrorAsync(401, "not_logged_in");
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
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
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

        using var response = await host.GetAccountAsync(cookie);

        await response.AssertErrorAsync(401, "not_logged_in");
        using var right = await host.GetAccountAsync(session.Pair);
        await AssertAccountAsync(right, player);
    }

    [Fact(DisplayName = "FR-014 FR-015 each of two players gets only their own account data")]
    public async Task FR014EachPlayerGetsOnlyTheirOwnData()
    {
        await using var host = await services.StartHostAsync();
        var one = await host.ConfirmedPlayerAsync();
        var two = await host.ConfirmedPlayerAsync();
        using var first = host.Connect();
        using var second = host.Connect();
        using var firstLogin = await first.LogInAsync(one.Email, one.Password);
        await firstLogin.AssertNoContentAsync();
        using var secondLogin = await second.LogInAsync(two.Email, two.Password);
        await secondLogin.AssertNoContentAsync();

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
        var logs = new LogLines();
        await using var host = await services.StartHostAsync(
            services: all => all.AddSingleton<ILoggerProvider>(logs));
        var player = await host.ConfirmedPlayerAsync();
        using var browser = host.Connect();
        var bodies = new List<string>();

        using var login = await browser.LogInAsync(player.Email, player.Password);
        await login.AssertNoContentAsync();
        var key = login.SessionCookie().Value.ToString();
        var plain = Uri.UnescapeDataString(key);
        bodies.Add(await login.Content.ReadAsStringAsync(Cancel));
        using var account = await browser.GetAsync(new Uri("/api/v1/account", UriKind.Relative), Cancel);
        await AssertAccountAsync(account, player);
        bodies.Add(await account.Content.ReadAsStringAsync(Cancel));

        var stored = await SessionRowAsync(host);
        using var withStoredHash = await host.GetAccountAsync($"session={Convert.ToHexString(stored.KeyHash)}");
        await withStoredHash.AssertErrorAsync(401, "not_logged_in");
        Assert.Contains(FormsOf(plain), form => stored.KeyHash.AsSpan().SequenceEqual(SHA256.HashData(form)));
        Assert.DoesNotContain(plain, stored.Text, StringComparison.Ordinal);
        // PostgreSQL writes bytes in hex.
        Assert.All(FormsOf(plain), form =>
            Assert.DoesNotContain(Convert.ToHexString(form), stored.Text, StringComparison.OrdinalIgnoreCase));

        using var logOut = await browser.DeleteAsync(new Uri("/api/v1/sessions/current", UriKind.Relative), Cancel);
        await logOut.AssertNoContentAsync();
        bodies.Add(await logOut.Content.ReadAsStringAsync(Cancel));
        using var refused = await host.GetAccountAsync($"session={key}");
        await refused.AssertErrorAsync(401, "not_logged_in");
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

    private static TimeSpan IdleOf(bool stayLoggedIn) => stayLoggedIn ? LongIdle : ShortIdle;

    private Task<TestHost> StartAsync(string webUrl) =>
        services.StartHostAsync(new Dictionary<string, string> { ["WEB_URL"] = webUrl });

    private static Task<HttpResponseMessage> LogOutAsync(TestHost host, string? cookie) =>
        host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", cookie);

    /// <summary>The display name and email address of this player, and nothing else.</summary>
    private static async Task AssertAccountAsync(HttpResponseMessage response, SignUpDetails player)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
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
}
