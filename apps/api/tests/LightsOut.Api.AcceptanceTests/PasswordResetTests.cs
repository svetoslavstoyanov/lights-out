using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// US3-AS1 to AS4: <c>requestPasswordResetEmail</c>, <c>resetPassword</c> and the reset links of
/// <c>checkEmailLink</c>, with the limits of FR-010 for reset requests.
///
/// The emails are told apart by their links, as contracts/web.md lists them, and not by their words.
/// </summary>
[Trait("Needs", "Docker")]
public class PasswordResetTests(TestServices services)
{
    private const string ResetPurpose = "resetPassword";
    private const string SignUpPage = "/sign-up";
    private const string ForgotPasswordPage = "/forgot-password";
    private const string LogInPage = "/log-in";
    private const string WrongPassword = "not-the-password-of-sign-up";

    private static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Asking for a reset

    [Fact(DisplayName = "US3-AS1 SC-004 a reset request gets the same whole answer for every address")]
    public async Task US3AS1SC004EveryAddressGetsTheSameAnswer()
    {
        await using var host = await services.StartHostAsync();
        var confirmed = await ConfirmedAsync(host);
        var unconfirmed = (await UnconfirmedAsync(host)).Details;
        var locked = await ConfirmedAsync(host);
        await FailLogInAsync(host, locked.Email, 5);
        using var stillLocked = await LogInAsync(host, locked.Email, locked.Password);
        Assert.Equal(HttpStatusCode.TooManyRequests, stillLocked.StatusCode);
        var unknown = TestData.NewEmail();

        // The fourth request of an address is over its limit of emails.
        var answers = new List<string>();
        for (var request = 0; request < 4; request++)
        {
            foreach (var address in new[] { unknown, confirmed.Email, unconfirmed.Email, locked.Email })
            {
                answers.Add(await RequestResetAsync(host, address));
            }
        }

        Assert.All(answers, answer => Assert.Equal(answers[0], answer));
        // A normal stop first sends what waits.
        await host.DisposeAsync();
        Assert.Empty(await host.Mail.ToAsync(unknown));
    }

    // The answer and its time must not tell the addresses apart (FR-011). Times over a network vary too
    // much for a test, so this one holds back every look at the accounts instead: an answer that waits
    // for one takes longer for some addresses than for others.
    [Fact(DisplayName = "FR-011 SC-004 the answer to a reset request does not wait for the account to be looked up")]
    public async Task FR011TheAnswerDoesNotWaitForTheAccount()
    {
        await using var host = await services.StartHostAsync();
        var confirmed = await ConfirmedAsync(host);
        var unconfirmed = (await UnconfirmedAsync(host)).Details;
        await using var database = await host.OpenDatabaseAsync();
        await using var held = await database.BeginTransactionAsync(Cancel);
        await using (var hold = new NpgsqlCommand("""LOCK TABLE "Accounts" IN ACCESS EXCLUSIVE MODE""", database, held))
        {
            await hold.ExecuteNonQueryAsync(Cancel);
        }

        foreach (var address in new[] { confirmed.Email, unconfirmed.Email, TestData.NewEmail() })
        {
            var request = RequestResetAsync(host, address);
            Assert.Same(request, await Task.WhenAny(request, Task.Delay(TimeSpan.FromSeconds(5), Cancel)));
            await request;
        }

        // The emails follow once the accounts can be read again.
        await held.RollbackAsync(Cancel);
        await host.Mail.WaitForAsync(confirmed.Email, 2);
        await host.Mail.WaitForAsync(unconfirmed.Email, 2);
    }

    [Fact(DisplayName = "US3-AS1 FR-013 a confirmed account gets one link to set a new password, and nothing changes yet")]
    public async Task US3AS1AConfirmedAccountGetsAResetLink()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var cookie = await StartSessionAsync(host, player);

        await RequestResetAsync(host, player.Email);

