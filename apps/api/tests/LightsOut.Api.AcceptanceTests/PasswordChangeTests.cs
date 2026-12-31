using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using Npgsql;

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
    [InlineData(TestHost.WebUrl, true)]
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
        var password = NewPassword();

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, password);

        await response.AssertNoContentAsync();
        foreach (var ended in new[] { other, session, lasting })
        {
            await AssertSessionAsync(host, ended.Pair, loggedIn: false);
        }

        var renewed = response.SessionCookie().CookiePair();
        await AssertSessionAsync(host, renewed, loggedIn: true);
        Assert.Equal(1, await CountAsync(host, "Sessions"));
        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", renewed);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        using var old = await LogInAsync(host, player.Email, player.Password);
        await old.AssertErrorAsync(401, "invalid_credentials");
        using var changed = await LogInAsync(host, player.Email, password);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
    }

    [Fact(DisplayName = "US2-AS1 the same password as the current one is accepted, with all that a change does")]
    public async Task US2AS1TheSamePasswordIsAccepted()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.LogInPlayerAsync(player);
        var session = await host.LogInPlayerAsync(player);

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, player.Password);

        await response.AssertNoContentAsync();
        await AssertSessionAsync(host, response.SessionCookie().CookiePair(), loggedIn: true);
        await AssertSessionAsync(host, session.Pair, loggedIn: false);
        await AssertSessionAsync(host, other.Pair, loggedIn: false);
        await WaitForNoticeAsync(host, player.Email);
        Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "passwordChanged");
        using var login = await LogInAsync(host, player.Email, player.Password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
    }

    [Fact(DisplayName = "US2-AS1 FR-005 an unused reset link stops working, and its page says that it was used")]
    public async Task US2AS1FR005AnUnusedResetLinkStopsWorking()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await RequestResetAsync(host, player.Email);
        var token = await WaitForResetTokenAsync(host, player.Email);
        Assert.Equal("valid", await StateOfAsync(host, token));
        var password = NewPassword();

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, password);

        await response.AssertNoContentAsync();
        Assert.Equal("used", await StateOfAsync(host, token));
        using var client = host.Connect();
        using var reset = await client.ResetPasswordAsync(token, NewPassword());
        await reset.AssertErrorAsync(400, "link_used");
        await AssertSessionAsync(host, response.SessionCookie().CookiePair(), loggedIn: true);
        using var login = await LogInAsync(host, player.Email, password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
    }

    [Fact(DisplayName = "US2-AS1 FR-002 the right current password clears the failed logins of the address")]
    public async Task US2AS1FR002TheRightPasswordClearsTheFailures()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await FailLogInAsync(host, player.Email, 4);
        var password = NewPassword();

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, password);

        await response.AssertNoContentAsync();
        Assert.Equal(0, await CountAsync(host, "LoginAttempts"));
        var renewed = new LoginSession(response.SessionCookie().CookiePair(), "");
        // Four more would be the eighth failure, if the first four still counted.
        await FailChangeAsync(host, renewed, 4);
        using var again = await host.ChangePasswordAsync(renewed.Pair, password, NewPassword());
        await again.AssertNoContentAsync();
    }

    // The notice

    [Fact(DisplayName = "US2-AS1 FR-005 one notice goes to the player, with the new wording, a link to reset the password and no password")]
    public async Task US2AS1FR005TheNotice()
    {
        await using var host = await services.StartHostAsync();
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

    [Fact(DisplayName = "US2-AS1 FR-014 the notice is sent when every email limit of the address is used up")]
    public async Task US2AS1FR014TheNoticeIsSentOverTheLimit()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string>
        {
            ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "2",
            ["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "1",
        });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        // The second sign-up email of the hour, and the one reset email.
        await SignUpAsync(host, SignUpDetails.New(player.Email));
        await host.Mail.WaitForAsync(player.Email, 2);
        await RequestResetAsync(host, player.Email);
        await host.Mail.WaitForAsync(player.Email, 3);

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        await response.AssertNoContentAsync();
        await WaitForNoticeAsync(host, player.Email);
    }

    [Fact(DisplayName = "US2-AS1 FR-014 the notice takes no place in the email limit of the address")]
    public async Task US2AS1FR014TheNoticeDoesNotCount()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "2" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());
        await response.AssertNoContentAsync();
        await WaitForNoticeAsync(host, player.Email);

        // The second of the 2 sign-up emails of this hour.
        await SignUpAsync(host, SignUpDetails.New(player.Email));

        await host.Mail.WaitForAsync(player.Email, 3);
    }

    [Fact(DisplayName = "US2-AS1 the change counts when the mail server fails at first, and the notice follows")]
    public async Task US2AS1TheNoticeIsTriedAgain()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var before = host.MailServer.Connections;
        var password = NewPassword();

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, password);

        await response.AssertNoContentAsync();
        await WaitForTriesAsync(host, before + 1);
        using var login = await LogInAsync(host, player.Email, password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        host.MailServer.Behaviour = MailServer.State.Working;
        await WaitForTriesAsync(host, before + 2);
        await WaitForNoticeAsync(host, player.Email);
        await host.DisposeAsync();
        Assert.Single(await host.Mail.ToAsync(player.Email), IsNotice);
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
        await WaitUntilAsync(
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

    [Fact(DisplayName = "US2-AS1 FR-005 the change counts when the notice can never be sent, and no log line has the address, name or a password")]
    public async Task US2AS1TheNoticeCanNeverBeSent()
    {
        var logs = new LogLines();
        await using var host = await services.StartHostAsync(
            services: all => all.AddSingleton<ILoggerProvider>(logs));
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var before = host.MailServer.Connections;
        var password = NewPassword();

        using var response = await host.ChangePasswordAsync(session.Pair, player.Password, password);

        await response.AssertNoContentAsync();
        // The first try and both retries, as for the other emails of 002.
        await WaitForTriesAsync(host, before + 3);
        host.MailServer.Behaviour = MailServer.State.Working;
        host.Clock.Advance(Window);
        // Emails are sent one at a time, so after this one the last try has ended.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());
        using var login = await LogInAsync(host, player.Email, password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), IsNotice);
        var lines = logs.Lines.ToArray();
        Assert.Contains(lines, line => line.Contains("was not sent", StringComparison.Ordinal));
        string[] secrets = [player.Email, player.DisplayName, player.Password, password];
        Assert.All(secrets, secret => Assert.DoesNotContain(
            lines, line => line.Contains(secret, StringComparison.OrdinalIgnoreCase)));
    }

    // Wrong current password and the lock

    [Fact(DisplayName = "US2-AS2 a wrong current password changes nothing, and one that could never be right is only wrong_password")]
    public async Task US2AS2AWrongPasswordChangesNothing()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var other = await host.LogInPlayerAsync(player);
        await RequestResetAsync(host, player.Email);
        var token = await WaitForResetTokenAsync(host, player.Email);
        var account = await AccountRowAsync(host, player);

        // Five of them, which start the lock. Each is still answered as a wrong password.
        foreach (var wrong in new[]
        {
            WrongPassword, "short", "pässwörd-with-other-letters", "a-tab\tin-the-password", new string('a', 128),
        })
        {
            using var response = await host.ChangePasswordAsync(session.Pair, wrong, NewPassword());
            await response.AssertErrorAsync(400, "wrong_password");
            Assert.False(response.Headers.Contains("Set-Cookie"), "a refused change touches the cookie");
        }

        Assert.Equal(account, await AccountRowAsync(host, player));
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
        var account = await AccountRowAsync(host, player);

        using var locked = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());
        Assert.InRange(await locked.AssertLockedAsync(), 1, 900);
        using var login = await LogInAsync(host, player.Email, player.Password);
        await login.AssertLockedAsync();
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
        Assert.Equal(account, await AccountRowAsync(host, player));

        host.Clock.Advance(LockTime);
        using var later = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        await later.AssertNoContentAsync();
    }

    [Theory(DisplayName = "US2-AS2 FR-002 wrong passwords at login, deletion and change count towards one lock")]
    [InlineData(5, 0, 0)]
    [InlineData(2, 1, 2)]
    public async Task US2AS2FR002FailuresCountTogether(int atLogin, int atDeletion, int atChange)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        await FailLogInAsync(host, player.Email, atLogin);
        for (var attempt = 0; attempt < atDeletion; attempt++)
        {
            using var response = await host.DeleteAccountAsync(session.Pair, WrongPassword);
            await response.AssertErrorAsync(400, "wrong_password");
        }

        await FailChangeAsync(host, session, atChange);

        // With 5 failures at login, a stranger may have caused them.
        using var change = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        await change.AssertLockedAsync();
        using var deletion = await host.DeleteAccountAsync(session.Pair, player.Password);
        await deletion.AssertLockedAsync();
        using var login = await LogInAsync(host, player.Email, player.Password);
        await login.AssertLockedAsync();
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
    }

    [Fact(DisplayName = "FR-002 a password reset ends the lock, and the password can then be changed")]
    public async Task FR002AResetEndsTheLock()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        await FailChangeAsync(host, await host.LogInPlayerAsync(player), 5);
        var reset = player with { Password = NewPassword() };
        await RequestResetAsync(host, player.Email);
        var token = await WaitForResetTokenAsync(host, player.Email);
        using var client = host.Connect();
        using var done = await client.ResetPasswordAsync(token, reset.Password);
        Assert.Equal(HttpStatusCode.NoContent, done.StatusCode);

        var session = await host.LogInPlayerAsync(reset);
        using var response = await host.ChangePasswordAsync(session.Pair, reset.Password, NewPassword());

        await response.AssertNoContentAsync();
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

        var account = await AccountRowAsync(host, player);

        using var refused = await busy.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        Assert.InRange(await refused.AssertTooManyRequestsAsync(), 1, 900);
        using var loginToo = await busy.LogInAsync(player.Email, player.Password);
        await loginToo.AssertTooManyRequestsAsync();
        Assert.Equal(account, await AccountRowAsync(host, player));
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
        var limit = Assert.Single(await host.LimitRecordsAsync(), one => one.IpAddress == Address);
        Assert.DoesNotContain(player.Password, limit.Text, StringComparison.Ordinal);
        using var elsewhere = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());
        await elsewhere.AssertNoContentAsync();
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
            using var response = await busy.ChangePasswordAsync(session.Pair, WrongPassword, NewPassword());
            await response.AssertErrorAsync(400, "wrong_password");
        }

        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var refused = await busy.ChangePasswordAsync(session.Pair, WrongPassword, NewPassword());
            await refused.AssertTooManyRequestsAsync();
        }

        using var right = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        await right.AssertNoContentAsync();
    }

    // The fields

    [Fact(DisplayName = "US2-AS3 a new password that breaks the rules, or a missing field, is refused at its field and changes nothing")]
    public async Task US2AS3AFieldThatBreaksTheRulesIsRefused()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var other = await host.LogInPlayerAsync(player);
        var account = await AccountRowAsync(host, player);
        var valid = NewPassword();
        const string Current = "currentPassword";
        const string New = "newPassword";
        // What is sent for each field, and the codes. A field that is null is left out.
        (string? CurrentPassword, string? NewPassword, (string, string)[] Errors)[] cases =
        [
            (null, valid, [(Current, "required")]),
            ("", valid, [(Current, "required")]),
            (new string('a', 129), valid, [(Current, "too_long")]),
            (player.Password, null, [(New, "required")]),
            (player.Password, "", [(New, "required")]),
            (player.Password, new string(' ', 12), [(New, "required")]),
            (player.Password, "   ", [(New, "required")]),
            (player.Password, "eleven-char", [(New, "too_short")]),
            (player.Password, new string('a', 129), [(New, "too_long")]),
            (player.Password, "pässwörd-with-other-letters", [(New, "invalid_characters")]),
            (player.Password, "a-tab\tin-the-password", [(New, "invalid_characters")]),
            (player.Password, "passwordpassword", [(New, "too_common")]),
            (player.Password, "PasswordPassword", [(New, "too_common")]),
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

        Assert.Equal(account, await AccountRowAsync(host, player));
        Assert.Equal(0, await CountAsync(host, "LoginAttempts"));
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
        await AssertSessionAsync(host, other.Pair, loggedIn: true);
        Assert.DoesNotContain(
            await host.SecurityRecordsAsync(), one => one.Type is "passwordChanged" or "loginFailed");
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), IsNotice);
    }

    [Fact(DisplayName = "US2-AS3 a new password at the limits of the rules is accepted and logs in as typed")]
    public async Task US2AS3ANewPasswordAtTheLimitsIsAccepted()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var cookie = (await host.LogInPlayerAsync(player)).Pair;
        var current = player.Password;

        // 12 characters, 128, and spaces and symbols, which are not trimmed.
        foreach (var chosen in new[] { "aaaabbbbcccc", new string('a', 128), " spaces around and @ # ~ " })
        {
            using var response = await host.ChangePasswordAsync(cookie, current, chosen);
            await response.AssertNoContentAsync();
            cookie = response.SessionCookie().CookiePair();
            current = chosen;
        }

        using var login = await LogInAsync(host, player.Email, current);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
    }

    [Fact(DisplayName = "FR-002 the fields are checked before the limit of the connection and the lock, and a wrong field takes no place")]
    public async Task FR002FieldsComeBeforeTheLimitAndTheLock()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_LOGINS"] = "5" });
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        using var busy = host.Connect();
        // More than the limit, none of which counts.
        for (var attempt = 0; attempt < 6; attempt++)
        {
            using var response = await busy.ChangePasswordAsync(session.Pair, player.Password, "eleven-char");
            await response.AssertFieldErrorsAsync(("newPassword", "too_short"));
        }

        await FailAsync(5);

        // Both the lock and the limit of this connection apply now. The limit comes first.
        using var field = await busy.ChangePasswordAsync(session.Pair, player.Password, "eleven-char");
        await field.AssertFieldErrorsAsync(("newPassword", "too_short"));
        using var limit = await busy.ChangePasswordAsync(session.Pair, player.Password, NewPassword());
        await limit.AssertTooManyRequestsAsync();
        // A locked address, from a connection under its limit.
        using var lockedField = await host.ChangePasswordAsync(session.Pair, player.Password, "eleven-char");
        await lockedField.AssertFieldErrorsAsync(("newPassword", "too_short"));
        using var locked = await host.ChangePasswordAsync(session.Pair, WrongPassword, NewPassword());
        await locked.AssertLockedAsync();

        async Task FailAsync(int times)
        {
            for (var attempt = 0; attempt < times; attempt++)
            {
                using var response = await busy.ChangePasswordAsync(session.Pair, WrongPassword, NewPassword());
                await response.AssertErrorAsync(400, "wrong_password");
            }
        }
    }

    [Fact(DisplayName = "FR-001 a body that is not JSON, as another website could send it, changes nothing")]
    public async Task FR001OnlyJsonChanges()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var account = await AccountRowAsync(host, player);
        var chosen = NewPassword();
        var json = JsonSerializer.Serialize(new { currentPassword = player.Password, newPassword = chosen });
        (string Type, string Body, int Status, string Code)[] cases =
        [
            ("application/x-www-form-urlencoded", $"currentPassword={player.Password}&newPassword={chosen}", 415, "unsupported_media_type"),
            ("text/plain", json, 415, "unsupported_media_type"),
            ("application/json", json[..^1], 400, "bad_request"),
            ("application/json", "", 400, "bad_request"),
        ];
        using var client = host.Connect();

        foreach (var (type, body, status, code) in cases)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post, new Uri(AccountRequests.PasswordChangesPath, UriKind.Relative))
            {
                Content = new StringContent(body, Encoding.UTF8, type),
            };
            request.Headers.Add("Cookie", session.Pair);
            using var response = await client.SendAsync(request, Cancel);
            await response.AssertErrorAsync(status, code);
        }

        Assert.Equal(account, await AccountRowAsync(host, player));
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
    }

    // Session and account

    [Fact(DisplayName = "SC-003 without a valid session a change is refused and changes nothing, also before the fields and the password")]
    public async Task SC003WithoutASessionNothingIsChanged()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var idle = await host.LogInPlayerAsync(player);
        var loggedOut = await host.LogInPlayerAsync(player);
        using var logOut = await host.SendWithCookieAsync(HttpMethod.Delete, "/api/v1/sessions/current", loggedOut.Pair);
        Assert.Equal(HttpStatusCode.NoContent, logOut.StatusCode);
        var account = await AccountRowAsync(host, player);
        // Longer than a session without "Stay logged in" lasts without activity.
        host.Clock.Advance(TimeSpan.FromHours(25));
        using var client = host.Connect();

        foreach (var cookie in new[] { null, $"session={Guid.NewGuid():N}", loggedOut.Pair, idle.Pair })
        {
            using var right = await client.ChangePasswordAsync(cookie, player.Password, NewPassword());
            await right.AssertErrorAsync(401, "not_logged_in");
            using var withoutFields = await client.PostWithCookieAsync(
                AccountRequests.PasswordChangesPath, cookie, new { });
            await withoutFields.AssertErrorAsync(401, "not_logged_in");
            using var wrong = await client.ChangePasswordAsync(cookie, WrongPassword, NewPassword());
            await wrong.AssertErrorAsync(401, "not_logged_in");
        }

        Assert.Equal(account, await AccountRowAsync(host, player));
        Assert.Equal(0, await CountAsync(host, "LoginAttempts"));
        Assert.DoesNotContain(
            await host.SecurityRecordsAsync(), one => one.Type is "passwordChanged" or "loginFailed");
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

        using var response = await host.ChangePasswordAsync(otherTab.Pair, player.Password, NewPassword());

        await response.AssertErrorAsync(401, "not_logged_in");
        Assert.Equal(0, await CountAsync(host, "Accounts"));
        Assert.Equal(0, await CountAsync(host, "LoginAttempts"));
    }

    [Fact(DisplayName = "SC-003 a change touches only the account of its session, whatever else the request names")]
    public async Task SC003OnlyTheOwnPasswordIsChanged()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var otherSession = await host.LogInPlayerAsync(other);
        var otherAccount = await AccountRowAsync(host, other);
        var otherId = await AccountIdAsync(host, other);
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
        Assert.Equal(otherAccount, await AccountRowAsync(host, other));
        await AssertSessionAsync(host, otherSession.Pair, loggedIn: true);
        using var login = await LogInAsync(host, other.Email, other.Password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(other.Email), IsNotice);
    }

    // A failure part way

    [Fact(DisplayName = "US2-AS1 a change that fails part way changes nothing and sends nothing")]
    public async Task US2AS1AFailedChangeChangesNothing()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var other = await host.LogInPlayerAsync(player);
        await RequestResetAsync(host, player.Email);
        var token = await WaitForResetTokenAsync(host, player.Email);
        var account = await AccountRowAsync(host, player);
        // The database refuses the record of the change, which is part of its one transaction.
        await ExecuteAsync(
            host,
            """
            CREATE FUNCTION refuse_change_record() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN RAISE EXCEPTION 'the test stops the change here'; END $$;
            CREATE TRIGGER refuse_change_record BEFORE INSERT ON "SecurityRecords"
            FOR EACH ROW WHEN (NEW."Type" = 'passwordChanged') EXECUTE FUNCTION refuse_change_record();
            """);

        using var failed = await host.ChangePasswordAsync(session.Pair, player.Password, NewPassword());

        await failed.AssertErrorAsync(500, "internal_error");
        Assert.False(failed.Headers.Contains("Set-Cookie"), "a failed change touches the cookie");
        Assert.Equal(account, await AccountRowAsync(host, player));
        await AssertSessionAsync(host, session.Pair, loggedIn: true);
        await AssertSessionAsync(host, other.Pair, loggedIn: true);
        Assert.Equal("valid", await StateOfAsync(host, token));
        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), IsNotice);
    }

    // Security records

    [Fact(DisplayName = "FR-010 a change is recorded with its time, address and account, without passwords or names")]
    public async Task FR010AChangeIsRecorded()
    {
        const string Address = "192.0.2.170";
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(player);
        var id = await AccountIdAsync(host, player);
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
        var id = await AccountIdAsync(host, player);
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

    private static async Task SignUpAsync(TestHost host, SignUpDetails details)
    {
        using var client = host.Connect();
        using var response = await client.SignUpAsync(details);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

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
            await response.AssertErrorAsync(401, "invalid_credentials");
        }
    }

    private static async Task FailChangeAsync(TestHost host, LoginSession session, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await host.ChangePasswordAsync(session.Pair, WrongPassword, NewPassword());
            await response.AssertErrorAsync(400, "wrong_password");
        }
    }

    private static async Task RequestResetAsync(TestHost host, string email)
    {
        using var client = host.Connect();
        using var response = await client.RequestPasswordResetEmailAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    private static async Task<string> StateOfAsync(TestHost host, string token)
    {
        using var client = host.Connect();
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/email-link-checks", UriKind.Relative), new { token, purpose = "resetPassword" }, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var check = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        return check.GetProperty("state").GetString()!;
    }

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
        WaitUntilAsync(
            async () => (await host.Mail.ToAsync(address)).Any(IsNotice),
            $"no email \"{PasswordChangedNotice.Subject}\" arrived at {address}");

    private static async Task<string> WaitForResetTokenAsync(TestHost host, string address)
    {
        var token = "";
        await WaitUntilAsync(
            async () =>
            {
                token = (await host.Mail.ToAsync(address))
                    .Where(one => one.Links.Any(link => link.AbsolutePath == AccountRequests.ResetPasswordPage))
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

    /// <summary>In the database of the host of one test, which no other test uses.</summary>
    private static async Task<long> CountAsync(TestHost host, string table) =>
        (long)(await ScalarAsync(host, $"""SELECT count(*) FROM "{table}" """))!;

    /// <summary>The whole row of the account, with the password hash, to see that nothing of it changes.</summary>
    private static async Task<string> AccountRowAsync(TestHost host, SignUpDetails player) =>
        (string)(await ScalarAsync(
            host, """SELECT row_to_json(a)::text FROM "Accounts" AS a WHERE "UserName" = @name""", player.DisplayName))!;

    private static async Task<Guid> AccountIdAsync(TestHost host, SignUpDetails player) =>
        (Guid)(await ScalarAsync(host, """SELECT "Id" FROM "Accounts" WHERE "UserName" = @name""", player.DisplayName))!;
}
