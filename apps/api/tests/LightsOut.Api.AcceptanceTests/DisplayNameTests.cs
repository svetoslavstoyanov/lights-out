using System.Net;
using System.Text;
using LightsOut.Api.AcceptanceTests.Support;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// US3-AS1 to AS4: <c>changeDisplayName</c>, as agreed in specs/003-profile-account-deletion/contracts.
/// When a name is taken, and what happens to a reserved one, is under "Display name" in data-model.md.
///
/// What no endpoint shows is read from the tables of data-model.md of 002 and 003.
/// </summary>
[Trait("Needs", "Docker")]
public class DisplayNameTests(TestServices services)
{
    private const string Field = "displayName";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string NewName() => SignUpDetails.New().DisplayName;

    // Changing

    [Fact(DisplayName = "US3-AS1 a free name is changed, and every session shows it in place of the old one, also after logging in again; the old name is free and the new one is not")]
    public async Task US3AS1AFreeNameIsShownInPlaceOfTheOldOne()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.LogInPlayerAsync(player);
        var session = await host.LogInPlayerAsync(player, stayLoggedIn: true);
        var name = NewName();

        using var response = await host.ChangeDisplayNameAsync(session.Pair, name);

        await response.AssertNoContentAsync();
        Assert.Equal(name, await host.DisplayNameAsync(session.Pair));
        Assert.Equal(name, await host.DisplayNameAsync(other.Pair));
        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", session.Pair);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        var again = await host.LogInPlayerAsync(player);
        Assert.Equal(name, await host.DisplayNameAsync(again.Pair));
        Assert.Equal(1, await host.AccountsNamedAsync(name));
        Assert.Equal(0, await host.AccountsNamedAsync(player.DisplayName));
        await host.SignUpAsync(SignUpDetails.New() with { DisplayName = player.DisplayName });
        Assert.Equal(1, await host.AccountsNamedAsync(player.DisplayName));
        var newPlayer = SignUpDetails.New() with { DisplayName = name };
        using var client = host.Connect();
        using var taken = await client.SignUpAsync(newPlayer);
        await taken.AssertFieldErrorsAsync((Field, "taken"));
    }

    // Taken names

    [Fact(DisplayName = "US3-AS2 a name of another account, also one that is not confirmed, or one reserved through another address is taken, in any case")]
    public async Task US3AS2TheNameOfAnotherAccountIsTaken()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var holder = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(holder);
        var other = await host.ConfirmedPlayerAsync();
        var reserved = NewName();
        await host.SignUpAsync(SignUpDetails.New(other.Email) with { DisplayName = reserved });
        var account = await host.AccountRowAsync(player);
        var holderAccount = await host.AccountRowAsync(holder);

        foreach (var name in new[] { holder.DisplayName.ToLowerInvariant(), reserved.ToUpperInvariant() })
        {
            using var response = await host.ChangeDisplayNameAsync(session.Pair, name);
            await response.AssertFieldErrorsAsync((Field, "taken"));
        }

        Assert.Equal(account, await host.AccountRowAsync(player));
        Assert.Equal(holderAccount, await host.AccountRowAsync(holder));
        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "displayNameChanged");
    }

    [Fact(DisplayName = "US3-AS4 the name reserved through the own address can be taken, and is free at once after the next change")]
    public async Task US3AS4TheNameReservedThroughTheOwnAddress()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var reserved = NewName();
        await host.SignUpAsync(SignUpDetails.New(player.Email) with { DisplayName = reserved });
        var chosen = reserved.ToUpperInvariant();

        using var response = await host.ChangeDisplayNameAsync(session.Pair, chosen);

        await response.AssertNoContentAsync();
        Assert.Equal(chosen, await host.DisplayNameAsync(session.Pair));
        // The reservation is gone, or it would hold the name after the next change.
        Assert.Equal(0, await host.CountRowsAsync("ReservedNames"));
        using var next = await host.ChangeDisplayNameAsync(session.Pair, NewName());
        await next.AssertNoContentAsync();
        await host.SignUpAsync(SignUpDetails.New() with { DisplayName = reserved });
    }

    // Invalid names

    [Fact(DisplayName = "US3-AS3 an invalid name is refused with its field code, and the name does not change")]
    public async Task US3AS3AnInvalidNameIsRefusedAtItsField()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var account = await host.AccountRowAsync(player);
        // The body, and the code. A separator in the wrong place and spaces are not trimmed away.
        // No more cases than the default limit of changes.
        (object Body, string Code)[] cases =
        [
            (new { }, "required"),
            (new { displayName = "ab" }, "too_short"),
            (new { displayName = "Abcdefghij0123456789x" }, "too_long"),
            (new { displayName = " spaced " }, "invalid_characters"),
            (new { displayName = "-abc" }, "invalid_characters"),
            (new { displayName = "ab--cd" }, "invalid_characters"),
            (new { displayName = "Jos\u00e9123" }, "invalid_characters"),
            (new { displayName = "abcdef\n" }, "invalid_characters"),
        ];
        using var client = host.Connect();

        foreach (var (body, code) in cases)
        {
            using var response = await client.PostWithCookieAsync(
                AccountRequests.DisplayNameChangesPath, session.Pair, body);
            await response.AssertFieldErrorsAsync((Field, code));
        }

        Assert.Equal(account, await host.AccountRowAsync(player));
        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "displayNameChanged");
    }

    // The same moment

    [Fact(DisplayName = "US3-AS2 of the players who take one name at the same moment only one succeeds, and the others see that it is taken")]
    public async Task US3AS2OnlyOnePlayerGetsANameAtTheSameMoment()
    {
        await using var host = await services.StartHostAsync();
        var sessions = new List<LoginSession>();
        for (var number = 0; number < 4; number++)
        {
            sessions.Add(await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync()));
        }

        // Several rounds, because one round may happen to run one request after another.
        for (var round = 0; round < 5; round++)
        {
            var name = NewName();

            var answers = await Task.WhenAll(sessions.Select((session, number) => host.ChangeDisplayNameAsync(
                session.Pair, number % 2 == 0 ? name : name.ToUpperInvariant())));

            Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.NoContent);
            foreach (var answer in answers)
            {
                using (answer)
                {
                    if (answer.StatusCode != HttpStatusCode.NoContent)
                    {
                        await answer.AssertFieldErrorsAsync((Field, "taken"));
                    }
                }
            }

            Assert.Equal(1, await host.AccountsNamedAsync(name));
        }
    }

    // The limit

    [Theory(DisplayName = "FR-011 the limit of name changes of one account is 10 an hour by default and can be changed")]
    [InlineData(null, 10)]
    [InlineData("2", 2)]
    public async Task FR011TheLimit(string? setting, int allowed)
    {
        await using var host = await services.StartHostAsync(
            setting is null ? null : new Dictionary<string, string> { ["LIMIT_NAME_CHANGES"] = setting });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var last = await ChangeTimesAsync(host, session, allowed);
        var fresh = NewName();

        using var refused = await host.ChangeDisplayNameAsync(session.Pair, fresh);

        Assert.InRange(await refused.AssertTooManyRequestsAsync(), 3500, 3600);
        Assert.Equal(last, await host.DisplayNameAsync(session.Pair));
        Assert.Equal(0, await host.AccountsNamedAsync(fresh));
    }

    [Fact(DisplayName = "FR-011 every submitted change counts, also one that is refused or changes nothing")]
    public async Task FR011RefusedChangesCount()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var holder = SignUpDetails.New();
        await host.SignUpAsync(holder);
        using var client = host.Connect();
        // 3 names that break a rule, 1 without a name, 1 that cannot be read, 3 taken, 2 unchanged.
        foreach (var invalid in new[] { "ab", "has space", "Abcdefghij0123456789x" })
        {
            using var response = await client.ChangeDisplayNameAsync(session.Pair, invalid);
            await response.AssertErrorAsync(400, "validation_failed");
        }

        using var empty = await client.PostWithCookieAsync(
            AccountRequests.DisplayNameChangesPath, session.Pair, new { });
        await empty.AssertFieldErrorsAsync((Field, "required"));
        using var unreadable = await PostRawAsync(client, session.Pair, "application/json", "{");
        await unreadable.AssertErrorAsync(400, "bad_request");
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await client.ChangeDisplayNameAsync(session.Pair, holder.DisplayName);
            await response.AssertFieldErrorsAsync((Field, "taken"));
        }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await client.ChangeDisplayNameAsync(session.Pair, player.DisplayName);
            await response.AssertNoContentAsync();
        }

        using var valid = await client.ChangeDisplayNameAsync(session.Pair, NewName());
        await valid.AssertTooManyRequestsAsync();
        // The limit comes before the fields.
        using var invalidToo = await client.ChangeDisplayNameAsync(session.Pair, "ab");
        await invalidToo.AssertTooManyRequestsAsync();
        Assert.Equal(player.DisplayName, await host.DisplayNameAsync(session.Pair));
    }

    [Fact(DisplayName = "FR-011 the limit belongs to the account, whatever the session and connection, and not to another account")]
    public async Task FR011TheLimitIsPerAccount()
    {
        const string Address = "192.0.2.190";
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_NAME_CHANGES"] = "2" });
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.ConfirmedPlayerAsync();
        var first = await host.LogInPlayerAsync(player);
        var second = await host.LogInPlayerAsync(player);
        var otherSession = await host.LogInPlayerAsync(other);
        using var client = host.Connect(Address);
        // A request without a session takes no place.
        using var without = await client.ChangeDisplayNameAsync($"session={Guid.NewGuid():N}", NewName());
        await without.AssertErrorAsync(401, "not_logged_in");
        foreach (var session in new[] { first, second })
        {
            using var response = await client.ChangeDisplayNameAsync(session.Pair, NewName());
            await response.AssertNoContentAsync();
        }

        using var refused = await host.ChangeDisplayNameAsync(second.Pair, NewName());
        await refused.AssertTooManyRequestsAsync();

        using var others = await client.ChangeDisplayNameAsync(otherSession.Pair, NewName());
        await others.AssertNoContentAsync();
    }

    [Fact(DisplayName = "FR-011 changes at the same moment cannot pass the limit together")]
    public async Task FR011ChangesAtTheSameMomentCannotPassTheLimit()
    {
        await using var host = await services.StartHostAsync();
        var session = await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync());

        var answers = await Task.WhenAll(
            Enumerable.Range(0, 25).Select(_ => host.ChangeDisplayNameAsync(session.Pair, NewName())));

        var statuses = answers.Select(answer => answer.StatusCode).ToArray();
        foreach (var answer in answers)
        {
            answer.Dispose();
        }

        Assert.Equal(10, statuses.Count(status => status == HttpStatusCode.NoContent));
        Assert.Equal(15, statuses.Count(status => status == HttpStatusCode.TooManyRequests));
    }

    // Session and account

    [Fact(DisplayName = "SC-003 without a valid session a change is refused and changes nothing, also before the fields and taken")]
    public async Task SC003WithoutASessionNothingIsChanged()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var holder = SignUpDetails.New();
        await host.SignUpAsync(holder);
        var loggedOut = await host.LogInPlayerAsync(player);
        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", loggedOut.Pair);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        var account = await host.AccountRowAsync(player);
        using var client = host.Connect();

        foreach (var cookie in new[] { null, loggedOut.Pair })
        {
            foreach (var name in new[] { NewName(), "ab", holder.DisplayName })
            {
                using var response = await client.ChangeDisplayNameAsync(cookie, name);
                await response.AssertErrorAsync(401, "not_logged_in");
            }
        }

        Assert.Equal(account, await host.AccountRowAsync(player));
        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "displayNameChanged");
    }

    [Fact(DisplayName = "SC-003 a change touches only the account of its session, whatever else the request names")]
    public async Task SC003OnlyTheOwnNameIsChanged()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var otherAccount = await host.AccountRowAsync(other);
        var otherId = await host.AccountIdAsync(other);
        var name = NewName();
        using var client = host.Connect();

        using var response = await client.PostWithCookieAsync(
            $"{AccountRequests.DisplayNameChangesPath}?accountId={otherId}",
            session.Pair,
            new { displayName = name, email = other.Email, id = otherId, accountId = otherId });

        await response.AssertNoContentAsync();
        Assert.Equal(name, await host.DisplayNameAsync(session.Pair));
        Assert.Equal(otherAccount, await host.AccountRowAsync(other));
    }

    // Security records

    [Fact(DisplayName = "FR-010 a change is recorded with its time, address and account, without the old or new name")]
    public async Task FR010AChangeIsRecorded()
    {
        const string Address = "192.0.2.191";
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var id = await host.AccountIdAsync(player);
        var name = NewName();
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        using var client = host.Connect(Address);

        // A change to the same name is no change and gets no record.
        using var unchanged = await client.ChangeDisplayNameAsync(session.Pair, player.DisplayName);
        await unchanged.AssertNoContentAsync();
        using var response = await client.ChangeDisplayNameAsync(session.Pair, name);

        await response.AssertNoContentAsync();
        var records = await host.SecurityRecordsAsync();
        var record = Assert.Single(records, one => one.Type == "displayNameChanged");
        Assert.Equal(Address, record.IpAddress);
        Assert.Equal(id, record.AccountId);
        Assert.InRange(record.At, before, host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1));
        AssertNoSecrets(records, player.DisplayName, name, player.Email, player.Password, session.Value);
    }

    [Fact(DisplayName = "FR-010 a reached limit of name changes is recorded once, with the account and without names")]
    public async Task FR010AReachedLimitIsRecorded()
    {
        const string Address = "192.0.2.192";
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_NAME_CHANGES"] = "1" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var id = await host.AccountIdAsync(player);
        var changed = await ChangeTimesAsync(host, session, 1);
        Assert.Empty(await host.LimitRecordsAsync());
        var refusedName = NewName();
        using var client = host.Connect(Address);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var refused = await client.ChangeDisplayNameAsync(session.Pair, refusedName);
            await refused.AssertTooManyRequestsAsync();
        }

        var record = Assert.Single(await host.LimitRecordsAsync());
        Assert.Equal(Address, record.IpAddress);
        Assert.Equal(id, record.AccountId);
        AssertNoSecrets([record], player.DisplayName, changed, refusedName, player.Email, session.Value);
    }

    // Requests

    /// <summary>Changes to new names this often, each accepted, and returns the last name.</summary>
    private static async Task<string> ChangeTimesAsync(TestHost host, LoginSession session, int times)
    {
        var name = "";
        for (var attempt = 0; attempt < times; attempt++)
        {
            name = NewName();
            using var response = await host.ChangeDisplayNameAsync(session.Pair, name);
            await response.AssertNoContentAsync();
        }

        return name;
    }

    private static async Task<HttpResponseMessage> PostRawAsync(
        HttpClient client, string cookie, string type, string body)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post, new Uri(AccountRequests.DisplayNameChangesPath, UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, type),
        };
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request, Cancel);
    }

    private static void AssertNoSecrets(IReadOnlyList<SecurityRecord> records, params string[] secrets)
    {
        var text = string.Join('\n', records.Select(one => one.Text));
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