        var email = (await host.Mail.WaitForAsync(player.Email, 2))[0];
        var link = Assert.Single(email.Links);
        Assert.StartsWith($"{TestHost.WebUrl}{AccountRequests.ResetPasswordPage}?token=", link.AbsoluteUri, StringComparison.Ordinal);
        AssertFromTheProduct(email);
        Assert.Equal("valid", await StateOfAsync(host, email.TokenFor(AccountRequests.ResetPasswordPage)));
        await AssertLogsInAsync(host, player.Email, player.Password);
        await AssertSessionAsync(host, cookie, HttpStatusCode.OK);
    }

    [Fact(DisplayName = "US3-AS1 the address of a reset request may differ in upper and lower case and have spaces around it")]
    public async Task US3AS1TheAddressIgnoresCaseAndSpaces()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);

        await RequestResetAsync(host, $" {player.Email.ToUpperInvariant()} ");

        var email = (await host.Mail.WaitForAsync(player.Email, 2))[0];
        Assert.Equal("valid", await StateOfAsync(host, email.TokenFor(AccountRequests.ResetPasswordPage)));
    }

    [Theory(DisplayName = "US3-AS1 a reset request without a proper address is refused")]
    [InlineData("{}", "required")]
    [InlineData("""{"email":""}""", "required")]
    [InlineData("""{"email":"not-an-address"}""", "invalid_email")]
    [InlineData("""{"email":"{250}@test.example"}""", "too_long")]
    public async Task US3AS1ARequestWithoutAProperAddressIsRefused(string body, string code)
    {
        await using var host = await services.StartHostAsync();

        using var response = await SendJsonAsync(host, "/api/v1/password-reset-emails", Fill(body));

        await AssertFieldErrorAsync(response, "email", code);
    }

    // Setting a new password

    [Fact(DisplayName = "US3-AS2 a new password through the link replaces the old one")]
    public async Task US3AS2TheNewPasswordReplacesTheOldOne()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();

        using var response = await ResetAsync(host, token, password);

        await AssertResetAsync(response);
        using var old = await LogInAsync(host, player.Email, player.Password);
        await AssertErrorAsync(old, 401, "invalid_credentials");
        await AssertLogsInAsync(host, player.Email, password);
    }

    [Theory(DisplayName = "US3-AS2 FR-002 any password of 12 to 128 printable characters can be the new one")]
    [InlineData("aaaabbbbcccc")]
    [InlineData(" spaces around and @ # ~ ")]
    [InlineData("{128}")]
    public async Task US3AS2EveryAllowedPasswordIsAccepted(string password)
    {
        password = password.Replace("{128}", new string('k', 128), StringComparison.Ordinal);
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);

        using var response = await ResetAsync(host, token, password);

        await AssertResetAsync(response);
        await AssertLogsInAsync(host, player.Email, password);
    }

    [Fact(DisplayName = "US3-AS2 FR-013 a reset ends all sessions of the account and of no other")]
    public async Task US3AS2AllSessionsOfTheAccountEnd()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var other = await ConfirmedAsync(host);
        var first = await StartSessionAsync(host, player);
        var second = await StartSessionAsync(host, player, stayLoggedIn: true);
        var others = await StartSessionAsync(host, other);
        await AssertSessionAsync(host, first, HttpStatusCode.OK);
        await AssertSessionAsync(host, second, HttpStatusCode.OK);
        var token = await ResetTokenAsync(host, player.Email);

        using var response = await ResetAsync(host, token, NewPassword());

        await AssertResetAsync(response);
        await AssertSessionAsync(host, first, HttpStatusCode.Unauthorized);
        await AssertSessionAsync(host, second, HttpStatusCode.Unauthorized);
        await AssertSessionAsync(host, others, HttpStatusCode.OK);
        Assert.Equal(1, await CountAsync(host, "Sessions"));
    }

    [Fact(DisplayName = "US3-AS2 FR-013 no login with the old password at the moment of a reset keeps a session")]
    public async Task US3AS2ALoginAtTheSameMomentKeepsNoSession()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();

        var logins = Enumerable.Range(0, 4).Select(_ => LogInAsync(host, player.Email, player.Password)).ToArray();
        using var response = await ResetAsync(host, token, password);
        var answers = await Task.WhenAll(logins);

        await AssertResetAsync(response);
        foreach (var answer in answers)
        {
            using (answer)
            {
                if (answer.StatusCode == HttpStatusCode.NoContent)
                {
                    await AssertSessionAsync(host, CookieOf(answer), HttpStatusCode.Unauthorized);
                }
            }
        }

        Assert.Equal(0, await CountAsync(host, "Sessions"));
    }

    [Fact(DisplayName = "US3-AS2 FR-009 a reset ends the lock of the address")]
    public async Task US3AS2AResetEndsTheLock()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        await FailLogInAsync(host, player.Email, 5);
        using var locked = await LogInAsync(host, player.Email, player.Password);
        await AssertErrorAsync(locked, 429, "login_locked");
        // Password reset keeps working while the address is locked.
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();

        using var response = await ResetAsync(host, token, password);

        await AssertResetAsync(response);
        await AssertLogsInAsync(host, player.Email, password);
    }

    [Fact(DisplayName = "US3-AS2 FR-009 a reset forgets the failed logins before it")]
    public async Task US3AS2AResetForgetsTheFailedLogins()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        await FailLogInAsync(host, player.Email, 4);
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();
        using var response = await ResetAsync(host, token, password);
        await AssertResetAsync(response);

        await FailLogInAsync(host, player.Email, 4);

        await AssertLogsInAsync(host, player.Email, password);
    }

    [Theory(DisplayName = "US3-AS2 FR-002 a refused new password changes nothing and does not use up the link")]
    [InlineData("eleven-char", "too_short")]
    [InlineData("{129}", "too_long")]
    [InlineData("pässwörd-with-other-letters", "invalid_characters")]
    [InlineData("a-tab\tin-the-password", "invalid_characters")]
    [InlineData("passwordpassword", "too_common")]
    [InlineData("PasswordPassword", "too_common")]
    [InlineData("", "required")]
    [InlineData("            ", "required")]
    public async Task US3AS2ARefusedPasswordDoesNotUseUpTheLink(string refused, string code)
    {
        refused = refused.Replace("{129}", new string('k', 129), StringComparison.Ordinal);
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var cookie = await StartSessionAsync(host, player);
        var token = await ResetTokenAsync(host, player.Email);

        using var response = await ResetAsync(host, token, refused);

        await AssertFieldErrorAsync(response, "password", code);
        Assert.Equal("valid", await StateOfAsync(host, token));
        await AssertSessionAsync(host, cookie, HttpStatusCode.OK);
        await AssertLogsInAsync(host, player.Email, player.Password);
        var password = NewPassword();
        using var accepted = await ResetAsync(host, token, password);
        await AssertResetAsync(accepted);
        await AssertLogsInAsync(host, player.Email, password);
        // Only the reset that succeeded is followed by the notice.
        await host.DisposeAsync();
        Assert.Single(await host.Mail.ToAsync(player.Email), IsNotice);
    }

    [Theory(DisplayName = "US3-AS2 a reset with a missing or too long field is refused")]
    [InlineData("""{"password":"a-password-of-enough-length"}""", "token", "required")]
    [InlineData("""{"token":"","password":"a-password-of-enough-length"}""", "token", "required")]
    [InlineData("""{"token":"{101}","password":"a-password-of-enough-length"}""", "token", "too_long")]
    [InlineData("""{"token":"abc"}""", "password", "required")]
    public async Task US3AS2AResetWithAMissingFieldIsRefused(string body, string field, string code)
    {
        await using var host = await services.StartHostAsync();

        using var response = await SendJsonAsync(host, "/api/v1/password-resets", Fill(body));

        await AssertFieldErrorAsync(response, field, code);
    }

    [Fact(DisplayName = "US3-AS2 the new password is checked before the link")]
    public async Task US3AS2TheRulesOfThePasswordComeBeforeTheLink()
    {
        await using var host = await services.StartHostAsync();

        using var response = await ResetAsync(host, Guid.NewGuid().ToString("N"), "eleven-char");

        await AssertFieldErrorAsync(response, "password", "too_short");
    }

    // Links that do not work

    [Theory(DisplayName = "US3-AS2 FR-013 a reset link works only once")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US3AS2AUsedLinkSaysThatItIsUsed(bool afterItsTime)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();
        using var first = await ResetAsync(host, token, password);
        await AssertResetAsync(first);
        var cookie = await StartSessionAsync(host, player with { Password = password });
        if (afterItsTime)
        {
            host.Clock.Advance(LinkLifetime + TimeSpan.FromMinutes(1));
        }

        using var second = await ResetAsync(host, token, NewPassword());

        await AssertErrorAsync(second, 400, "link_used");
        Assert.Equal("used", await StateOfAsync(host, token));
        await AssertSessionAsync(host, cookie, HttpStatusCode.OK);
        await AssertLogsInAsync(host, player.Email, password);
    }

    [Fact(DisplayName = "US3-AS2 FR-013 of two resets with one link at the same moment only one succeeds")]
    public async Task US3AS2OfTwoResetsAtTheSameMomentOnlyOneSucceeds()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        string[] passwords = [NewPassword(), NewPassword()];

        var answers = await Task.WhenAll(passwords.Select(password => ResetAsync(host, token, password)));

        using var first = answers[0];
        using var second = answers[1];
        var winner = first.StatusCode == HttpStatusCode.NoContent ? 0 : 1;
        await AssertResetAsync(answers[winner]);
        await AssertErrorAsync(answers[1 - winner], 400, "link_used");
        await AssertLogsInAsync(host, player.Email, passwords[winner]);
        using var loser = await LogInAsync(host, player.Email, passwords[1 - winner]);
        await AssertErrorAsync(loser, 401, "invalid_credentials");
    }

    [Theory(DisplayName = "US3-AS2 FR-013 a reset link that a newer one replaced says so, and only the newest works")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US3AS2OnlyTheNewestLinkWorks(bool afterItsTime)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var older = await ResetTokenAsync(host, player.Email);
        var newest = await ResetTokenAsync(host, player.Email, older);
        await WaitForStateAsync(host, older, "replaced");
        Assert.Equal("valid", await StateOfAsync(host, newest));
        if (afterItsTime)
        {
            host.Clock.Advance(LinkLifetime + TimeSpan.FromMinutes(1));
        }

        using var old = await ResetAsync(host, older, NewPassword());

        await AssertErrorAsync(old, 400, "link_replaced");
        Assert.Equal("replaced", await StateOfAsync(host, older));
        await AssertLogsInAsync(host, player.Email, player.Password);
        if (!afterItsTime)
        {
            using var response = await ResetAsync(host, newest, NewPassword());
            await AssertResetAsync(response);
        }
    }

    [Fact(DisplayName = "US3-AS2 FR-013 a reset link that was on its way during a reset does not work after it")]
    public async Task US3AS2ALinkOnItsWayDoesNotWorkAfterAReset()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        // The mail server accepts the connection and says nothing, for the 10 seconds that a try may take.
        host.MailServer.Behaviour = MailServer.State.Silent;
        var before = host.MailServer.Connections;
        await RequestResetAsync(host, player.Email);
        await host.MailServer.WaitForConnectionAsync(before + 1);
        host.MailServer.Behaviour = MailServer.State.Working;
        Assert.Equal(2, await CountOpenLinksAsync(host, player));

        using var response = await ResetAsync(host, token, NewPassword());

        await AssertResetAsync(response);
        Assert.Equal(0, await CountOpenLinksAsync(host, player));
    }

    [Fact(DisplayName = "US3-AS2 FR-013 a reset link works until 1 hour has passed")]
    public async Task US3AS2ALinkWorksForAnHour()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        host.Clock.Advance(LinkLifetime - TimeSpan.FromMinutes(1));
        Assert.Equal("valid", await StateOfAsync(host, token));

        using var response = await ResetAsync(host, token, NewPassword());

        await AssertResetAsync(response);
    }

    [Fact(DisplayName = "US3-AS2 FR-013 a reset link expires after 1 hour")]
    public async Task US3AS2ALinkExpiresAfterAnHour()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var cookie = await StartSessionAsync(host, player);
        var token = await ResetTokenAsync(host, player.Email);
        host.Clock.Advance(LinkLifetime + TimeSpan.FromSeconds(1));
        Assert.Equal("expired", await StateOfAsync(host, token));

        using var response = await ResetAsync(host, token, NewPassword());

        await AssertErrorAsync(response, 400, "link_expired");
        await AssertSessionAsync(host, cookie, HttpStatusCode.OK);
        await AssertLogsInAsync(host, player.Email, player.Password);
    }

    [Theory(DisplayName = "US3-AS2 an unknown reset link says so")]
    [InlineData("made-up")]
    [InlineData("changed")]
    [InlineData("shortened")]
    public async Task US3AS2AnUnknownLinkSaysSo(string kind)
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        var other = kind switch
        {
            "changed" => (token[0] == 'A' ? "B" : "A") + token[1..],
            "shortened" => token[..^4],
            _ => Guid.NewGuid().ToString("N"),
        };
        Assert.Equal("unknown", await StateOfAsync(host, other));

        using var response = await ResetAsync(host, other, NewPassword());

        await AssertErrorAsync(response, 400, "link_unknown");
        await AssertLogsInAsync(host, player.Email, player.Password);
    }

    [Fact(DisplayName = "US3-AS2 a reset link and a confirmation link cannot be used for each other")]
    public async Task US3AS2ALinkWorksOnlyForItsOwnPurpose()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var reset = await ResetTokenAsync(host, player.Email);
        var unconfirmed = await UnconfirmedAsync(host);

        Assert.Equal("unknown", await StateOfAsync(host, reset, "confirmEmail"));
        Assert.Equal("unknown", await StateOfAsync(host, unconfirmed.Token));
        using var client = host.Connect();
        using var confirmation = await client.ConfirmEmailAsync(reset, player.Password);
        await AssertErrorAsync(confirmation, 400, "link_unknown");
        using var response = await ResetAsync(host, unconfirmed.Token, NewPassword());
        await AssertErrorAsync(response, 400, "link_unknown");
        Assert.Equal("valid", await StateOfAsync(host, reset));
        Assert.Equal("valid", await StateOfAsync(host, unconfirmed.Token, "confirmEmail"));
    }

    [Fact(DisplayName = "US3-AS2 opening a reset link, also many times, does not use it")]
    public async Task US3AS2CheckingALinkDoesNotUseIt()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);

        // As often as an email program may open it.
        for (var check = 0; check < 8; check++)
        {
            Assert.Equal("valid", await StateOfAsync(host, token));
        }

        await AssertLogsInAsync(host, player.Email, player.Password);
        using var response = await ResetAsync(host, token, NewPassword());
        await AssertResetAsync(response);
    }

    [Fact(DisplayName = "US3-AS2 a sign-up with the address of a confirmed account does not replace its reset link")]
    public async Task US3AS2ASignUpOfSomeoneElseKeepsTheLink()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        using var client = host.Connect();
        using var signUp = await client.SignUpAsync(SignUpDetails.New(player.Email));
        Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
        await host.Mail.WaitForAsync(player.Email, 3);

        using var response = await ResetAsync(host, token, NewPassword());

        await AssertResetAsync(response);
    }

    // Emails that cannot be sent

    [Fact(DisplayName = "US3-AS2 an older reset link keeps working when the newer email cannot be sent")]
    public async Task US3AS2AnOlderLinkKeepsWorkingWhenTheNewerEmailCannotBeSent()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        var links = await CountAsync(host, "EmailLinks");
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var before = host.MailServer.Connections;
        await RequestResetAsync(host, player.Email);

        // The first try and both retries.
        await WaitForTriesAsync(host, before + 3);
        host.MailServer.Behaviour = MailServer.State.Working;
        // Emails are sent one at a time, so after this one the last try has ended.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());

        Assert.Equal("valid", await StateOfAsync(host, token));
        // The links of the failed tries are gone. The one more is that of the sign-up.
        Assert.Equal(links + 1, await CountAsync(host, "EmailLinks"));
        using var response = await ResetAsync(host, token, NewPassword());
        await AssertResetAsync(response);
    }

    [Fact(DisplayName = "US3-AS2 FR-010 a later try of a reset email takes no second place in the limit of the address")]
    public async Task US3AS2ALaterTryHasTheLinkThatWorks()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "1" });
        var player = await ConfirmedAsync(host);
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var before = host.MailServer.Connections;
        await RequestResetAsync(host, player.Email);
        await WaitForTriesAsync(host, before + 1);

        host.MailServer.Behaviour = MailServer.State.Working;
        await WaitForTriesAsync(host, before + 2);

        var token = await WaitForResetTokenAsync(host, player.Email);
        using var response = await ResetAsync(host, token, NewPassword());
        await AssertResetAsync(response);
    }

    // The notice

    [Fact(DisplayName = "US3-AS3 after a reset the player is told by email that the password changed")]
    public async Task US3AS3TheNoticeFollowsAReset()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();

        using var response = await ResetAsync(host, token, password);

        await AssertResetAsync(response);
        var notice = await WaitForNoticesAsync(host, player.Email, 1);
        Assert.Equal($"{TestHost.WebUrl}{ForgotPasswordPage}", Assert.Single(notice.Links).AbsoluteUri);
        AssertFromTheProduct(notice);
        Assert.DoesNotContain(password, notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(token, notice.Text, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "US3-AS3 a reset with a link that does not work sends no notice")]
    public async Task US3AS3NoNoticeWithoutAReset()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        host.Clock.Advance(LinkLifetime + TimeSpan.FromMinutes(1));

        using var expired = await ResetAsync(host, token, NewPassword());
        await AssertErrorAsync(expired, 400, "link_expired");

        await host.DisposeAsync();
        Assert.DoesNotContain(await host.Mail.ToAsync(player.Email), IsNotice);
    }

    [Fact(DisplayName = "US3-AS3 FR-010 the notice is sent also when every limit of the address is reached")]
    public async Task US3AS3TheNoticeIsSentOverEveryLimit()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        // The sign-ups of the address are used up: that of the account and two more.
        await SignUpAgainAsync(host, player.Email, 2);
        await host.Mail.WaitForAsync(player.Email, 3);
        // And its reset emails.
        var first = await ResetTokenAsync(host, player.Email);
        var second = await ResetTokenAsync(host, player.Email, first);
        var third = await ResetTokenAsync(host, player.Email, first, second);

        using var response = await ResetAsync(host, third, NewPassword());

        await AssertResetAsync(response);
        await WaitForNoticesAsync(host, player.Email, 1);
    }

    [Fact(DisplayName = "US3-AS3 FR-010 the notice is sent after every reset and does not count towards a limit")]
    public async Task US3AS3TheNoticeDoesNotCount()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var known = new List<string>();

        for (var reset = 1; reset <= 3; reset++)
        {
            var token = await ResetTokenAsync(host, player.Email, [.. known]);
            known.Add(token);
            using var response = await ResetAsync(host, token, NewPassword());
            await AssertResetAsync(response);
            await WaitForNoticesAsync(host, player.Email, reset);
        }
    }

    // Unconfirmed accounts

    [Fact(DisplayName = "US3-AS4 FR-013 an unconfirmed account gets an email that leads to sign-up, and does not change")]
    public async Task US3AS4AnUnconfirmedAccountIsToldToFinishSigningUp()
    {
        await using var host = await services.StartHostAsync();
        var player = await UnconfirmedAsync(host);
        var account = await AccountRowAsync(host, player.Details);
        var links = await CountAsync(host, "EmailLinks");

        await RequestResetAsync(host, player.Details.Email);

        var email = (await host.Mail.WaitForAsync(player.Details.Email, 2))[0];
        Assert.Equal($"{TestHost.WebUrl}{SignUpPage}", Assert.Single(email.Links).AbsoluteUri);
        AssertFromTheProduct(email);
        Assert.Equal("valid", await StateOfAsync(host, player.Token, "confirmEmail"));
        Assert.Equal(links, await CountAsync(host, "EmailLinks"));
        Assert.Equal(account, await AccountRowAsync(host, player.Details));
        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(player.Token, player.Details.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        await AssertLogsInAsync(host, player.Details.Email, player.Details.Password);
    }

    // Limits of emails to one address

    [Theory(DisplayName = "FR-010 one address gets 3 emails per hour after reset requests, and the newest link keeps working")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FR010OneAddressGetsAtMost3ResetEmails(bool confirmed)
    {
        await using var host = await services.StartHostAsync();
        var player = confirmed ? await ConfirmedAsync(host) : (await UnconfirmedAsync(host)).Details;
        var newest = "";
        for (var request = 1; request <= 3; request++)
        {
            await RequestResetAsync(host, player.Email);
            var emails = await host.Mail.WaitForAsync(player.Email, 1 + request);
            if (confirmed)
            {
                newest = emails[0].TokenFor(AccountRequests.ResetPasswordPage);
            }
        }

        await RequestResetAsync(host, player.Email.ToUpperInvariant());
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());

        Assert.Equal(4, (await host.Mail.ToAsync(player.Email)).Count);
        if (confirmed)
        {
            Assert.Equal("valid", await StateOfAsync(host, newest));
        }

        // After an hour, emails are sent again.
        host.Clock.Advance(Window + TimeSpan.FromMinutes(1));
        await RequestResetAsync(host, player.Email);
        await host.Mail.WaitForAsync(player.Email, 5);
    }

    [Fact(DisplayName = "FR-010 the limit of reset emails to one address can be changed")]
    public async Task FR010TheLimitOfResetEmailsCanBeChanged()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "1" });
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);

        await RequestResetAsync(host, player.Email);

        await host.DisposeAsync();
        var emails = await host.Mail.ToAsync(player.Email);
        Assert.Equal(2, emails.Count);
        Assert.Equal(token, emails[0].TokenFor(AccountRequests.ResetPasswordPage));
    }

    [Theory(DisplayName = "FR-010 sign-ups and requests for a new link never use up the reset emails of an address")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FR010OtherEmailsDoNotUseUpResetEmails(bool confirmed)
    {
        await using var host = await services.StartHostAsync();
        var player = confirmed ? await ConfirmedAsync(host) : (await UnconfirmedAsync(host)).Details;
        // More sign-ups and new links than the limits of an address allow.
        await SignUpAgainAsync(host, player.Email, 4);
        for (var request = 0; request < 4; request++)
        {
            using var client = host.Connect();
            using var response = await client.RequestConfirmationEmailAsync(player.Email);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }

        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());
        var before = (await host.Mail.ToAsync(player.Email)).Count;

        for (var request = 1; request <= 3; request++)
        {
            await RequestResetAsync(host, player.Email);
            var newest = (await host.Mail.WaitForAsync(player.Email, before + request))[0];
            Assert.Equal(
                confirmed ? AccountRequests.ResetPasswordPage : SignUpPage,
                Assert.Single(newest.Links).AbsolutePath);
        }
    }

    [Fact(DisplayName = "FR-010 reset requests never use up the sign-ups or the new links of an address")]
    public async Task FR010ResetEmailsDoNotUseUpOtherEmails()
    {
        await using var host = await services.StartHostAsync();
        var player = await UnconfirmedAsync(host);
        for (var request = 1; request <= 3; request++)
        {
            await RequestResetAsync(host, player.Details.Email);
            await host.Mail.WaitForAsync(player.Details.Email, 1 + request);
        }

        for (var request = 1; request <= 3; request++)
        {
            using var client = host.Connect();
            using var response = await client.RequestConfirmationEmailAsync(player.Details.Email);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            await host.Mail.WaitForAsync(player.Details.Email, 4 + request);
        }

        // The second and third sign-up of this address.
        await SignUpAgainAsync(host, player.Details.Email, 2);
        await host.Mail.WaitForAsync(player.Details.Email, 9);
    }

    [Fact(DisplayName = "FR-010 reset requests for an address without an account do not use up its limit")]
    public async Task FR010RequestsForAnUnknownAddressDoNotCount()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        for (var request = 0; request < 5; request++)
        {
            await RequestResetAsync(host, details.Email);
        }

        // Emails wait in one line, so after this one those requests have been dealt with.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());

        await host.SignUpAndWaitForEmailAsync(details);
        for (var request = 1; request <= 3; request++)
        {
            await RequestResetAsync(host, details.Email);
            await host.Mail.WaitForAsync(details.Email, 1 + request);
        }
    }

    // Limits for one connection

    [Theory(DisplayName = "FR-010 one connection may ask for 10 emails per hour, reset and confirmation emails together")]
    [InlineData(null, 10)]
    [InlineData("2", 2)]
    public async Task FR010OneConnectionHasOneLimitForEmailRequests(string? setting, int allowed)
    {
        await using var host = await services.StartHostAsync(
            setting is null ? null : new Dictionary<string, string> { ["LIMIT_EMAIL_REQUESTS"] = setting });
        var player = await ConfirmedAsync(host);
        using var client = host.Connect();
        for (var request = 0; request < allowed; request++)
        {
            using var response = request % 2 == 0
                ? await client.RequestPasswordResetEmailAsync(TestData.NewEmail())
                : await client.RequestConfirmationEmailAsync(TestData.NewEmail());
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }

        using var refused = await client.RequestPasswordResetEmailAsync(player.Email);

        Assert.InRange(await refused.AssertTooManyRequestsAsync(), 1, 3600);
        using var confirmation = await client.RequestConfirmationEmailAsync(TestData.NewEmail());
        await confirmation.AssertTooManyRequestsAsync();
        // Another connection is not affected, and the refused request sends no email.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());
        Assert.Single(await host.Mail.ToAsync(player.Email));
        await RequestResetAsync(host, player.Email);
        await host.Mail.WaitForAsync(player.Email, 2);
    }

    // Security records

    [Fact(DisplayName = "FR-020 a password reset is recorded with its time, address and account, without secrets")]
    public async Task FR020AResetIsRecorded()
    {
        await using var host = await services.StartHostAsync();
        var player = await ConfirmedAsync(host);
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        using var client = host.Connect("192.0.2.130");

        using var response = await client.ResetPasswordAsync(token, password);
        await AssertResetAsync(response);
        using var again = await client.ResetPasswordAsync(token, NewPassword());
        await AssertErrorAsync(again, 400, "link_used");

        var records = await host.SecurityRecordsAsync();
        var record = Assert.Single(records, one => one.Type == "passwordReset");
        Assert.Equal("192.0.2.130", record.IpAddress);
        Assert.Equal(await AccountIdAsync(host, player), record.AccountId);
        Assert.InRange(record.At, before, host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1));
        var text = string.Join('\n', records.Select(one => one.Text));
        foreach (var secret in new[] { password, token, player.Email })
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(DisplayName = "FR-020 the limit of reset emails to one address is recorded once in its window")]
    public async Task FR020TheLimitOfResetEmailsIsRecordedOnce()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "1" });
        var player = await ConfirmedAsync(host);
        await ResetTokenAsync(host, player.Email);
        Assert.Empty(await host.LimitRecordsAsync());

        await RequestResetAsync(host, player.Email, "192.0.2.131");
        await host.WaitForSecurityRecordsAsync(all => all.Any(one => one.Type == "limitReached"));
        await RequestResetAsync(host, player.Email, "192.0.2.132");
        await host.DisposeAsync();

        var record = Assert.Single(await host.LimitRecordsAsync());
        Assert.Equal("192.0.2.131", record.IpAddress);
        Assert.Equal(await AccountIdAsync(host, player), record.AccountId);
    }

    // Accounts

    private static async Task<(SignUpDetails Details, string Token)> UnconfirmedAsync(TestHost host)
    {
        var details = SignUpDetails.New();
        var email = await host.SignUpAndWaitForEmailAsync(details);
        return (details, email.TokenFor(AccountRequests.ConfirmEmailPage));
    }

    /// <summary>A player with a confirmed account, who has got one email.</summary>
    private static async Task<SignUpDetails> ConfirmedAsync(TestHost host)
    {
        var (details, token) = await UnconfirmedAsync(host);
        using var client = host.Connect();
        using var response = await client.ConfirmEmailAsync(token, details.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return details;
    }

    private static async Task SignUpAgainAsync(TestHost host, string email, int times)
    {
        for (var signUp = 0; signUp < times; signUp++)
        {
            using var client = host.Connect();
            using var response = await client.SignUpAsync(SignUpDetails.New(email));
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }
    }

    private static string NewPassword() => $"new-{Guid.NewGuid():N}";

    // Reset requests and emails

    /// <summary>
    /// Asks for a reset, from a new connection unless one is named, expects the usual answer and
    /// returns all of it.
    /// </summary>
    private static async Task<string> RequestResetAsync(TestHost host, string email, string? connection = null)
    {
        using var client = host.Connect(connection);
        using var response = await client.RequestPasswordResetEmailAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        AssertNoStore(response);
        return await response.WholeAnswerAsync();
    }

    /// <summary>Asks for a reset and returns the token of the email that follows, which is none of the known ones.</summary>
    private static async Task<string> ResetTokenAsync(TestHost host, string email, params string[] known)
    {
        await RequestResetAsync(host, email);
        return await WaitForResetTokenAsync(host, email, known);
    }

    private static async Task<string> WaitForResetTokenAsync(TestHost host, string email, params string[] known)
    {
        var token = "";
        await WaitUntilAsync(
            async () =>
            {
                token = (await host.Mail.ToAsync(email))
                    .Where(one => one.Links.Any(link => link.AbsolutePath == AccountRequests.ResetPasswordPage))
                    .Select(one => one.TokenFor(AccountRequests.ResetPasswordPage))
                    .FirstOrDefault(one => !known.Contains(one)) ?? "";
                return token.Length > 0;
            },
            $"no new reset link arrived at {email}");
        return token;
    }

    /// <summary>
    /// The notice of a changed password links to /forgot-password. "You already have an account"
    /// does too, but it also links to /log-in.
    /// </summary>
    private static bool IsNotice(Support.Email email) =>
        email.Links.Any(link => link.AbsolutePath == ForgotPasswordPage)
        && !email.Links.Any(link => link.AbsolutePath == LogInPage);

    /// <summary>Waits for this many notices and returns the newest.</summary>
    private static async Task<Support.Email> WaitForNoticesAsync(TestHost host, string email, int count)
    {
        IReadOnlyList<Support.Email> notices = [];
        await WaitUntilAsync(
            async () =>
            {
                notices = [.. (await host.Mail.ToAsync(email)).Where(IsNotice)];
                return notices.Count >= count;
            },
            $"fewer than {count} notices arrived at {email}");
        Assert.Equal(count, notices.Count);
        return notices[0];
    }

    /// <summary>FR-018 and contracts/web.md: the sender and what every email shows.</summary>
    private static void AssertFromTheProduct(Support.Email email)
    {
        Assert.Equal(TestHost.ProductName, email.FromName);
        Assert.Equal(TestHost.SupportEmail, email.FromAddress);
        Assert.False(string.IsNullOrWhiteSpace(email.Subject), "the email has no subject");
        Assert.Contains(TestHost.ProductName, email.Text, StringComparison.Ordinal);
        Assert.Contains(TestHost.ProductDomain, email.Text, StringComparison.Ordinal);
        Assert.Contains(TestHost.SupportEmail, email.Text, StringComparison.Ordinal);
        // Every placeholder of the text got its value.
        Assert.DoesNotContain("{", email.Text, StringComparison.Ordinal);
    }

    // Requests

    /// <summary>Every reset comes from a new connection.</summary>
    private static async Task<HttpResponseMessage> ResetAsync(TestHost host, string token, string password)
    {
        using var client = host.Connect();
        return await client.ResetPasswordAsync(token, password);
    }

    private static async Task<HttpResponseMessage> LogInAsync(
        TestHost host, string email, string password, bool stayLoggedIn = false)
    {
        using var client = host.Connect();
        return await client.PostAsJsonAsync(
            new Uri("/api/v1/sessions", UriKind.Relative), new { email, password, stayLoggedIn }, Cancel);
    }

    private static async Task AssertLogsInAsync(TestHost host, string email, string password)
    {
        using var response = await LogInAsync(host, email, password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task FailLogInAsync(TestHost host, string email, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await LogInAsync(host, email, WrongPassword);
            await AssertErrorAsync(response, 401, "invalid_credentials");
        }
    }

    /// <summary>The cookie of a new session, as a browser sends it back.</summary>
    private static async Task<string> StartSessionAsync(TestHost host, SignUpDetails player, bool stayLoggedIn = false)
    {
        using var response = await LogInAsync(host, player.Email, player.Password, stayLoggedIn);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return CookieOf(response);
    }

    private static string CookieOf(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies), "the answer sets no cookie");
        return Assert.Single(cookies).Split(';')[0];
    }

    private static async Task AssertSessionAsync(TestHost host, string cookie, HttpStatusCode expected)
    {
        using var client = host.Connect();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/account", UriKind.Relative));
        request.Headers.Add("Cookie", cookie);
        using var response = await client.SendAsync(request, Cancel);
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task<string> StateOfAsync(TestHost host, string token, string purpose = ResetPurpose)
    {
        using var client = host.Connect();
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/email-link-checks", UriKind.Relative), new { token, purpose }, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var check = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        return check.GetProperty("state").GetString()!;
    }

    private static string Fill(string body) =>
        body.Replace("{101}", new string('a', 101), StringComparison.Ordinal)
            .Replace("{250}", new string('a', 250), StringComparison.Ordinal);

    private static async Task<HttpResponseMessage> SendJsonAsync(TestHost host, string path, string body)
    {
        using var client = host.Connect();
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        return await client.PostAsync(new Uri(path, UriKind.Relative), content, Cancel);
    }

    // Waiting

    // The API marks older links after the mail server has accepted the newer email.
    private static Task WaitForStateAsync(TestHost host, string token, string state) =>
        WaitUntilAsync(async () => await StateOfAsync(host, token) == state, $"the link did not become {state}");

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

    // What no endpoint shows. data-model.md names the tables and columns.

    /// <summary>The whole row of the account, to see that nothing of it changes.</summary>
    private static async Task<string> AccountRowAsync(TestHost host, SignUpDetails details)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(
            """SELECT row_to_json(a)::text FROM "Accounts" AS a WHERE "UserName" = @name""", database);
        query.Parameters.AddWithValue("name", details.DisplayName);
        return (string)(await query.ExecuteScalarAsync(Cancel))!;
    }

    private static async Task<Guid> AccountIdAsync(TestHost host, SignUpDetails details)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(
            """SELECT "Id" FROM "Accounts" WHERE "UserName" = @name""", database);
        query.Parameters.AddWithValue("name", details.DisplayName);
        return (Guid)(await query.ExecuteScalarAsync(Cancel))!;
    }

    /// <summary>The links of the account that are neither used nor replaced.</summary>
    private static async Task<long> CountOpenLinksAsync(TestHost host, SignUpDetails details)
    {
        var id = await AccountIdAsync(host, details);
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(
            """
            SELECT count(*) FROM "EmailLinks"
            WHERE "AccountId" = @id AND "UsedAt" IS NULL AND "ReplacedAt" IS NULL
            """, database);
        query.Parameters.AddWithValue("id", id);
        return (long)(await query.ExecuteScalarAsync(Cancel))!;
    }

    private static async Task<long> CountAsync(TestHost host, string table)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand($"""SELECT count(*) FROM "{table}" """, database);
        return (long)(await query.ExecuteScalarAsync(Cancel))!;
    }

    // Answers

    private static void AssertNoStore(HttpResponseMessage response) =>
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");

    private static async Task AssertResetAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertNoStore(response);
        Assert.False(response.Headers.Contains("Set-Cookie"), "a reset logs nobody in");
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

    private static async Task AssertFieldErrorAsync(HttpResponseMessage response, string field, string code)
    {
        var error = await ReadErrorAsync(response, 400);
        Assert.Equal("validation_failed", error.GetProperty("code").GetString());
        var codes = error.GetProperty("errors").GetProperty(field).EnumerateArray().Select(one => one.GetString());
        Assert.Contains(code, codes);
    }
}
