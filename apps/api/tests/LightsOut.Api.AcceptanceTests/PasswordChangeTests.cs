using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// US2-AS1 to AS3: <c>changePassword</c>, as agreed in specs/003-profile-account-deletion/contracts.
/// What a change does to sessions, links and failed logins is under "Password" in data-model.md.
///
/// What no endpoint shows is read from the tables of data-model.md of 002 and 003.
/// </summary>
[Trait("Needs", "Docker")]
public class PasswordChangeTests(TestServices services)
{
    private const string HttpsWebUrl = "https://web.test";
    private const string WrongPassword = "not-the-password-of-sign-up";

    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(400);
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string NewPassword() => SignUpDetails.New().Password;

    // Changing

    [Theory(DisplayName = "US2-AS1 the right current password changes the password, and this session goes on with a new key and the same Stay logged in choice")]
    [InlineData(TestHost.WebUrl, false)]
    [InlineData(HttpsWebUrl, true)]
    public async Task US2AS1TheSessionGoesOnWithANewKey(string webUrl, bool stayLoggedIn)
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["WEB_URL"] = webUrl });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player, stayLoggedIn);
        var https = webUrl == HttpsWebUrl;

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        await response.AssertNoContentAsync();
        var cookie = response.SessionCookie();
        Assert.Equal(https ? "__Host-session" : "session", cookie.Name.ToString());
        Assert.NotEmpty(cookie.Value.ToString());
        Assert.NotEqual(session.Value, cookie.Value.ToString());
        Assert.True(cookie.HttpOnly, "page scripts can read the cookie");
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Lax, cookie.SameSite);
        Assert.Equal("/", cookie.Path.ToString());
        Assert.Equal(https, cookie.Secure);
        Assert.False(cookie.Domain.HasValue, "the cookie has a Domain");
        AssertLifetime(cookie, stayLoggedIn);

        // A copy of the old cookie no longer works, the new one does.
        var renewed = cookie.CookiePair();
        await AssertSessionAsync(host, session.Pair, loggedIn: false);
        await AssertSessionAsync(host, renewed, loggedIn: true);

        // The server keeps the choice too: a session lasts 14 days without activity, or 24 hours.
        host.Clock.Advance(stayLoggedIn ? TimeSpan.FromDays(10) : TimeSpan.FromHours(23));
        await AssertSessionAsync(host, renewed, loggedIn: true);
        if (!stayLoggedIn)
        {
            host.Clock.Advance(TimeSpan.FromHours(25));
            await AssertSessionAsync(host, renewed, loggedIn: false);
        }
    }

    [Fact(DisplayName = "US2-AS1 a change ends all other sessions, and afterwards only the new password logs in")]
    public async Task US2AS1AllOtherSessionsEndAndOnlyTheNewPasswordWorks()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.LogInPlayerAsync(player);
        var session = await host.LogInPlayerAsync(player);
        var lasting = await host.LogInPlayerAsync(player, stayLoggedIn: true);
        await host.FailLogInsAsync(player.Email, 4);
        var password = NewPassword();

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, password);

        await response.AssertNoContentAsync();
        Assert.Equal(0, await host.CountRowsAsync("LoginAttempts"));
        foreach (var ended in new[] { other, session, lasting })
        {
            await AssertSessionAsync(host, ended.Pair, loggedIn: false);
        }

        var renewed = response.SessionCookie().CookiePair();
        await AssertSessionAsync(host, renewed, loggedIn: true);
        Assert.Equal(1, await host.CountRowsAsync("Sessions"));
        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", renewed);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        using var old = await host.LogInAsync(player.Email, player.Password);
        await old.AssertErrorAsync(401, "invalid_credentials");
        await host.AssertLogsInAsync(player.Email, password);
    }

    [Fact(DisplayName = "US2-AS1 FR-005 an unused reset link stops working, and its page says that it was used")]
    public async Task US2AS1FR005AnUnusedResetLinkStopsWorking()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await host.RequestResetAsync(player.Email);
        var token = await host.WaitForResetTokenAsync(player.Email);
        Assert.Equal("valid", await StateOfAsync(host, token));
        var password = NewPassword();

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, password);

        await response.AssertNoContentAsync();
        Assert.Equal("used", await StateOfAsync(host, token));
        using var client = host.Connect();
        using var reset = await client.ResetPasswordAsync(token, NewPassword());
        await reset.AssertErrorAsync(400, "link_used");
        await AssertSessionAsync(host, response.SessionCookie().CookiePair(), loggedIn: true);
        await host.AssertLogsInAsync(player.Email, password);
    }

    // The notice

    [Fact(DisplayName = "US2-AS1 FR-005 one notice goes to the player, with the new wording, a link to reset the password and no password, also with every limit of the address reached")]
    public async Task US2AS1FR005TheNotice()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string>
        {
            ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "1",
            ["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "1",
        });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var password = NewPassword();

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, password);

        await response.AssertNoContentAsync();
        await WaitForNoticeAsync(host, player.Email);
        // A stop sends what waits, so there is nothing more to come.
        await host.DisposeAsync();
        var notice = Assert.Single(await host.Mail.ToAsync(player.Email), IsNotice);
        PasswordChangedNotice.AssertText(notice);
        Assert.Equal(TestHost.ProductName, notice.FromName);
        Assert.Equal(TestHost.SupportEmail, notice.FromAddress);
        Assert.Contains(TestHost.ProductDomain, notice.Text, StringComparison.Ordinal);
        Assert.Contains(TestHost.SupportEmail, notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("{", notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(player.Password, notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(password, notice.Text, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "US2-AS1 FR-013 the notice is in the language of the account")]
    public async Task US2AS1FR013TheNoticeIsInTheLanguageOfTheAccount()
    {
        await using var host = await services.StartHostAsync();
        var player = SignUpDetails.New();
        using (var client = host.Connect())
        {
            using var signUp = await client.PostAsJsonAsync(
                "/api/v1/accounts",
                new
                {
                    email = player.Email,
                    password = player.Password,
                    displayName = player.DisplayName,
                    language = "en-XA",
                    isAtLeast16 = true,
                    termsVersion = Terms.Version,
                    privacyVersion = Terms.PrivacyVersion,
                },
                Cancel);
            Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
            var confirmation = (await host.Mail.WaitForAsync(player.Email))[0];
            using var confirm = await client.ConfirmEmailAsync(
                confirmation.TokenFor(AccountRequests.ConfirmEmailPage), player.Password);
            Assert.Equal(HttpStatusCode.NoContent, confirm.StatusCode);
        }

        var session = await host.LogInPlayerAsync(player);
        var subject = TestLanguage("email_password_changed_subject");
        Assert.NotEqual(PasswordChangedNotice.Subject, subject);

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        await response.AssertNoContentAsync();
        await Waiting.UntilAsync(
            async () => (await host.Mail.ToAsync(player.Email)).Any(one => one.Subject == subject),
            $"no notice in en-XA arrived at {player.Email}");
        await host.DisposeAsync();
        var notice = Assert.Single(await host.Mail.ToAsync(player.Email), one => one.Subject == subject);
        var text = $"{TestLanguage("email_password_changed_text")}\n\n{TestLanguage("email_footer")}"
            .Replace("{productName}", TestHost.ProductName, StringComparison.Ordinal)
            .Replace("{productDomain}", TestHost.ProductDomain, StringComparison.Ordinal)
            .Replace("{supportEmail}", TestHost.SupportEmail, StringComparison.Ordinal)
            .Replace("{resetLink}", $"{TestHost.WebUrl}/forgot-password", StringComparison.Ordinal);
        Assert.Equal(text, notice.Text.ReplaceLineEndings("\n").Trim());
        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), IsNotice);
    }

    // Wrong current password and the lock

    [Fact(DisplayName = "US2-AS2 a wrong current password changes nothing, and one that could never be right is only wrong_password")]
    public async Task US2AS2AWrongPasswordChangesNothing()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var other = await host.LogInPlayerAsync(player);
        await host.RequestResetAsync(player.Email);
        var token = await host.WaitForResetTokenAsync(player.Email);
        var account = await host.AccountRowAsync(player);

        foreach (var wrong in new[] { WrongPassword, "short", "pässwörd-with-other-letters" })
        {
            using var response = await host.ChangePasswordAsync(session.Pair, wrong, NewPassword());
            await response.AssertErrorAsync(400, "wrong_password");
            Assert.False(response.Headers.Contains("Set-Cookie"), "a refused change touches the cookie");
        }

        Assert.Equal(account, await host.AccountRowAsync(player));
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
        await AssertSessionAsync(host, other.Pair, loggedIn: true);
        Assert.Equal("valid", await StateOfAsync(host, token));
        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "passwordChanged");
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), IsNotice);
    }

    [Fact(DisplayName = "US2-AS2 FR-002 five wrong current passwords lock change and login, the session goes on, and after 15 minutes it works")]
    public async Task US2AS2FR002FiveWrongPasswordsLock()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await FailChangeAsync(host, session, 5);
        var account = await host.AccountRowAsync(player);

        using var locked = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());
        Assert.InRange(await locked.AssertLockedAsync(), 1, 900);
        // The fields are checked before the lock.
        using var refusedField = await host.ChangePasswordAsync(session.Pair, player.Password, "eleven-char");
        await refusedField.AssertFieldErrorsAsync(("newPassword", "too_short"));
        using var login = await host.LogInAsync(player.Email, player.Password);
        await login.AssertLockedAsync();
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
        Assert.Equal(account, await host.AccountRowAsync(player));

        host.Clock.Advance(LockTime);
        using var later = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        await later.AssertNoContentAsync();
    }

    [Fact(DisplayName = "US2-AS2 FR-002 wrong passwords at login, deletion and change count towards one lock")]
    public async Task US2AS2FR002FailuresCountTogether()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await host.FailLogInsAsync(player.Email, 2);
        using (var wrong = await host.DeleteAccountAsync(session.Pair, WrongPassword))
        {
            await wrong.AssertErrorAsync(400, "wrong_password");
        }

        await FailChangeAsync(host, session, 2);

        using var change = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        await change.AssertLockedAsync();
        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);
        await deletion.AssertLockedAsync();
        using var login = await host.LogInAsync(player.Email, player.Password);
        await login.AssertLockedAsync();
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
    }

    // The limit for one connection

    [Fact(DisplayName = "FR-002 changes and logins count towards one limit of a connection, which refuses without changing")]
    public async Task FR002ChangesAndLoginsShareTheLimitOfAConnection()
    {
        const string Address = "192.0.2.80";
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_LOGINS"] = "3" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var busy = host.Connect(Address);
        using var login = await busy.LogInAsync(TestData.NewEmail(), WrongPassword);
        await login.AssertErrorAsync(401, "invalid_credentials");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await busy.ChangePasswordAsync(session.Pair, WrongPassword, NewPassword());
            await response.AssertErrorAsync(400, "wrong_password");
        }

        var account = await host.AccountRowAsync(player);

        using var refused = await busy.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        Assert.InRange(await refused.AssertTooManyRequestsAsync(), 1, 900);
        using var loginToo = await busy.LogInAsync(player.Email, player.Password);
        await loginToo.AssertTooManyRequestsAsync();
        // Refused attempts are no failures: 2 more would otherwise lock the address.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var wrong = await busy.ChangePasswordAsync(session.Pair, WrongPassword, NewPassword());
            await wrong.AssertTooManyRequestsAsync();
        }
        Assert.Equal(account, await host.AccountRowAsync(player));
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
        var limit = Assert.Single(await host.LimitRecordsAsync(), one => one.IpAddress == Address);
        Assert.DoesNotContain(player.Password, limit.Text, StringComparison.Ordinal);
        using var elsewhere = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());
        await elsewhere.AssertNoContentAsync();
    }

    // The fields

    [Fact(DisplayName = "US2-AS3 a new password that breaks the rules, or a missing field, is refused at its field and changes nothing")]
    public async Task US2AS3AFieldThatBreaksTheRulesIsRefused()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var other = await host.LogInPlayerAsync(player);
        var account = await host.AccountRowAsync(player);
        var valid = NewPassword();
        const string Current = "currentPassword";
        const string New = "newPassword";
        // What is sent for each field, and the codes. A field that is null is left out.
        (string? CurrentPassword, string? NewPassword, (string, string)[] Errors)[] cases =
        [
            (new string('a', 129), valid, [(Current, "too_long")]),
            (player.Password, "", [(New, "required")]),
            (player.Password, "eleven-char", [(New, "too_short")]),
            (player.Password, new string('a', 129), [(New, "too_long")]),
            (player.Password, "pässwörd-with-other-letters", [(New, "invalid_characters")]),
            (player.Password, "passwordpassword", [(New, "too_common")]),
            (null, null, [(Current, "required"), (New, "required")]),
            // The fields come before the password, so a wrong one is not named together with them.
            (WrongPassword, "eleven-char", [(New, "too_short")]),
        ];
        using var client = host.Connect();

        foreach (var (current, chosen, errors) in cases)
        {
            var body = new Dictionary<string, string>();
            if (current is not null)
            {
                body[Current] = current;
            }

            if (chosen is not null)
            {
                body[New] = chosen;
            }

            using var response = await client.PostWithCookieAsync(AccountRequests.PasswordChangesPath, session.Pair, body);
            await response.AssertFieldErrorsAsync(errors);
            Assert.False(response.Headers.Contains("Set-Cookie"), "a refused change touches the cookie");
        }

        Assert.Equal(account, await host.AccountRowAsync(player));
        Assert.Equal(0, await host.CountRowsAsync("LoginAttempts"));
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
        await AssertSessionAsync(host, other.Pair, loggedIn: true);
        Assert.DoesNotContain(
            await host.SecurityRecordsAsync(), one => one.Type is "passwordChanged" or "loginFailed");
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), IsNotice);
    }

    // Session and account

    [Fact(DisplayName = "SC-003 without a valid session a change is refused and changes nothing, also before the fields and the password")]
    public async Task SC003WithoutASessionNothingIsChanged()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var loggedOut = await host.LogInPlayerAsync(player);
        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", loggedOut.Pair);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        var account = await host.AccountRowAsync(player);
        using var client = host.Connect();

        foreach (var cookie in new[] { null, loggedOut.Pair })
        {
            using var right = await client.ChangePasswordAsync(cookie, player.Password, NewPassword());
            await right.AssertErrorAsync(401, "not_logged_in");
            using var withoutFields = await client.PostWithCookieAsync(
                AccountRequests.PasswordChangesPath, cookie, new { });
            await withoutFields.AssertErrorAsync(401, "not_logged_in");
            using var wrong = await client.ChangePasswordAsync(cookie, WrongPassword, NewPassword());
            await wrong.AssertErrorAsync(401, "not_logged_in");
        }

        Assert.Equal(account, await host.AccountRowAsync(player));
        Assert.Equal(0, await host.CountRowsAsync("LoginAttempts"));
        Assert.DoesNotContain(
            await host.SecurityRecordsAsync(), one => one.Type is "passwordChanged" or "loginFailed");
    }

    [Fact(DisplayName = "SC-003 a change touches only the account of its session, whatever else the request names")]
    public async Task SC003OnlyTheOwnPasswordIsChanged()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var otherSession = await host.LogInPlayerAsync(other);
        var otherAccount = await host.AccountRowAsync(other);
        var otherId = await host.AccountIdAsync(other);
        var password = NewPassword();

        // The password of the other account does not fit this session.
        using var crossed = await host.ChangePasswordAsync(session.Pair, other.Password, password);
        await crossed.AssertErrorAsync(400, "wrong_password");

        using var client = host.Connect();
        using var response = await client.PostWithCookieAsync(
            AccountRequests.PasswordChangesPath,
            session.Pair,
            new
            {
                currentPassword = player.Password,
                newPassword = password,
                email = other.Email,
                id = otherId,
                accountId = otherId,
            });

        await response.AssertNoContentAsync();
        Assert.Equal(otherAccount, await host.AccountRowAsync(other));
        await AssertSessionAsync(host, otherSession.Pair, loggedIn: true);
        await host.AssertLogsInAsync(other.Email, other.Password);
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(other.Email), IsNotice);
    }

    // Security records

    [Fact(DisplayName = "FR-010 a change is recorded with its time, address and account, without passwords or names")]
    public async Task FR010AChangeIsRecorded()
    {
        const string Address = "192.0.2.170";
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var id = await host.AccountIdAsync(player);
        var password = NewPassword();
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        using var client = host.Connect(Address);

        using var response = await client.ChangePasswordAsync(session.Pair, player.Password, password);

        await response.AssertNoContentAsync();
        var records = await host.SecurityRecordsAsync();
        var record = Assert.Single(records, one => one.Type == "passwordChanged");
        Assert.Equal(Address, record.IpAddress);
        Assert.Equal(id, record.AccountId);
        Assert.InRange(record.At, before, host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1));
        // That type is for a reset link.
        Assert.DoesNotContain(records, one => one.Type == "passwordReset");
        AssertNoSecrets(
            records,
            player.Password,
            password,
            player.Email,
            player.DisplayName,
            session.Value,
            response.SessionCookie().Value.ToString());
    }

    [Fact(DisplayName = "FR-010 wrong current passwords and the lock are recorded with the account, without secrets")]
    public async Task FR010WrongPasswordsAndTheLockAreRecorded()
    {
        const string Address = "192.0.2.171";
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var id = await host.AccountIdAsync(player);
        var chosen = NewPassword();
        using var client = host.Connect(Address);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.ChangePasswordAsync(session.Pair, WrongPassword, chosen);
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
        Assert.DoesNotContain(records, one => one.Type == "passwordChanged");
        AssertNoSecrets(records, WrongPassword, chosen, player.Password, player.Email, player.DisplayName);
    }

    // Requests

    private static async Task FailChangeAsync(TestHost host, LoginSession session, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await host.ChangePasswordAsync(session.Pair, WrongPassword, NewPassword());
            await response.AssertErrorAsync(400, "wrong_password");
        }
    }

    private static Task<string> StateOfAsync(TestHost host, string token) =>
        host.LinkStateAsync(token, "resetPassword");

    // Answers

    private static async Task AssertSessionAsync(TestHost host, string cookie, bool loggedIn)
    {
        using var response = await host.GetAccountAsync(cookie);
        if (loggedIn)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        else
        {
            await response.AssertErrorAsync(401, "not_logged_in");
        }
    }

    /// <summary>Until the browser closes, or 400 days with "Stay logged in", as contracts/web.md says.</summary>
    private static void AssertLifetime(SetCookieHeaderValue cookie, bool stayLoggedIn)
    {
        if (!stayLoggedIn)
        {
            Assert.Null(cookie.MaxAge);
            Assert.Null(cookie.Expires);
            return;
        }

        var lifetime = cookie.MaxAge ?? cookie.Expires - DateTimeOffset.UtcNow;
        Assert.NotNull(lifetime);
        Assert.InRange(lifetime.Value, CookieLifetime - Window, CookieLifetime + Window);
    }

    private static void AssertNoSecrets(IReadOnlyList<SecurityRecord> records, params string[] secrets)
    {
        var text = string.Join('\n', records.Select(one => one.Text));
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    // Emails

    /// <summary>A text of the test language, from the message file that the web app and the API use.</summary>
    private static string TestLanguage(string key)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "apps/web/messages/en-XA.json")))
        {
            folder = folder.Parent ?? throw new InvalidOperationException("en-XA.json was not found.");
        }

        var json = File.ReadAllText(Path.Combine(folder.FullName, "apps/web/messages/en-XA.json"));
        return JsonElement.Parse(json).GetProperty(key).GetString()!;
    }

    private static bool IsNotice(Support.Email email) => email.Subject == PasswordChangedNotice.Subject;

    private static Task WaitForNoticeAsync(TestHost host, string address) =>
        Waiting.UntilAsync(
            async () => (await host.Mail.ToAsync(address)).Any(IsNotice),
            $"no email \"{PasswordChangedNotice.Subject}\" arrived at {address}");
}
