using System.Net;
using LightsOut.Api.AcceptanceTests.Support;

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

    // Deleting

    [Fact(DisplayName = "US1-AS2 the right password deletes the account and removes the session cookie")]
    public async Task US1AS2TheRightPasswordDeletesTheAccount()
    {
        // Over HTTPS, where a browser keeps a __Host- cookie unless its removal is right.
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["WEB_URL"] = HttpsWebUrl });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player, stayLoggedIn: true);
        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);

        await response.AssertNoContentAsync();
        var cookie = response.SessionCookie();
        Assert.Equal("__Host-session", cookie.Name.ToString());
        Assert.Empty(cookie.Value.ToString());
        Assert.True(
            cookie.MaxAge <= TimeSpan.Zero || cookie.Expires < DateTimeOffset.UtcNow, "the browser keeps the cookie");
        // A browser ignores a removal of a __Host- cookie without these.
        Assert.Equal("/", cookie.Path.ToString());
        Assert.True(cookie.Secure);
        Assert.False(cookie.Domain.HasValue, "the cookie has a Domain");
        Assert.Equal(0, await host.CountRowsAsync("Accounts"));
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

        await response.AssertNoContentAsync();
        foreach (var session in new[] { first, second, lasting })
        {
            using var account = await host.GetAccountAsync(session.Pair);
            await account.AssertErrorAsync(401, "not_logged_in");
        }

        Assert.Equal(0, await host.CountRowsAsync("Sessions"));
    }

    // The final email

    [Fact(DisplayName = "US1-AS2 FR-007 one final email goes to the old address, with the support address, no link and no display name, also with every limit of the address reached")]
    public async Task US1AS2FR007TheFinalEmail()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string>
        {
            ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "1",
            ["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "1",
        });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);

        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);

        await response.AssertNoContentAsync();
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

    [Fact(DisplayName = "US1-AS5 FR-008 reset emails that were counted before the deletion still count for a new account")]
    public async Task US1AS5FR008TheLimitOfResetEmailsStays()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "1" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await host.RequestResetAsync(player.Email);
        await host.Mail.WaitForAsync(player.Email, 2);
        using var response = await host.DeleteAccountAsync(session.Pair, player.Password);
        await response.AssertNoContentAsync();
        await WaitForFinalEmailAsync(host, player.Email);
        var again = SignUpDetails.New(player.Email);
        await SignUpAndConfirmAsync(host, again);

        // Over the limit, so nothing is sent.
        await host.RequestResetAsync(again.Email);
        // Emails are sent one at a time, so after this one that of the reset would be there.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());
        Assert.Single(await host.Mail.ToAsync(player.Email), HasResetLink);

        host.Clock.Advance(Window + TimeSpan.FromMinutes(1));
        await host.RequestResetAsync(again.Email);
        await Waiting.UntilAsync(
            async () => (await host.Mail.ToAsync(player.Email)).Count(HasResetLink) == 2,
            "no reset email after the window of the limit");
    }

    // Wrong passwords and the lock

    [Fact(DisplayName = "US1-AS3 a wrong password deletes nothing")]
    public async Task US1AS3AWrongPasswordDeletesNothing()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var account = await host.AccountRowAsync(player);

        using var response = await host.DeleteAccountAsync(session.Pair, WrongPassword);

        await response.AssertErrorAsync(400, "wrong_password");
        Assert.False(response.Headers.Contains("Set-Cookie"), "a refused deletion touches the cookie");
        Assert.Equal(account, await host.AccountRowAsync(player));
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
        Assert.InRange(await locked.AssertLockedAsync(), 1, 900);
        // The fields are checked before the lock.
        using var withoutPassword = await host.DeleteAccountAsync(session.Pair, "");
        await withoutPassword.AssertFieldErrorsAsync(("password", "required"));
        using var login = await host.LogInAsync(player.Email, player.Password);
        await login.AssertLockedAsync();
        await AssertLoggedInAsync(host, session);
        Assert.Equal(1, await host.CountRowsAsync("Accounts"));

        host.Clock.Advance(LockTime);
        using var later = await host.DeleteAccountAsync(session.Pair, player.Password);

        await later.AssertNoContentAsync();
    }

    // The limit for one connection

    [Fact(DisplayName = "FR-002 deletions and logins count towards one limit of a connection, which refuses without deleting")]
    public async Task FR002DeletionsAndLoginsShareTheLimitOfAConnection()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_LOGINS"] = "3" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var busy = host.Connect();
        using var login = await busy.LogInAsync(TestData.NewEmail(), WrongPassword);
        await login.AssertErrorAsync(401, "invalid_credentials");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await busy.DeleteAccountAsync(session.Pair, WrongPassword);
            await response.AssertErrorAsync(400, "wrong_password");
        }

        using var refused = await busy.DeleteAccountAsync(session.Pair, player.Password);

        await refused.AssertTooManyRequestsAsync();
        using var loginToo = await busy.LogInAsync(player.Email, player.Password);
        await loginToo.AssertTooManyRequestsAsync();
        // Refused attempts are no failures: 2 more would otherwise lock the address.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var wrong = await busy.DeleteAccountAsync(session.Pair, WrongPassword);
            await wrong.AssertTooManyRequestsAsync();
        }

        await AssertLoggedInAsync(host, session);
        using var elsewhere = await host.DeleteAccountAsync(session.Pair, player.Password);
        await elsewhere.AssertNoContentAsync();
    }

    // The order of the checks

    [Fact(DisplayName = "SC-003 without a valid session a deletion is refused and changes nothing")]
    public async Task SC003WithoutASessionNothingIsDeleted()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var loggedOut = await host.LogInPlayerAsync(player);
        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", loggedOut.Pair);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        using var client = host.Connect();

        foreach (var cookie in new[] { null, loggedOut.Pair })
        {
            using var right = await host.DeleteAccountAsync(cookie, player.Password);
            await right.AssertErrorAsync(401, "not_logged_in");
            // The session is checked before the fields and before the password.
            using var withoutFields = await client.PostWithCookieAsync(
                AccountRequests.AccountDeletionsPath, cookie, new { });
            await withoutFields.AssertErrorAsync(401, "not_logged_in");
            using var wrong = await host.DeleteAccountAsync(cookie, WrongPassword);
            await wrong.AssertErrorAsync(401, "not_logged_in");
        }

        Assert.Equal(1, await host.CountRowsAsync("Accounts"));
        Assert.Equal(0, await host.CountRowsAsync("LoginAttempts"));
        Assert.DoesNotContain(
            await host.SecurityRecordsAsync(), one => one.Type is "loginFailed" or "accountDeleted");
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
        var otherAccount = await host.AccountRowAsync(other);
        var otherId = await host.AccountIdAsync(other);

        // The password of the other account does not fit this session.
        using var crossed = await host.DeleteAccountAsync(session.Pair, other.Password);
        await crossed.AssertErrorAsync(400, "wrong_password");

        using var client = host.Connect();
        using var response = await client.PostWithCookieAsync(
            AccountRequests.AccountDeletionsPath,
            session.Pair,
            new { password = player.Password, email = other.Email, id = otherId, accountId = otherId });

        await response.AssertNoContentAsync();
        Assert.Equal(1, await host.CountRowsAsync("Accounts"));
        Assert.Equal(otherAccount, await host.AccountRowAsync(other));
        await AssertLoggedInAsync(host, otherSession);
        await host.AssertLogsInAsync(other.Email, other.Password);
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(other.Email), IsFinalEmail);
    }

    // What no longer works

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
        await host.RequestResetAsync(player.Email);
        var reset = await host.WaitForResetTokenAsync(player.Email);
        Assert.Equal("valid", await StateOfAsync(host, reset, "resetPassword"));

        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);

        await deletion.AssertNoContentAsync();
        await AssertOldLinksDoNotWorkAsync();
        var again = SignUpDetails.New(player.Email);
        await SignUpAndConfirmAsync(host, again);
        await AssertOldLinksDoNotWorkAsync();
        await host.AssertLogsInAsync(again.Email, again.Password);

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
        await host.RequestResetAsync(player.Email);
        await host.ForMailTriesAsync(before + 1);

        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);
        await deletion.AssertNoContentAsync();
        host.MailServer.Behaviour = MailServer.State.Working;
        host.Clock.Advance(Window);
        await host.DisposeAsync();

        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), HasResetLink);
    }

    // A second time, and at the same moment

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
        var loggingIn = Enumerable.Range(0, 3).Select(_ => host.LogInAsync(player.Email, player.Password)).ToArray();
        var signingUp = host.SignUpAsync(held);

        using var deletion = await deleting;
        using var logOut = await loggingOut;
        var logins = await Task.WhenAll(loggingIn);
        await signingUp;
        await deletion.AssertNoContentAsync();
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        foreach (var login in logins)
        {
            using (login)
            {
                Assert.Contains(login.StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.Unauthorized });
            }
        }

        Assert.Equal(0, await host.CountRowsAsync("Sessions"));
        // No account and no held name of the old one. The sign-up may have made a new one.
        Assert.Equal(0, await host.AccountsNamedAsync(player.DisplayName));
        Assert.Equal(0, await host.CountRowsAsync("ReservedNames"));
    }

    // A new sign-up

    [Fact(DisplayName = "US1-AS5 FR-008 the address and the name of a deleted account can be used for a new sign-up")]
    public async Task US1AS5FR008TheAddressAndTheNameAreFree()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var oldId = await host.AccountIdAsync(player);
        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);
        await deletion.AssertNoContentAsync();
        await WaitForFinalEmailAsync(host, player.Email);
        var details = SignUpDetails.New(player.Email) with { DisplayName = player.DisplayName.ToUpperInvariant() };

        // The sign-up sends the confirmation email of a new address, not "you already have an account".
        await SignUpAndConfirmAsync(host, details);

        var again = await host.LogInPlayerAsync(details);
        using var account = await host.GetAccountAsync(again.Pair);
        Assert.Equal(HttpStatusCode.OK, account.StatusCode);
        Assert.NotEqual(oldId, await host.AccountIdAsync(details));
        using var old = await host.GetAccountAsync(session.Pair);
        await old.AssertErrorAsync(401, "not_logged_in");
    }

    [Fact(DisplayName = "FR-008 failed logins before the deletion do not count for a new account with the address")]
    public async Task FR008FailedLoginsAreForgotten()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await host.FailLogInsAsync(player.Email, 4);

        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);

        await deletion.AssertNoContentAsync();
        Assert.Equal(0, await host.CountRowsAsync("LoginAttempts"));
        await WaitForFinalEmailAsync(host, player.Email);
        var again = SignUpDetails.New(player.Email);
        await SignUpAndConfirmAsync(host, again);
        await host.FailLogInsAsync(again.Email, 4);
        await host.AssertLogsInAsync(again.Email, again.Password);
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

        await response.AssertNoContentAsync();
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
        var id = await host.AccountIdAsync(player);
        using var client = host.Connect(Address);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.DeleteAccountAsync(session.Pair, WrongPassword);
            await response.AssertErrorAsync(400, "wrong_password");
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

    /// <summary>
    /// Signs up and confirms through the link of the new email, also for an address that got such an
    /// email before.
    /// </summary>
    private static async Task SignUpAndConfirmAsync(TestHost host, SignUpDetails details)
    {
        var known = await ConfirmationTokensAsync(host, details.Email);
        await host.SignUpAsync(details);
        var token = "";
        await Waiting.UntilAsync(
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

    private static async Task FailDeletionAsync(TestHost host, LoginSession session, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await host.DeleteAccountAsync(session.Pair, WrongPassword);
            await response.AssertErrorAsync(400, "wrong_password");
        }
    }

    private static Task<string> StateOfAsync(TestHost host, string token, string purpose) =>
        host.LinkStateAsync(token, purpose);

    // Emails

    private static bool IsFinalEmail(Support.Email email) => email.Subject == DeletedSubject;

    private static bool HasResetLink(Support.Email email) =>
        email.Links.Any(link => link.AbsolutePath == AccountRequests.ResetPasswordPage);

    private static Task WaitForFinalEmailAsync(TestHost host, string address) =>
        Waiting.UntilAsync(
            async () => (await host.Mail.ToAsync(address)).Any(IsFinalEmail),
            $"no email \"{DeletedSubject}\" arrived at {address}");

    // Answers

    private static async Task AssertLoggedInAsync(TestHost host, LoginSession session)
    {
        using var response = await host.GetAccountAsync(session.Pair);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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
