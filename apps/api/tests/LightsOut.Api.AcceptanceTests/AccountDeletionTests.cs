using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// US1-AS2 to AS5: <c>deleteAccount</c>, as agreed in specs/003-profile-account-deletion/contracts.
/// What is left in the tables and logs afterwards, and for how long, is in DeletedDataTests.
///
/// What no endpoint shows is read from the tables of data-model.md of 002 and 003.
/// </summary>
[Trait("Needs", "Docker")]
public class AccountDeletionTests(TestServices services)
{
    private const string HttpsWebUrl = "https://web.test";
    private const string WrongPassword = "not-the-password-of-sign-up";

    // contracts/web.md of 003 fixes it. The text of the email is that of the design.
    private const string DeletedSubject = "Your account was deleted";

    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Deleting

    [Theory(DisplayName = "US1-AS2 the right password deletes the account and removes the session cookie")]
    [InlineData(TestHost.WebUrl)]
    [InlineData(HttpsWebUrl)]
    public async Task US1AS2TheRightPasswordDeletesTheAccount(string webUrl)
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["WEB_URL"] = webUrl });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player, stayLoggedIn: true);
        var https = webUrl == HttpsWebUrl;

        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(response);
        var cookie = response.SessionCookie();
        Assert.Equal(https ? "__Host-session" : "session", cookie.Name.ToString());
        Assert.Empty(cookie.Value.ToString());
        Assert.True(
            cookie.MaxAge <= TimeSpan.Zero || cookie.Expires < DateTimeOffset.UtcNow, "the browser keeps the cookie");
        // A browser ignores a removal of a __Host- cookie without these.
        Assert.Equal("/", cookie.Path.ToString());
        Assert.Equal(https, cookie.Secure);
        Assert.False(cookie.Domain.HasValue, "the cookie has a Domain");
        Assert.Equal(0, await CountAsync(host, "Accounts"));
    }

    [Fact(DisplayName = "US1-AS2 a deletion ends every session of the account")]
    public async Task US1AS2EverySessionEnds()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var first = await host.LogInPlayerAsync(player);
        var second = await host.LogInPlayerAsync(player);
        var lasting = await host.LogInPlayerAsync(player, stayLoggedIn: true);

        using var response = await host.DeleteAccountAsync(second.Pair, player.Password);

        await AssertDeletedAsync(response);
        foreach (var session in new[] { first, second, lasting })
        {
            using var account = await host.GetAccountAsync(session.Pair);
            await AssertErrorAsync(account, 401, "not_logged_in");
        }

        Assert.Equal(0, await CountAsync(host, "Sessions"));
    }

    // The final email

    [Fact(DisplayName = "US1-AS2 FR-007 one final email goes to the old address, with the support address, no link and no display name")]
    public async Task US1AS2FR007TheFinalEmail()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);

        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(response);
        await WaitForFinalEmailAsync(host, player.Email);
        // A stop sends what waits, so there is nothing more to come.
        await host.DisposeAsync();
        var email = Assert.Single(await host.Mail.ToAsync(player.Email), IsFinalEmail);
        Assert.Equal(TestHost.ProductName, email.FromName);
        Assert.Equal(TestHost.SupportEmail, email.FromAddress);
        Assert.Contains(TestHost.ProductName, email.Text, StringComparison.Ordinal);
        Assert.Contains(TestHost.SupportEmail, email.Text, StringComparison.Ordinal);
        Assert.Empty(email.Links);
        Assert.DoesNotContain(player.DisplayName, email.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(player.Password, email.Text, StringComparison.Ordinal);
        // Every placeholder of the text got its value.
        Assert.DoesNotContain("{", email.Text, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "US1-AS2 FR-014 the final email is sent when every email limit of the address is used up, which still applies to a new sign-up")]
    public async Task US1AS2FR014TheFinalEmailIsSentOverTheLimit()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        // The 3 emails of sign-ups: that of the account and two more.
        await SignUpAsync(host, SignUpDetails.New(player.Email));
        await SignUpAsync(host, SignUpDetails.New(player.Email));
        await host.Mail.WaitForAsync(player.Email, 3);
        // And the 3 of password resets.
        for (var request = 0; request < 3; request++)
        {
            await RequestResetAsync(host, player.Email);
        }

        await host.Mail.WaitForAsync(player.Email, 6);

        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(response);
        await WaitForFinalEmailAsync(host, player.Email);

        // US1-AS5: the limit of the address still counts. This sign-up is answered but sends nothing.
        await SignUpAsync(host, SignUpDetails.New(player.Email));
        host.Clock.Advance(Window + TimeSpan.FromMinutes(1));
        var again = SignUpDetails.New(player.Email);
        await SignUpAsync(host, again);
        await host.Mail.WaitForAsync(player.Email, 8);
        await host.DisposeAsync();
        Assert.Equal(8, (await host.Mail.ToAsync(player.Email)).Count);
    }

    [Fact(DisplayName = "US1-AS5 FR-014 the final email takes no place in the email limit of the address")]
    public async Task US1AS5FR014TheFinalEmailDoesNotCount()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "2" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);
        await AssertDeletedAsync(response);
        await WaitForFinalEmailAsync(host, player.Email);

        // The second of the 2 sign-up emails of this hour.
        await SignUpAsync(host, SignUpDetails.New(player.Email));

        await host.Mail.WaitForAsync(player.Email, 3);
    }

    [Fact(DisplayName = "US1-AS5 FR-008 reset emails that were counted before the deletion still count for a new account")]
    public async Task US1AS5FR008TheLimitOfResetEmailsStays()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "1" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await RequestResetAsync(host, player.Email);
        await host.Mail.WaitForAsync(player.Email, 2);
        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);
        await AssertDeletedAsync(response);
        await WaitForFinalEmailAsync(host, player.Email);
        var again = SignUpDetails.New(player.Email);
        await SignUpAndConfirmAsync(host, again);

        // Over the limit, so nothing is sent.
        await RequestResetAsync(host, again.Email);
        // Emails are sent one at a time, so after this one that of the reset would be there.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());
        Assert.Single(await host.Mail.ToAsync(player.Email), HasResetLink);

        host.Clock.Advance(Window + TimeSpan.FromMinutes(1));
        await RequestResetAsync(host, again.Email);
        await WaitUntilAsync(
            async () => (await host.Mail.ToAsync(player.Email)).Count(HasResetLink) == 2,
            "no reset email after the window of the limit");
    }

    [Fact(DisplayName = "US1-AS2 FR-014 the deletion counts when the mail server fails at first, and the final email follows")]
    public async Task US1AS2TheFinalEmailIsTriedAgain()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var before = host.MailServer.Connections;

        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(response);
        await WaitForTriesAsync(host, before + 1);
        Assert.Equal(0, await CountAsync(host, "Accounts"));
        host.MailServer.Behaviour = MailServer.State.Working;
        await WaitForTriesAsync(host, before + 2);
        await WaitForFinalEmailAsync(host, player.Email);
        await host.DisposeAsync();
        Assert.Single(await host.Mail.ToAsync(player.Email), IsFinalEmail);
    }

    [Fact(DisplayName = "US1-AS2 FR-007 the deletion counts when the final email cannot be sent, which is then given up")]
    public async Task US1AS2TheFinalEmailIsGivenUpAfterThreeTries()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var before = host.MailServer.Connections;

        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(response);
        // As for the other emails of 002: the first try and both retries.
        await WaitForTriesAsync(host, before + 3);
        host.MailServer.Behaviour = MailServer.State.Working;
        host.Clock.Advance(Window);
        // Emails are sent one at a time, so after this one the last try has ended.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), IsFinalEmail);
        Assert.Equal(1, await CountAsync(host, "Accounts"));
    }

    // Wrong passwords and the lock

    [Theory(DisplayName = "US1-AS3 a wrong password deletes nothing")]
    [InlineData(WrongPassword)]
    [InlineData("short")]
    [InlineData("pässwörd-with-other-letters")]
    [InlineData("a-tab\tin-the-password")]
    [InlineData("            ")]
    [InlineData("{128}")]
    public async Task US1AS3AWrongPasswordDeletesNothing(string password)
    {
        password = password.Replace("{128}", new string('a', 128), StringComparison.Ordinal);
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var account = await AccountRowAsync(host, player.DisplayName);

        using var response = await host.DeleteAccountAsync(session.Pair, password);

        await AssertErrorAsync(response, 400, "wrong_password");
        Assert.False(response.Headers.Contains("Set-Cookie"), "a refused deletion touches the cookie");
        Assert.Equal(account, await AccountRowAsync(host, player.DisplayName));
        await AssertLoggedInAsync(host, session);
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), IsFinalEmail);
    }

    [Fact(DisplayName = "US1-AS3 FR-002 five wrong passwords lock deletion and login, the session goes on, and after 15 minutes it works")]
    public async Task US1AS3FR002FiveWrongPasswordsLock()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await FailDeletionAsync(host, session, 5);

        using var locked = await host.DeleteAccountAsync(session.Pair, player.Password);
        Assert.InRange(await AssertLockedAsync(locked), 1, 900);
        using var login = await LogInAsync(host, player.Email, player.Password);
        await AssertLockedAsync(login);
        await AssertLoggedInAsync(host, session);
        Assert.Equal(1, await CountAsync(host, "Accounts"));

        host.Clock.Advance(LockTime);
        using var later = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(later);
    }

    [Theory(DisplayName = "FR-002 wrong passwords at login and at deletion count together")]
    [InlineData(5, 0)]
    [InlineData(4, 1)]
    [InlineData(1, 4)]
    public async Task FR002FailuresOfLoginAndDeletionCountTogether(int atLogin, int atDeletion)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await FailLogInAsync(host, player.Email, atLogin);
        await FailDeletionAsync(host, session, atDeletion);

        // With 5 failures at login, a stranger may have caused them.
        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertLockedAsync(deletion);
        using var login = await LogInAsync(host, player.Email, player.Password);
        await AssertLockedAsync(login);
        await AssertLoggedInAsync(host, session);
    }

    [Fact(DisplayName = "FR-002 a password reset ends the lock, and the account can then be deleted")]
    public async Task FR002AResetEndsTheLock()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await FailDeletionAsync(host, session, 5);
        using var locked = await host.DeleteAccountAsync(session.Pair, player.Password);
        await AssertLockedAsync(locked);
        var reset = player with { Password = SignUpDetails.New().Password };
        await RequestResetAsync(host, player.Email);
        var token = await WaitForResetTokenAsync(host, player.Email);
        using var client = host.Connect();
        using var done = await client.ResetPasswordAsync(token, reset.Password);
        Assert.Equal(HttpStatusCode.NoContent, done.StatusCode);

        using var response = await host.DeleteAccountAsync((await host.LogInPlayerAsync(reset)).Pair, reset.Password);

        await AssertDeletedAsync(response);
    }

    // The limit for one connection

    [Fact(DisplayName = "FR-002 the 31st password entry from one connection in 15 minutes is refused, also before the lock")]
    public async Task FR002The31stEntryFromOneConnectionIsRefused()
    {
        const string Address = "192.0.2.78";
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var busy = host.Connect(Address);
        // 5 checked passwords, then 25 that the lock refuses. Each takes a place.
        for (var attempt = 1; attempt <= 30; attempt++)
        {
            using var response = await busy.DeleteAccountAsync(session.Pair, WrongPassword);
            if (attempt <= 5)
            {
                await AssertErrorAsync(response, 400, "wrong_password");
            }
            else
            {
                await AssertLockedAsync(response);
            }
        }

        using var refused = await busy.DeleteAccountAsync(session.Pair, player.Password);

        Assert.InRange(await refused.AssertTooManyRequestsAsync(), 1, 900);
        var record = Assert.Single(await host.LimitRecordsAsync());
        Assert.Equal(Address, record.IpAddress);
    }

    [Fact(DisplayName = "FR-002 deletions and logins count towards one limit of a connection, which refuses without deleting")]
    public async Task FR002DeletionsAndLoginsShareTheLimitOfAConnection()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_LOGINS"] = "3" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var busy = host.Connect();
        using var login = await busy.LogInAsync(TestData.NewEmail(), WrongPassword);
        await AssertErrorAsync(login, 401, "invalid_credentials");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await busy.DeleteAccountAsync(session.Pair, WrongPassword);
            await AssertErrorAsync(response, 400, "wrong_password");
        }

        using var refused = await busy.DeleteAccountAsync(session.Pair, player.Password);

        await refused.AssertTooManyRequestsAsync();
        using var loginToo = await busy.LogInAsync(player.Email, player.Password);
        await loginToo.AssertTooManyRequestsAsync();
        await AssertLoggedInAsync(host, session);
        using var elsewhere = await host.DeleteAccountAsync(session.Pair, player.Password);
        await AssertDeletedAsync(elsewhere);
    }

    [Fact(DisplayName = "FR-002 entries that the limit of a connection refuses do not count towards the lock")]
    public async Task FR002RefusalsOfAConnectionDoNotLock()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_LOGINS"] = "2" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var busy = host.Connect();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await busy.DeleteAccountAsync(session.Pair, WrongPassword);
            await AssertErrorAsync(response, 400, "wrong_password");
        }

        for (var attempt = 0; attempt < 8; attempt++)
        {
            using var refused = await busy.DeleteAccountAsync(session.Pair, WrongPassword);
            await refused.AssertTooManyRequestsAsync();
        }

        using var right = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(right);
    }

    // The order of the checks

    [Theory(DisplayName = "SC-003 without a valid session a deletion is refused and changes nothing")]
    [InlineData("no cookie")]
    [InlineData("made-up key")]
    [InlineData("logged out")]
    [InlineData("idle too long")]
    public async Task SC003WithoutASessionNothingIsDeleted(string kind)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var cookie = kind switch
        {
            "no cookie" => null,
            "made-up key" => $"session={Guid.NewGuid():N}",
            _ => session.Pair,
        };
        if (kind == "logged out")
        {
            using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", session.Pair);
            Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        }
        else if (kind == "idle too long")
        {
            host.Clock.Advance(TimeSpan.FromHours(25));
        }

        using var right = await host.DeleteAccountAsync(cookie, player.Password);
        await AssertErrorAsync(right, 401, "not_logged_in");
        // The session is checked before the fields and before the password.
        using var client = host.Connect();
        using var withoutFields = await client.PostWithCookieAsync(
            AccountRequests.AccountDeletionsPath, cookie, new { });
        await AssertErrorAsync(withoutFields, 401, "not_logged_in");
        using var wrong = await host.DeleteAccountAsync(cookie, WrongPassword);
        await AssertErrorAsync(wrong, 401, "not_logged_in");

        Assert.Equal(1, await CountAsync(host, "Accounts"));
        Assert.Equal(0, await CountAsync(host, "LoginAttempts"));
        Assert.DoesNotContain(
            await host.SecurityRecordsAsync(), one => one.Type is "loginFailed" or "accountDeleted");
    }

    [Theory(DisplayName = "US1-AS1 a deletion without a password, or with too long a one, is refused at its field")]
    [InlineData("{}", "required")]
    [InlineData("""{"password":null}""", "required")]
    [InlineData("""{"password":""}""", "required")]
    [InlineData("""{"password":"{129}"}""", "too_long")]
    public async Task US1AS1APasswordIsRequired(string body, string code)
    {
        body = body.Replace("{129}", new string('a', 129), StringComparison.Ordinal);
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);

        using var response = await SendRawAsync(host, session.Pair, body, "application/json");

        await AssertFieldErrorAsync(response, "password", code);
        Assert.Equal(1, await CountAsync(host, "Accounts"));
    }

    [Fact(DisplayName = "FR-002 an entry with a wrong field takes no place in a limit and is no failed attempt")]
    public async Task FR002AWrongFieldCountsNowhere()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_LOGINS"] = "2" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var busy = host.Connect();
        for (var attempt = 0; attempt < 8; attempt++)
        {
            using var response = await busy.DeleteAccountAsync(session.Pair, "");
            await AssertFieldErrorAsync(response, "password", "required");
        }

        Assert.Equal(0, await CountAsync(host, "LoginAttempts"));
        using var right = await busy.DeleteAccountAsync(session.Pair, player.Password);
        await AssertDeletedAsync(right);
    }

    [Fact(DisplayName = "FR-002 the fields are checked before the limit of the connection and before the lock")]
    public async Task FR002FieldsComeBeforeTheLimitAndTheLock()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_LOGINS"] = "5" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var busy = host.Connect();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await busy.DeleteAccountAsync(session.Pair, WrongPassword);
            await AssertErrorAsync(response, 400, "wrong_password");
        }

        // Both the lock and the limit of this connection apply now.
        using var field = await busy.DeleteAccountAsync(session.Pair, "");
        await AssertFieldErrorAsync(field, "password", "required");
        using var limit = await busy.DeleteAccountAsync(session.Pair, player.Password);
        await limit.AssertTooManyRequestsAsync();
        // A locked address, from a connection under its limit.
        using var lockedField = await host.DeleteAccountAsync(session.Pair, "");
        await AssertFieldErrorAsync(lockedField, "password", "required");
        using var locked = await host.DeleteAccountAsync(session.Pair, WrongPassword);
        await AssertLockedAsync(locked);
    }

    [Theory(DisplayName = "FR-001 a body that is not JSON, as another website could send it, deletes nothing")]
    [InlineData("application/x-www-form-urlencoded", "password={password}", 415, "unsupported_media_type")]
    [InlineData("text/plain", """{"password":"{password}"}""", 415, "unsupported_media_type")]
    [InlineData("application/json", """{"password":""", 400, "bad_request")]
    [InlineData("application/json", "", 400, "bad_request")]
    public async Task FR001OnlyJsonDeletes(string type, string body, int status, string code)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        body = body.Replace("{password}", player.Password, StringComparison.Ordinal);

        using var response = await SendRawAsync(host, session.Pair, body, type);

        await AssertErrorAsync(response, status, code);
        Assert.Equal(1, await CountAsync(host, "Accounts"));
        await AssertLoggedInAsync(host, session);
    }

    // Only the own account

    [Fact(DisplayName = "SC-003 a deletion removes only the account of its session, whatever else the request names")]
    public async Task SC003OnlyTheOwnAccountIsDeleted()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var otherSession = await host.LogInPlayerAsync(other);
        var otherAccount = await AccountRowAsync(host, other.DisplayName);
        var otherId = await AccountIdAsync(host, other.DisplayName);

        // The password of the other account does not fit this session.
        using var crossed = await host.DeleteAccountAsync(session.Pair, other.Password);
        await AssertErrorAsync(crossed, 400, "wrong_password");

        using var client = host.Connect();
        using var response = await client.PostWithCookieAsync(
            AccountRequests.AccountDeletionsPath,
            session.Pair,
            new { password = player.Password, email = other.Email, id = otherId, accountId = otherId });

        await AssertDeletedAsync(response);
        Assert.Equal(1, await CountAsync(host, "Accounts"));
        Assert.Equal(otherAccount, await AccountRowAsync(host, other.DisplayName));
        await AssertLoggedInAsync(host, otherSession);
        using var login = await LogInAsync(host, other.Email, other.Password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(other.Email), IsFinalEmail);
    }

    // What no longer works

    [Fact(DisplayName = "US1-AS4 after a deletion the old password logs in like an address that was never used")]
    public async Task US1AS4TheOldPasswordDoesNotWork()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);
        await AssertDeletedAsync(deletion);

        using var login = await LogInAsync(host, player.Email, player.Password);
        using var unknown = await LogInAsync(host, TestData.NewEmail(), player.Password);

        await AssertErrorAsync(login, 401, "invalid_credentials");
        Assert.Equal(await unknown.WholeAnswerAsync(), await login.WholeAnswerAsync());
    }

    [Fact(DisplayName = "US1-AS4 after a deletion its email links are unknown, also to a new account with the address")]
    public async Task US1AS4OldEmailLinksDoNotWork()
    {
        await using var host = await services.StartHostAsync();
        var player = SignUpDetails.New();
        var confirmation = (await host.SignUpAndWaitForEmailAsync(player)).TokenFor(AccountRequests.ConfirmEmailPage);
        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(confirmation, player.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        var session = await host.LogInPlayerAsync(player);
        await RequestResetAsync(host, player.Email);
        var reset = await WaitForResetTokenAsync(host, player.Email);
        Assert.Equal("valid", await StateOfAsync(host, reset, "resetPassword"));

        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(deletion);
        await AssertOldLinksDoNotWorkAsync();
        var again = SignUpDetails.New(player.Email);
        await SignUpAndConfirmAsync(host, again);
        await AssertOldLinksDoNotWorkAsync();
        using var login = await LogInAsync(host, again.Email, again.Password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);

        async Task AssertOldLinksDoNotWorkAsync()
        {
            Assert.Equal("unknown", await StateOfAsync(host, reset, "resetPassword"));
            Assert.Equal("unknown", await StateOfAsync(host, confirmation, "confirmEmail"));
            using var caller = host.Connect();
            using var resetting = await caller.ResetPasswordAsync(reset, SignUpDetails.New().Password);
            Assert.Equal(HttpStatusCode.BadRequest, resetting.StatusCode);
            using var confirming = await caller.ConfirmEmailAsync(confirmation, player.Password);
            Assert.Equal(HttpStatusCode.BadRequest, confirming.StatusCode);
        }
    }

    [Fact(DisplayName = "US1-AS4 a reset email that still waits at the deletion sends no working link")]
    public async Task US1AS4AWaitingResetEmailGivesNoLink()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var before = host.MailServer.Connections;
        await RequestResetAsync(host, player.Email);
        await WaitForTriesAsync(host, before + 1);

        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);
        await AssertDeletedAsync(deletion);
        host.MailServer.Behaviour = MailServer.State.Working;
        host.Clock.Advance(Window);
        await host.DisposeAsync();

        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), HasResetLink);
    }

    // A second time, and at the same moment

    [Fact(DisplayName = "US1-AS4 a second deletion, from this session or another, asks for a login and does nothing")]
    public async Task US1AS4ASecondDeletionAsksForALogin()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var first = await host.LogInPlayerAsync(player);
        var second = await host.LogInPlayerAsync(player);
        using var deletion = await host.DeleteAccountAsync(first.Pair, player.Password);
        await AssertDeletedAsync(deletion);

        foreach (var session in new[] { first, second })
        {
            using var again = await host.DeleteAccountAsync(session.Pair, player.Password);
            await AssertErrorAsync(again, 401, "not_logged_in");
        }

        await host.DisposeAsync();
        Assert.Single(await host.Mail.ToAsync(player.Email), IsFinalEmail);
        Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "accountDeleted");
    }

    [Fact(DisplayName = "US1-AS2 of two deletions at the same moment one deletes, and one email is sent")]
    public async Task US1AS2TwoDeletionsAtTheSameMoment()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var sessions = new[] { await host.LogInPlayerAsync(player), await host.LogInPlayerAsync(player) };

        var answers = await Task.WhenAll(sessions.Select(one => host.DeleteAccountAsync(one.Pair, player.Password)));

        using var first = answers[0];
        using var second = answers[1];
        await AssertDeletedAsync(Assert.Single(answers, one => one.StatusCode == HttpStatusCode.NoContent));
        await AssertErrorAsync(
            Assert.Single(answers, one => one.StatusCode != HttpStatusCode.NoContent), 401, "not_logged_in");
        Assert.Equal(0, await CountAsync(host, "Accounts"));
        Assert.Equal(0, await CountAsync(host, "LoginAttempts"));
        await host.DisposeAsync();
        Assert.Single(await host.Mail.ToAsync(player.Email), IsFinalEmail);
    }

    [Fact(DisplayName = "US1-AS2 logins, a logout and a sign-up at the same moment do not stop a deletion or leave anything behind")]
    public async Task US1AS2ADeletionCompletesBesideOtherRequests()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var other = await host.LogInPlayerAsync(player);
        var held = SignUpDetails.New(player.Email);

        var deleting = host.DeleteAccountAsync(session.Pair, player.Password);
        var loggingOut = host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", other.Pair);
        // Few enough that they cannot lock the address before the deletion.
        var loggingIn = Enumerable.Range(0, 3).Select(_ => LogInAsync(host, player.Email, player.Password)).ToArray();
        var signingUp = SignUpAsync(host, held);

        using var deletion = await deleting;
        using var logOut = await loggingOut;
        var logins = await Task.WhenAll(loggingIn);
        await signingUp;
        await AssertDeletedAsync(deletion);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        foreach (var login in logins)
        {
            using (login)
            {
                Assert.Contains(login.StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.Unauthorized });
            }
        }

        Assert.Equal(0, await CountAsync(host, "Sessions"));
        // No account and no held name of the old one. The sign-up may have made a new one.
        Assert.DoesNotContain(player.DisplayName, await NamesAsync(host));
        Assert.Equal(0, await CountAsync(host, "ReservedNames"));
    }

    [Fact(DisplayName = "US1-AS2 a password reset at the same moment leaves either no account or the account with its new password")]
    public async Task US1AS2AResetAtTheSameMoment()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await RequestResetAsync(host, player.Email);
        var token = await WaitForResetTokenAsync(host, player.Email);
        var password = SignUpDetails.New().Password;
        using var client = host.Connect();

        var deleting = host.DeleteAccountAsync(session.Pair, player.Password);
        var resetting = client.ResetPasswordAsync(token, password);

        using var deletion = await deleting;
        using var reset = await resetting;
        if (deletion.StatusCode == HttpStatusCode.NoContent)
        {
            Assert.Equal(HttpStatusCode.BadRequest, reset.StatusCode);
            Assert.Equal(0, await CountAsync(host, "Accounts"));
        }
        else
        {
            // The reset was first: it ended the session and changed the password.
            Assert.Contains(
                deletion.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.Unauthorized });
            Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
            using var login = await LogInAsync(host, player.Email, password);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        }
    }

    [Fact(DisplayName = "US1-AS2 a password change at the same moment leaves either no account or the account with its new password")]
    public async Task US1AS2APasswordChangeAtTheSameMoment()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var other = await host.LogInPlayerAsync(player);
        var password = SignUpDetails.New().Password;

        var deleting = host.DeleteAccountAsync(session.Pair, player.Password);
        var changing = host.ChangePasswordAsync(other.Pair, player.Password, password);

        using var deletion = await deleting;
        using var change = await changing;
        if (deletion.StatusCode == HttpStatusCode.NoContent)
        {
            await change.AssertErrorAsync(401, "not_logged_in");
            Assert.Equal(0, await CountAsync(host, "Accounts"));
            Assert.Equal(0, await CountAsync(host, "Sessions"));
        }
        else
        {
            // The change was first: it ended the session of the deletion and changed the password.
            Assert.Contains(
                deletion.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.Unauthorized });
            Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
            using var login = await LogInAsync(host, player.Email, password);
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        }
    }

    // A failure part way

    [Fact(DisplayName = "US1-AS2 FR-007 a deletion that fails part way changes nothing and sends nothing")]
    public async Task US1AS2FR007AFailedDeletionChangesNothing()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var other = await host.LogInPlayerAsync(player);
        var held = SignUpDetails.New(player.Email);
        await SignUpAsync(host, held);
        await RequestResetAsync(host, player.Email);
        var token = await WaitForResetTokenAsync(host, player.Email);
        var account = await AccountRowAsync(host, player.DisplayName);
        // The database refuses the record of the deletion, which is part of its one transaction.
        await ExecuteAsync(
            host,
            """
            CREATE FUNCTION refuse_deletion_record() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN RAISE EXCEPTION 'the test stops the deletion here'; END $$;
            CREATE TRIGGER refuse_deletion_record BEFORE INSERT ON "SecurityRecords"
            FOR EACH ROW WHEN (NEW."Type" = 'accountDeleted') EXECUTE FUNCTION refuse_deletion_record();
            """);

        using var failed = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertErrorAsync(failed, 500, "internal_error");
        Assert.False(failed.Headers.Contains("Set-Cookie"), "a failed deletion touches the cookie");
        Assert.Equal(account, await AccountRowAsync(host, player.DisplayName));
        await AssertLoggedInAsync(host, session);
        await AssertLoggedInAsync(host, other);
        Assert.Equal("valid", await StateOfAsync(host, token, "resetPassword"));
        Assert.Equal(1, await CountAsync(host, "ReservedNames"));

        // The player can try again.
        await ExecuteAsync(host, """DROP TRIGGER refuse_deletion_record ON "SecurityRecords";""");
        using var again = await host.DeleteAccountAsync(session.Pair, player.Password);
        await AssertDeletedAsync(again);
        await host.DisposeAsync();
        Assert.Single(await host.Mail.ToAsync(player.Email), IsFinalEmail);
    }

    // A new sign-up

    [Theory(DisplayName = "US1-AS5 FR-008 the address and the name of a deleted account can be used for a new sign-up")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task US1AS5FR008TheAddressAndTheNameAreFree(bool sameAddress, bool sameName)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var oldId = await AccountIdAsync(host, player.DisplayName);
        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);
        await AssertDeletedAsync(deletion);
        if (sameAddress)
        {
            await WaitForFinalEmailAsync(host, player.Email);
        }

        var details = SignUpDetails.New(sameAddress ? player.Email : TestData.NewEmail());
        if (sameName)
        {
            details = details with { DisplayName = player.DisplayName.ToUpperInvariant() };
        }

        // The sign-up sends the confirmation email of a new address, not "you already have an account".
        await SignUpAndConfirmAsync(host, details);

        var again = await host.LogInPlayerAsync(details);
        using var account = await host.GetAccountAsync(again.Pair);
        Assert.Equal(HttpStatusCode.OK, account.StatusCode);
        Assert.NotEqual(oldId, await AccountIdAsync(host, details.DisplayName));
        using var old = await host.GetAccountAsync(session.Pair);
        await AssertErrorAsync(old, 401, "not_logged_in");
    }

    [Fact(DisplayName = "US1-AS5 FR-008 a name held through the address of a deleted account is free at once")]
    public async Task US1AS5FR008AHeldNameIsReleased()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var held = SignUpDetails.New(player.Email);
        await SignUpAsync(host, held);
        var wanted = SignUpDetails.New() with { DisplayName = held.DisplayName };
        using var client = host.Connect();
        using var before = await client.SignUpAsync(wanted);
        await AssertFieldErrorAsync(before, "displayName", "taken");

        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(deletion);
        await SignUpAsync(host, wanted);
    }

    [Fact(DisplayName = "FR-008 failed logins before the deletion do not count for a new account with the address")]
    public async Task FR008FailedLoginsAreForgotten()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await FailLogInAsync(host, player.Email, 4);

        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(deletion);
        Assert.Equal(0, await CountAsync(host, "LoginAttempts"));
        await WaitForFinalEmailAsync(host, player.Email);
        var again = SignUpDetails.New(player.Email);
        await SignUpAndConfirmAsync(host, again);
        await FailLogInAsync(host, again.Email, 4);
        using var login = await LogInAsync(host, again.Email, again.Password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
    }

    // Security records

    [Fact(DisplayName = "FR-010 a deletion is recorded with its time and address, without the account or secrets")]
    public async Task FR010ADeletionIsRecorded()
    {
        const string Address = "192.0.2.160";
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        using var client = host.Connect(Address);

        using var response = await client.DeleteAccountAsync(session.Pair, player.Password);

        await AssertDeletedAsync(response);
        var records = await host.SecurityRecordsAsync();
        var record = Assert.Single(records, one => one.Type == "accountDeleted");
        Assert.Equal(Address, record.IpAddress);
        Assert.Null(record.AccountId);
        Assert.InRange(record.At, before, host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1));
        AssertNoSecrets(records, player.Password, player.Email, player.DisplayName, session.Value);
    }

    [Fact(DisplayName = "FR-010 wrong passwords and the lock at deletion are recorded with the account, without secrets")]
    public async Task FR010WrongPasswordsAndTheLockAreRecorded()
    {
        const string Address = "192.0.2.161";
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var id = await AccountIdAsync(host, player.DisplayName);
        using var client = host.Connect(Address);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.DeleteAccountAsync(session.Pair, WrongPassword);
            await AssertErrorAsync(response, 400, "wrong_password");
        }

        var records = await host.SecurityRecordsAsync();
        var failures = records.Where(one => one.Type == "loginFailed").ToList();
        Assert.Equal(5, failures.Count);
        var lockStarted = Assert.Single(records, one => one.Type == "loginLocked");
        Assert.All(failures.Append(lockStarted), record =>
        {
            Assert.Equal(Address, record.IpAddress);
            Assert.Equal(id, record.AccountId);
        });
        Assert.DoesNotContain(records, one => one.Type == "accountDeleted");
        AssertNoSecrets(records, WrongPassword, player.Password, player.Email, player.DisplayName);
    }

    // Requests

    private static async Task<HttpResponseMessage> SendRawAsync(TestHost host, string cookie, string body, string type)
    {
        using var client = host.Connect();
        using var request = new HttpRequestMessage(
            HttpMethod.Post, new Uri(AccountRequests.AccountDeletionsPath, UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, type),
        };
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request, Cancel);
    }

    private static async Task SignUpAsync(TestHost host, SignUpDetails details)
    {
        using var client = host.Connect();
        using var response = await client.SignUpAsync(details);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    /// <summary>
    /// Signs up and confirms through the link of the new email, also for an address that got such an
    /// email before.
    /// </summary>
    private static async Task SignUpAndConfirmAsync(TestHost host, SignUpDetails details)
    {
        var known = await ConfirmationTokensAsync(host, details.Email);
        await SignUpAsync(host, details);
        var token = "";
        await WaitUntilAsync(
            async () =>
            {
                token = (await ConfirmationTokensAsync(host, details.Email)).Except(known).FirstOrDefault() ?? "";
                return token.Length > 0;
            },
            $"no new confirmation link arrived at {details.Email}");
        using var client = host.Connect();
        using var response = await client.ConfirmEmailAsync(token, details.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<string[]> ConfirmationTokensAsync(TestHost host, string address) =>
        [.. (await host.Mail.ToAsync(address))
            .Where(one => one.Links.Any(link => link.AbsolutePath == AccountRequests.ConfirmEmailPage))
            .Select(one => one.TokenFor(AccountRequests.ConfirmEmailPage))];

    private static async Task<HttpResponseMessage> LogInAsync(TestHost host, string email, string password)
    {
        using var client = host.Connect();
        return await client.LogInAsync(email, password);
    }

    private static async Task FailLogInAsync(TestHost host, string email, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await LogInAsync(host, email, WrongPassword);
            await AssertErrorAsync(response, 401, "invalid_credentials");
        }
    }

    private static async Task FailDeletionAsync(TestHost host, LoginSession session, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await host.DeleteAccountAsync(session.Pair, WrongPassword);
            await AssertErrorAsync(response, 400, "wrong_password");
        }
    }

    private static async Task RequestResetAsync(TestHost host, string email)
    {
        using var client = host.Connect();
        using var response = await client.RequestPasswordResetEmailAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    private static async Task<string> StateOfAsync(TestHost host, string token, string purpose)
    {
        using var client = host.Connect();
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/email-link-checks", UriKind.Relative), new { token, purpose }, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var check = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        return check.GetProperty("state").GetString()!;
    }

    // Emails

    private static bool IsFinalEmail(Support.Email email) => email.Subject == DeletedSubject;

    private static bool HasResetLink(Support.Email email) =>
        email.Links.Any(link => link.AbsolutePath == AccountRequests.ResetPasswordPage);

    private static Task WaitForFinalEmailAsync(TestHost host, string address) =>
        WaitUntilAsync(
            async () => (await host.Mail.ToAsync(address)).Any(IsFinalEmail),
            $"no email \"{DeletedSubject}\" arrived at {address}");

    private static async Task<string> WaitForResetTokenAsync(TestHost host, string address)
    {
        var token = "";
        await WaitUntilAsync(
            async () =>
            {
                token = (await host.Mail.ToAsync(address))
                    .Where(HasResetLink)
                    .Select(one => one.TokenFor(AccountRequests.ResetPasswordPage))
                    .FirstOrDefault() ?? "";
                return token.Length > 0;
            },
            $"no reset link arrived at {address}");
        return token;
    }

    /// <summary>Waits, at most 30 seconds of real time, for what the API does after its answer.</summary>
    private static async Task WaitUntilAsync(Func<Task<bool>> done, string otherwise)
    {
        var waited = Stopwatch.StartNew();
        while (!await done())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), otherwise);
            await Task.Delay(100, Cancel);
        }
    }

    /// <summary>
    /// Waits until the API has connected to the mail server this often. A retry waits for the clock of
    /// the test, so the clock moves on meanwhile.
    /// </summary>
    private static async Task WaitForTriesAsync(TestHost host, int connections)
    {
        var waited = Stopwatch.StartNew();
        while (host.MailServer.Connections < connections)
        {
            Assert.True(
                waited.Elapsed < TimeSpan.FromSeconds(30),
                $"the API connected {host.MailServer.Connections} of {connections} times");
            host.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(100, Cancel);
        }
    }

    // What no endpoint shows

    private static async Task ExecuteAsync(TestHost host, string statements)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var command = new NpgsqlCommand(statements, database);
        await command.ExecuteNonQueryAsync(Cancel);
    }

    private static async Task<object?> ScalarAsync(TestHost host, string query, string? name = null)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var command = new NpgsqlCommand(query, database);
        if (name is not null)
        {
            command.Parameters.AddWithValue("name", name);
        }

        return await command.ExecuteScalarAsync(Cancel);
    }

    private static async Task<long> CountAsync(TestHost host, string table) =>
        (long)(await ScalarAsync(host, $"""SELECT count(*) FROM "{table}" """))!;

    /// <summary>The whole row of the account, to see that nothing of it changes.</summary>
    private static async Task<string> AccountRowAsync(TestHost host, string displayName) =>
        (string)(await ScalarAsync(
            host, """SELECT row_to_json(a)::text FROM "Accounts" AS a WHERE "UserName" = @name""", displayName))!;

    private static async Task<Guid> AccountIdAsync(TestHost host, string displayName) =>
        (Guid)(await ScalarAsync(host, """SELECT "Id" FROM "Accounts" WHERE "UserName" = @name""", displayName))!;

    private static async Task<string[]> NamesAsync(TestHost host) =>
        (string[])(await ScalarAsync(host, """SELECT coalesce(array_agg("UserName"::text), '{}') FROM "Accounts" """))!;

    // Answers

    private static async Task AssertDeletedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
        Assert.Empty(await response.Content.ReadAsStringAsync(Cancel));
    }

    private static async Task AssertLoggedInAsync(TestHost host, LoginSession session)
    {
        using var response = await host.GetAccountAsync(session.Pair);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<JsonElement> ReadErrorAsync(HttpResponseMessage response, int status)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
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

    private static async Task AssertFieldErrorAsync(HttpResponseMessage response, string field, string code)
    {
        var error = await ReadErrorAsync(response, 400);
        Assert.Equal("validation_failed", error.GetProperty("code").GetString());
        var codes = error.GetProperty("errors").GetProperty(field).EnumerateArray().Select(one => one.GetString());
        Assert.Contains(code, codes);
    }

    /// <summary>A refusal by the lock of the address. Returns the seconds until the next try.</summary>
    private static async Task<int> AssertLockedAsync(HttpResponseMessage response)
    {
        var error = await ReadErrorAsync(response, 429);
        Assert.Equal("login_locked", error.GetProperty("code").GetString());
        var seconds = error.GetProperty("retryAfter").GetInt32();
        Assert.Equal(TimeSpan.FromSeconds(seconds), response.Headers.RetryAfter?.Delta);
        return seconds;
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
