using System.Net;
using System.Text;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Npgsql;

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

    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string NewName() => SignUpDetails.New().DisplayName;

    // Changing

    [Fact(DisplayName = "US3-AS1 a free name is changed, and every session shows it in place of the old one, also after logging in again")]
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
    }

    [Theory(DisplayName = "US3-AS1 a name at the limits of the rules is accepted and shown as typed")]
    [InlineData("qzj")]
    [InlineData("482")]
    [InlineData("Abcdefghij0123456789")]
    [InlineData("a-b_c")]
    [InlineData("A1-b2_C3-d4")]
    public async Task US3AS1ANameAtTheLimitsIsAccepted(string name)
    {
        await using var host = await services.StartHostAsync();
        var session = await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync());

        using var response = await host.ChangeDisplayNameAsync(session.Pair, name);

        await response.AssertNoContentAsync();
        Assert.Equal(name, await host.DisplayNameAsync(session.Pair));
    }

    [Fact(DisplayName = "US3-AS1 only other upper and lower case of the own name is accepted, and the name stays taken for others")]
    public async Task US3AS1OnlyOtherCaseIsAccepted()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var otherSession = await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync());

        foreach (var name in new[] { player.DisplayName.ToLowerInvariant(), player.DisplayName.ToUpperInvariant() })
        {
            using var response = await host.ChangeDisplayNameAsync(session.Pair, name);
            await response.AssertNoContentAsync();
            Assert.Equal(name, await host.DisplayNameAsync(session.Pair));
        }

        using var taken = await host.ChangeDisplayNameAsync(otherSession.Pair, player.DisplayName);
        await taken.AssertFieldErrorsAsync((Field, "taken"));
        Assert.Equal(2, (await host.SecurityRecordsAsync()).Count(one => one.Type == "displayNameChanged"));
    }

    [Fact(DisplayName = "US3-AS1 the current name, unchanged, is accepted and neither saved nor recorded")]
    public async Task US3AS1TheUnchangedNameIsAccepted()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var account = await host.AccountRowAsync(player);

        using var response = await host.ChangeDisplayNameAsync(session.Pair, player.DisplayName);

        await response.AssertNoContentAsync();
        Assert.Equal(account, await host.AccountRowAsync(player));
        Assert.Equal(player.DisplayName, await host.DisplayNameAsync(session.Pair));
        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "displayNameChanged");
    }

    [Fact(DisplayName = "US3-AS1 the name can be changed while the login lock of the address is active")]
    public async Task US3AS1TheLoginLockDoesNotStopANameChange()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var client = host.Connect();
            using var failed = await client.LogInAsync(player.Email, "not-the-password-of-sign-up");
            await failed.AssertErrorAsync(401, "invalid_credentials");
        }

        using var response = await host.ChangeDisplayNameAsync(session.Pair, NewName());

        await response.AssertNoContentAsync();
    }

    // Taken names

    [Theory(DisplayName = "US3-AS2 the name of another account is taken, whether confirmed or not and in any case, and nothing changes")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task US3AS2TheNameOfAnotherAccountIsTaken(bool confirmed, bool otherCase)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var holder = SignUpDetails.New();
        if (confirmed)
        {
            await host.ConfirmedPlayerAsync(holder);
        }
        else
        {
            await host.SignUpAndWaitForEmailAsync(holder);
        }

        var account = await host.AccountRowAsync(player);
        var holderAccount = await host.AccountRowAsync(holder);

        using var response = await host.ChangeDisplayNameAsync(
            session.Pair, otherCase ? holder.DisplayName.ToLowerInvariant() : holder.DisplayName);

        await response.AssertFieldErrorsAsync((Field, "taken"));
        Assert.Equal(account, await host.AccountRowAsync(player));
        Assert.Equal(holderAccount, await host.AccountRowAsync(holder));
        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "displayNameChanged");
    }

    [Theory(DisplayName = "US3-AS2 a name reserved through another address is taken, in any case")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US3AS2ANameReservedThroughAnotherAddressIsTaken(bool otherCase)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var owner = await host.ConfirmedPlayerAsync();
        var reserved = NewName();
        // A sign-up with the address of a confirmed account reserves its name.
        await SignUpAsync(host, SignUpDetails.New(owner.Email) with { DisplayName = reserved });
        var account = await host.AccountRowAsync(player);

        using var response = await host.ChangeDisplayNameAsync(
            session.Pair, otherCase ? reserved.ToUpperInvariant() : reserved);

        await response.AssertFieldErrorsAsync((Field, "taken"));
        Assert.Equal(account, await host.AccountRowAsync(player));
        Assert.Equal(1, await host.CountRowsAsync("ReservedNames"));
    }

    [Theory(DisplayName = "US3-AS4 the name reserved through the own address can be taken, and is free at once after the next change")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US3AS4TheNameReservedThroughTheOwnAddress(bool otherCase)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var reserved = NewName();
        await SignUpAsync(host, SignUpDetails.New(player.Email) with { DisplayName = reserved });
        var chosen = otherCase ? reserved.ToUpperInvariant() : reserved;

        using var response = await host.ChangeDisplayNameAsync(session.Pair, chosen);

        await response.AssertNoContentAsync();
        Assert.Equal(chosen, await host.DisplayNameAsync(session.Pair));
        // The reservation is gone, or it would hold the name after the next change.
        Assert.Equal(0, await host.CountRowsAsync("ReservedNames"));
        using var next = await host.ChangeDisplayNameAsync(session.Pair, NewName());
        await next.AssertNoContentAsync();
        await SignUpAsync(host, SignUpDetails.New() with { DisplayName = reserved });
    }

    [Theory(DisplayName = "US3-AS4 FR-004 after a change the old name is free at once, for a sign-up and for another player")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US3AS4TheOldNameIsFree(bool bySignUp)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var otherSession = bySignUp ? null : await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync());
        using var response = await host.ChangeDisplayNameAsync(session.Pair, NewName());
        await response.AssertNoContentAsync();

        if (otherSession is null)
        {
            await SignUpAsync(host, SignUpDetails.New() with { DisplayName = player.DisplayName });
        }
        else
        {
            using var taking = await host.ChangeDisplayNameAsync(otherSession.Pair, player.DisplayName);
            await taking.AssertNoContentAsync();
        }

        Assert.Equal(1, await host.AccountsNamedAsync(player.DisplayName));
    }

    [Fact(DisplayName = "US3-AS1 the new name is taken for a sign-up at once")]
    public async Task US3AS1TheNewNameIsTaken()
    {
        await using var host = await services.StartHostAsync();
        var session = await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync());
        var name = NewName();
        using var response = await host.ChangeDisplayNameAsync(session.Pair, name);
        await response.AssertNoContentAsync();
        using var client = host.Connect();

        using var signUp = await client.SignUpAsync(SignUpDetails.New() with { DisplayName = name.ToLowerInvariant() });

        await signUp.AssertFieldErrorsAsync((Field, "taken"));
    }

    // Invalid names

    [Fact(DisplayName = "US3-AS3 an invalid name is refused with its field code, and the name does not change")]
    public async Task US3AS3AnInvalidNameIsRefusedAtItsField()
    {
        // More cases than the default limit of changes.
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_NAME_CHANGES"] = "100" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var account = await host.AccountRowAsync(player);
        // The body, and the code. A separator in the wrong place and spaces are not trimmed away.
        (object Body, string Code)[] cases =
        [
            (new { }, "required"),
            (new { displayName = (string?)null }, "required"),
            (new { displayName = "" }, "required"),
            (new { displayName = "ab" }, "too_short"),
            (new { displayName = "Abcdefghij0123456789x" }, "too_long"),
            (new { displayName = "     " }, "invalid_characters"),
            (new { displayName = "has space" }, "invalid_characters"),
            (new { displayName = " spaced " }, "invalid_characters"),
            (new { displayName = "-abc" }, "invalid_characters"),
            (new { displayName = "abc_" }, "invalid_characters"),
            (new { displayName = "ab--cd" }, "invalid_characters"),
            (new { displayName = "ab-_cd" }, "invalid_characters"),
            (new { displayName = "abc.def" }, "invalid_characters"),
            (new { displayName = "Jos\u00e9123" }, "invalid_characters"),
            (new { displayName = "abc\tdef" }, "invalid_characters"),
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

    [Fact(DisplayName = "US3-AS2 of a name change and a sign-up for one name at the same moment only one succeeds")]
    public async Task US3AS2AChangeAndASignUpAtTheSameMoment()
    {
        await using var host = await services.StartHostAsync();
        var session = await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync());

        for (var round = 0; round < 5; round++)
        {
            var name = NewName();
            using var client = host.Connect();

            var changing = host.ChangeDisplayNameAsync(session.Pair, name);
            var signingUp = client.SignUpAsync(SignUpDetails.New() with { DisplayName = name.ToUpperInvariant() });
            using var change = await changing;
            using var signUp = await signingUp;

            if (change.StatusCode == HttpStatusCode.NoContent)
            {
                await signUp.AssertFieldErrorsAsync((Field, "taken"));
            }
            else
            {
                await change.AssertFieldErrorsAsync((Field, "taken"));
                Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
            }

            Assert.Equal(1, await host.AccountsNamedAsync(name));
        }
    }

    [Fact(DisplayName = "US3-AS1 a name change at the same moment as the deletion does not stop it or leave anything behind")]
    public async Task US3AS1AChangeAtTheSameMomentAsTheDeletion()
    {
        await using var host = await services.StartHostAsync();

        for (var round = 0; round < 3; round++)
        {
            var player = await host.ConfirmedPlayerAsync();
            var session = await host.LogInPlayerAsync(player);
            var other = await host.LogInPlayerAsync(player);
            var name = NewName();

            var deleting = host.DeleteAccountAsync(session.Pair, player.Password);
            var changing = host.ChangeDisplayNameAsync(other.Pair, name);
            using var deletion = await deleting;
            using var change = await changing;

            await deletion.AssertNoContentAsync();
            if (change.StatusCode != HttpStatusCode.NoContent)
            {
                await change.AssertErrorAsync(401, "not_logged_in");
            }

            Assert.Equal(0, await host.AccountsNamedAsync(name));
            Assert.Equal(0, await host.AccountsNamedAsync(player.DisplayName));
            Assert.Equal(0, await host.CountRowsAsync("ReservedNames"));
            Assert.Equal(0, await host.CountRowsAsync("Sessions"));
            // Neither name is held any more.
            await SignUpAsync(host, SignUpDetails.New() with { DisplayName = name });
            await SignUpAsync(host, SignUpDetails.New() with { DisplayName = player.DisplayName });
        }
    }

    // The limit

    [Theory(DisplayName = "FR-011 the limit of name changes of one account is 10 an hour by default and can be changed")]
    [InlineData(null, 10)]
    [InlineData("2", 2)]
    [InlineData("12", 12)]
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
        await SignUpAsync(host, holder);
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

    [Fact(DisplayName = "FR-011 retryAfter is the time until the next allowed change, and changes over the limit do not count")]
    public async Task FR011RetryAfterAndRefusalsOverTheLimit()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await ChangeTimesAsync(host, session, 1);
        host.Clock.Advance(TimeSpan.FromMinutes(20));
        await ChangeTimesAsync(host, session, 9);

        // The first change leaves the window after 40 more minutes.
        using var refused = await host.ChangeDisplayNameAsync(session.Pair, NewName());
        var seconds = await refused.AssertTooManyRequestsAsync();
        Assert.InRange(seconds, 2300, 2400);
        for (var again = 0; again < 5; again++)
        {
            using var more = await host.ChangeDisplayNameAsync(session.Pair, NewName());
            Assert.InRange(await more.AssertTooManyRequestsAsync(), 1, seconds);
        }

        host.Clock.Advance(TimeSpan.FromSeconds(seconds));

        // Only the first one has left the window.
        await ChangeTimesAsync(host, session, 1);
        using var next = await host.ChangeDisplayNameAsync(session.Pair, NewName());
        await next.AssertTooManyRequestsAsync();
        host.Clock.Advance(Window);
        // After a whole window, the full limit is allowed again.
        await ChangeTimesAsync(host, session, 10);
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

    [Fact(DisplayName = "FR-011 requests without a valid session take no place in the limit of the account")]
    public async Task FR011RequestsWithoutASessionDoNotCount()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_NAME_CHANGES"] = "2" });
        var player = await host.ConfirmedPlayerAsync();
        var ended = await host.LogInPlayerAsync(player);
        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", ended.Pair);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await host.ChangeDisplayNameAsync(ended.Pair, NewName());
            await response.AssertErrorAsync(401, "not_logged_in");
        }

        await ChangeTimesAsync(host, await host.LogInPlayerAsync(player), 2);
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
        await SignUpAsync(host, holder);
        var idle = await host.LogInPlayerAsync(player);
        var loggedOut = await host.LogInPlayerAsync(player);
        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", loggedOut.Pair);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        var account = await host.AccountRowAsync(player);
        // Longer than a session without "Stay logged in" lasts without activity.
        host.Clock.Advance(TimeSpan.FromHours(25));
        using var client = host.Connect();

        foreach (var cookie in new[] { null, $"session={Guid.NewGuid():N}", loggedOut.Pair, idle.Pair })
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

    [Fact(DisplayName = "SC-003 after the account is deleted, a change from another session asks for a login and leaves nothing behind")]
    public async Task SC003AfterADeletionAChangeAsksForALogin()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var otherTab = await host.LogInPlayerAsync(player);
        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);
        await deletion.AssertNoContentAsync();
        var name = NewName();

        using var response = await host.ChangeDisplayNameAsync(otherTab.Pair, name);

        await response.AssertErrorAsync(401, "not_logged_in");
        Assert.Equal(0, await host.CountRowsAsync("Accounts"));
        Assert.Equal(0, await host.CountRowsAsync("ReservedNames"));
        await SignUpAsync(host, SignUpDetails.New() with { DisplayName = name });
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

    [Fact(DisplayName = "FR-001 a body that is not JSON, as another website could send it, changes nothing")]
    public async Task FR001OnlyJsonChanges()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var account = await host.AccountRowAsync(player);
        var name = NewName();
        var json = JsonSerializer.Serialize(new { displayName = name });
        (string Type, string Body, int Status, string Code)[] cases =
        [
            ("application/x-www-form-urlencoded", $"displayName={name}", 415, "unsupported_media_type"),
            ("text/plain", json, 415, "unsupported_media_type"),
            ("application/json", json[..^1], 400, "bad_request"),
            ("application/json", "", 400, "bad_request"),
        ];
        using var client = host.Connect();

        foreach (var (type, body, status, code) in cases)
        {
            using var response = await PostRawAsync(client, session.Pair, type, body);
            await response.AssertErrorAsync(status, code);
        }

        Assert.Equal(account, await host.AccountRowAsync(player));
    }

    // A failure part way

    [Fact(DisplayName = "US3-AS1 a change that fails part way changes nothing")]
    public async Task US3AS1AFailedChangeChangesNothing()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var account = await host.AccountRowAsync(player);
        // The database refuses the record of the change.
        await using (var database = await host.OpenDatabaseAsync())
        {
            await using var command = new NpgsqlCommand(
                """
                CREATE FUNCTION refuse_name_record() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'the test stops the change here'; END $$;
                CREATE TRIGGER refuse_name_record BEFORE INSERT ON "SecurityRecords"
                FOR EACH ROW WHEN (NEW."Type" = 'displayNameChanged') EXECUTE FUNCTION refuse_name_record();
                """,
                database);
            await command.ExecuteNonQueryAsync(Cancel);
        }

        using var failed = await host.ChangeDisplayNameAsync(session.Pair, NewName());

        await failed.AssertErrorAsync(500, "internal_error");
        Assert.Equal(account, await host.AccountRowAsync(player));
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

    private static async Task SignUpAsync(TestHost host, SignUpDetails details)
    {
        using var client = host.Connect();
        using var response = await client.SignUpAsync(details);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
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
