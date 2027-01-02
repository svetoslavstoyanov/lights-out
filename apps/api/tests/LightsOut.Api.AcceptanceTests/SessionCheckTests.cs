using System.Net;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// specs/005-redesign, US3 as a caller of the API gets it: <c>getSession</c>, from
/// contracts/session-check.md "API". It tells whether a visitor is logged in, and reads the session
/// without using it.
///
/// What no endpoint shows is read from the table "Sessions" of specs/002-accounts/data-model.md.
/// </summary>
[Trait("Needs", "Docker")]
public class SessionCheckTests(TestServices services)
{
    private const string Check = "/api/v1/sessions/current";
    private const string HttpsWebUrl = "https://web.test";

    private static readonly TimeSpan ShortIdle = TimeSpan.FromHours(24);
    private static readonly TimeSpan LongIdle = TimeSpan.FromDays(14);
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(2);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory(DisplayName = "US3-AS1 FR-011 a session of either kind is logged in, and no longer after its logout")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US3AS1ASessionIsLoggedInUntilItsLogout(bool stayLoggedIn)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player, stayLoggedIn);

        await AssertLoggedInAsync(host, session.Pair, true);

        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, Check, session.Pair);
        await logOut.AssertNoContentAsync();
        await AssertLoggedInAsync(host, session.Pair, false);
    }

    [Theory(DisplayName = "US3-AS2 FR-012 a missing, malformed or unknown key is not logged in, and never an error")]
    [InlineData("missing")]
    [InlineData("empty")]
    [InlineData("made up")]
    [InlineData("changed")]
    [InlineData("shortened")]
    [InlineData("lengthened")]
    [InlineData("other characters")]
    public async Task US3AS2OnlyTheRightKeyIsLoggedIn(string kind)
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
            "lengthened" => $"session={key}AAAA",
            _ => $"session={new string('.', key.Length)}",
        };

        await AssertLoggedInAsync(host, cookie, false);

        // The session itself is untouched by a wrong key.
        await AssertLoggedInAsync(host, session.Pair, true);
    }

    [Fact(DisplayName = "US3-AS2 over HTTPS only the key in the __Host- cookie is logged in")]
    public async Task US3AS2OverHttpsOnlyTheHostCookieCounts()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["WEB_URL"] = HttpsWebUrl });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);

        await AssertLoggedInAsync(host, session.Pair, true);
        await AssertLoggedInAsync(host, $"session={session.Value}", false);
    }

    [Theory(DisplayName = "US3-AS5 FR-013 SC-005 asking never writes the session, which ends at the same time as before")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US3AS5AskingDoesNotKeepASessionAlive(bool stayLoggedIn)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player, stayLoggedIn);
        var idle = stayLoggedIn ? LongIdle : ShortIdle;
        var atLogin = await SessionRowAsync(host);

        // Through almost the whole idle time, the last time shortly before its end. A write of the
        // last activity would be seen here, because that is renewed after one minute.
        foreach (var wait in new[] { idle / 4, idle / 4, idle / 4, (idle / 4) - Margin })
        {
            host.Clock.Advance(wait);
            await AssertLoggedInAsync(host, session.Pair, true);
            Assert.Equal(atLogin, await SessionRowAsync(host));
        }

        host.Clock.Advance(Margin + TimeSpan.FromSeconds(1));

        await AssertLoggedInAsync(host, session.Pair, false);
        using var account = await host.GetAccountAsync(session.Pair);
        await account.AssertErrorAsync(401, "not_logged_in");
    }

    [Fact(DisplayName = "FR-013 asking is counted towards no limit and adds no security record")]
    public async Task FR013AskingCountsTowardsNoLimit()
    {
        const string Address = "192.0.2.160";
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_LOGINS"] = "2" });
        var player = await host.ConfirmedPlayerAsync();
        using var browser = host.Connect(Address);
        using var first = await browser.LogInAsync(player.Email, player.Password);
        await first.AssertNoContentAsync();
        var before = (await host.SecurityRecordsAsync()).Count;

        // From the same connection, far more often than any limit of logins, with and without a
        // session.
        using var unknown = host.Connect(Address);
        unknown.DefaultRequestHeaders.Add("Cookie", $"session={new string('A', 43)}");
        for (var request = 0; request < 30; request++)
        {
            foreach (var client in new[] { browser, unknown })
            {
                using var response = await client.GetAsync(new Uri(Check, UriKind.Relative), Cancel);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }

        Assert.Equal(before, (await host.SecurityRecordsAsync()).Count);
        // The second of the two allowed logins is still free.
        using var second = await browser.LogInAsync(player.Email, player.Password);
        await second.AssertNoContentAsync();
    }

    [Fact(DisplayName = "FR-014 without the database a key answers internal_error, and no usable key is still not logged in")]
    public async Task FR014TheDatabaseIsAskedOnlyForAKey()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await using (var database = await host.OpenDatabaseAsync())
        {
            // Every question about a session now fails, as it does without the database.
            await using var command = new NpgsqlCommand("""ALTER TABLE "Sessions" RENAME TO "Gone" """, database);
            await command.ExecuteNonQueryAsync(Cancel);
        }

        await AssertLoggedInAsync(host, null, false);
        await AssertLoggedInAsync(host, "session=made-up", false);
        using var response = await host.SendWithCookieAsync(HttpMethod.Get, Check, session.Pair);
        await response.AssertErrorAsync(500, "internal_error");
    }

    /// <summary>
    /// Asks with only this cookie. The answer has the one field, is never stored and sets no cookie.
    /// </summary>
    private static async Task AssertLoggedInAsync(TestHost host, string? cookie, bool loggedIn)
    {
        using var response = await host.SendWithCookieAsync(HttpMethod.Get, Check, cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
        Assert.False(response.Headers.Contains("Set-Cookie"), "asking sets a cookie");
        var answer = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Cancel));
        var field = Assert.Single(answer.EnumerateObject());
        Assert.Equal("loggedIn", field.Name);
        Assert.Equal(loggedIn ? JsonValueKind.True : JsonValueKind.False, field.Value.ValueKind);
    }

    /// <summary>The whole row of the only session, as JSON.</summary>
    private static async Task<string> SessionRowAsync(TestHost host)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand("""SELECT row_to_json(s)::text FROM "Sessions" AS s""", database);
        return Assert.IsType<string>(await query.ExecuteScalarAsync(Cancel));
    }
}
