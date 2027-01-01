using System.Net;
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

    private static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Asking for a reset

    [Fact(DisplayName = "US3-AS1 SC-004 a reset request gets the same whole answer for every address")]
    public async Task US3AS1SC004EveryAddressGetsTheSameAnswer()
    {
        await using var host = await services.StartHostAsync();
        var confirmed = await host.ConfirmedPlayerAsync();
        var unconfirmed = (await UnconfirmedAsync(host)).Details;
        var locked = await host.ConfirmedPlayerAsync();
        await host.FailLogInsAsync(locked.Email, 5);
        using var stillLocked = await host.LogInAsync(locked.Email, locked.Password);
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
        var confirmed = await host.ConfirmedPlayerAsync();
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
        var player = await host.ConfirmedPlayerAsync();
        var cookie = (await host.LogInPlayerAsync(player)).Pair;

        await RequestResetAsync(host, $" {player.Email.ToUpperInvariant()} ");

        var email = (await host.Mail.WaitForAsync(player.Email, 2))[0];
        var link = Assert.Single(email.Links);
        Assert.StartsWith($"{TestHost.WebUrl}{AccountRequests.ResetPasswordPage}?token=", link.AbsoluteUri, StringComparison.Ordinal);
        AssertFromTheProduct(email);
        Assert.Equal("valid", await StateOfAsync(host, email.TokenFor(AccountRequests.ResetPasswordPage)));
        await host.AssertLogsInAsync(player.Email, player.Password);
        await AssertSessionAsync(host, cookie, HttpStatusCode.OK);
    }

    // Setting a new password

    [Fact(DisplayName = "US3-AS2 FR-013 a reset sets the new password and ends all sessions of the account and of no other")]
    public async Task US3AS2AllSessionsOfTheAccountEnd()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.ConfirmedPlayerAsync();
        var first = (await host.LogInPlayerAsync(player)).Pair;
        var second = (await host.LogInPlayerAsync(player, stayLoggedIn: true)).Pair;
        var others = (await host.LogInPlayerAsync(other)).Pair;
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();

        using var response = await ResetAsync(host, token, password);

        await AssertResetAsync(response);
        await AssertSessionAsync(host, first, HttpStatusCode.Unauthorized);
        await AssertSessionAsync(host, second, HttpStatusCode.Unauthorized);
        await AssertSessionAsync(host, others, HttpStatusCode.OK);
        Assert.Equal(1, await host.CountRowsAsync("Sessions"));
        using var old = await host.LogInAsync(player.Email, player.Password);
        await old.AssertErrorAsync(401, "invalid_credentials");
        await host.AssertLogsInAsync(player.Email, password);
    }

    [Fact(DisplayName = "US3-AS2 FR-009 a reset ends the lock of the address")]
    public async Task US3AS2AResetEndsTheLock()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        await host.FailLogInsAsync(player.Email, 5);
        using var locked = await host.LogInAsync(player.Email, player.Password);
        await locked.AssertErrorAsync(429, "login_locked");
        // Password reset keeps working while the address is locked.
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();

        using var response = await ResetAsync(host, token, password);

        await AssertResetAsync(response);
        // The failed logins are forgotten.
        Assert.Equal(0, await host.CountRowsAsync("LoginAttempts"));
        await host.AssertLogsInAsync(player.Email, password);
    }

    [Theory(DisplayName = "US3-AS2 FR-002 a refused new password changes nothing and does not use up the link")]
    [InlineData("eleven-char", "too_short")]
    [InlineData("{129}", "too_long")]
    [InlineData("pässwörd-with-other-letters", "invalid_characters")]
    [InlineData("passwordpassword", "too_common")]
    [InlineData("", "required")]
    public async Task US3AS2ARefusedPasswordDoesNotUseUpTheLink(string refused, string code)
    {
        refused = refused.Replace("{129}", new string('k', 129), StringComparison.Ordinal);
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var cookie = (await host.LogInPlayerAsync(player)).Pair;
        var token = await ResetTokenAsync(host, player.Email);

        using var response = await ResetAsync(host, token, refused);

        await response.AssertFieldErrorsAsync(("password", code));
        Assert.Equal("valid", await StateOfAsync(host, token));
        await AssertSessionAsync(host, cookie, HttpStatusCode.OK);
        await host.AssertLogsInAsync(player.Email, player.Password);
        var password = NewPassword();
        using var accepted = await ResetAsync(host, token, password);
        await AssertResetAsync(accepted);
        await host.AssertLogsInAsync(player.Email, password);
        // Only the reset that succeeded is followed by the notice.
        await host.DisposeAsync();
        Assert.Single(await host.Mail.ToAsync(player.Email), IsNotice);
    }

    // Links that do not work

    [Fact(DisplayName = "US3-AS2 FR-013 a reset link works only once, also for two resets at the same moment")]
    public async Task US3AS2AUsedLinkSaysThatItIsUsed()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var token = await ResetTokenAsync(host, player.Email);
        string[] passwords = [NewPassword(), NewPassword()];

        var answers = await Task.WhenAll(passwords.Select(password => ResetAsync(host, token, password)));

        using var first = answers[0];
        using var second = answers[1];
        var winner = first.StatusCode == HttpStatusCode.NoContent ? 0 : 1;
        await AssertResetAsync(answers[winner]);
        await answers[1 - winner].AssertErrorAsync(400, "link_used");
        Assert.Equal("used", await StateOfAsync(host, token));
        await host.AssertLogsInAsync(player.Email, passwords[winner]);
        using var loser = await host.LogInAsync(player.Email, passwords[1 - winner]);
        await loser.AssertErrorAsync(401, "invalid_credentials");
    }

    [Fact(DisplayName = "US3-AS2 FR-013 a reset link that a newer one replaced says so, and only the newest works")]
    public async Task US3AS2OnlyTheNewestLinkWorks()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var older = await ResetTokenAsync(host, player.Email);
        var newest = await ResetTokenAsync(host, player.Email, older);
        await Waiting.UntilAsync(
            async () => await StateOfAsync(host, older) == "replaced", "the older link did not become replaced");

        using var old = await ResetAsync(host, older, NewPassword());

        await old.AssertErrorAsync(400, "link_replaced");
        using var response = await ResetAsync(host, newest, NewPassword());
        await AssertResetAsync(response);
    }

    [Fact(DisplayName = "US3-AS2 FR-013 a reset link that was on its way during a reset does not work after it")]
    public async Task US3AS2ALinkOnItsWayDoesNotWorkAfterAReset()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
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

    [Fact(DisplayName = "US3-AS2 FR-013 a reset link expires after 1 hour")]
    public async Task US3AS2ALinkExpiresAfterAnHour()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var cookie = (await host.LogInPlayerAsync(player)).Pair;
        var token = await ResetTokenAsync(host, player.Email);
        host.Clock.Advance(LinkLifetime - TimeSpan.FromMinutes(1));
        Assert.Equal("valid", await StateOfAsync(host, token));
        host.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        Assert.Equal("expired", await StateOfAsync(host, token));

        using var response = await ResetAsync(host, token, NewPassword());

        await response.AssertErrorAsync(400, "link_expired");
        await AssertSessionAsync(host, cookie, HttpStatusCode.OK);
        await host.AssertLogsInAsync(player.Email, player.Password);
    }

    [Fact(DisplayName = "US3-AS2 an unknown reset link says so, after the new password has been checked")]
    public async Task US3AS2AnUnknownLinkSaysSo()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var token = await ResetTokenAsync(host, player.Email);
        // One character of a real token is changed.
        var other = (token[0] == 'A' ? "B" : "A") + token[1..];
        Assert.Equal("unknown", await StateOfAsync(host, other));

        using var refusedPassword = await ResetAsync(host, other, "eleven-char");
        await refusedPassword.AssertFieldErrorsAsync(("password", "too_short"));
        using var response = await ResetAsync(host, other, NewPassword());

        await response.AssertErrorAsync(400, "link_unknown");
        await host.AssertLogsInAsync(player.Email, player.Password);
    }

    [Fact(DisplayName = "US3-AS2 a reset link and a confirmation link cannot be used for each other")]
    public async Task US3AS2ALinkWorksOnlyForItsOwnPurpose()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var reset = await ResetTokenAsync(host, player.Email);
        var unconfirmed = await UnconfirmedAsync(host);

        Assert.Equal("unknown", await StateOfAsync(host, reset, "confirmEmail"));
        Assert.Equal("unknown", await StateOfAsync(host, unconfirmed.Token));
        using var client = host.Connect();
        using var confirmation = await client.ConfirmEmailAsync(reset, player.Password);
        await confirmation.AssertErrorAsync(400, "link_unknown");
        using var response = await ResetAsync(host, unconfirmed.Token, NewPassword());
        await response.AssertErrorAsync(400, "link_unknown");
        Assert.Equal("valid", await StateOfAsync(host, reset));
        Assert.Equal("valid", await StateOfAsync(host, unconfirmed.Token, "confirmEmail"));
    }

    [Fact(DisplayName = "US3-AS2 opening a reset link, also many times, does not use it")]
    public async Task US3AS2CheckingALinkDoesNotUseIt()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var token = await ResetTokenAsync(host, player.Email);

        // As often as an email program may open it.
        for (var check = 0; check < 8; check++)
        {
            Assert.Equal("valid", await StateOfAsync(host, token));
        }

        await host.AssertLogsInAsync(player.Email, player.Password);
        using var response = await ResetAsync(host, token, NewPassword());
        await AssertResetAsync(response);
    }

    [Fact(DisplayName = "US3-AS2 a sign-up with the address of a confirmed account does not replace its reset link")]
    public async Task US3AS2ASignUpOfSomeoneElseKeepsTheLink()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var token = await ResetTokenAsync(host, player.Email);
        using var client = host.Connect();
        using var signUp = await client.SignUpAsync(SignUpDetails.New(player.Email));
        Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
        // The owner is told by email, so the sign-up has done all its work.
        await host.Mail.WaitForAsync(player.Email, 3);

        using var response = await ResetAsync(host, token, NewPassword());

        await AssertResetAsync(response);
    }

    // The notice

    [Fact(DisplayName = "US3-AS3 FR-010 after a reset the player is told by email that the password changed, also with every limit of the address reached")]
    public async Task US3AS3TheNoticeFollowsAReset()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string>
        {
            ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "1",
            ["LIMIT_RESET_EMAILS_PER_ADDRESS"] = "1",
        });
        var player = await host.ConfirmedPlayerAsync();
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();

        using var response = await ResetAsync(host, token, password);

        await AssertResetAsync(response);
        var notice = await WaitForNoticesAsync(host, player.Email, 1);
        // specs/003 gives the notice a wording that is true after a reset and after a change.
        PasswordChangedNotice.AssertText(notice);
        AssertFromTheProduct(notice);
        Assert.DoesNotContain(password, notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(token, notice.Text, StringComparison.Ordinal);
    }

    // Unconfirmed accounts

    [Fact(DisplayName = "US3-AS4 FR-013 an unconfirmed account gets an email that leads to sign-up, and does not change")]
    public async Task US3AS4AnUnconfirmedAccountIsToldToFinishSigningUp()
    {
        await using var host = await services.StartHostAsync();
        var player = await UnconfirmedAsync(host);
        var account = await host.AccountRowAsync(player.Details);
        var links = await host.CountRowsAsync("EmailLinks");

        await RequestResetAsync(host, player.Details.Email);

        var email = (await host.Mail.WaitForAsync(player.Details.Email, 2))[0];
        Assert.Equal($"{TestHost.WebUrl}{SignUpPage}", Assert.Single(email.Links).AbsoluteUri);
        AssertFromTheProduct(email);
        Assert.Equal("valid", await StateOfAsync(host, player.Token, "confirmEmail"));
        Assert.Equal(links, await host.CountRowsAsync("EmailLinks"));
        Assert.Equal(account, await host.AccountRowAsync(player.Details));
        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(player.Token, player.Details.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        await host.AssertLogsInAsync(player.Details.Email, player.Details.Password);
    }

    // Limits of emails to one address

    [Fact(DisplayName = "FR-010 one address gets 3 emails per hour after reset requests, and the newest link keeps working")]
    public async Task FR010OneAddressGetsAtMost3ResetEmails()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var known = new List<string>();
        for (var request = 1; request <= 3; request++)
        {
            known.Add(await ResetTokenAsync(host, player.Email, [.. known]));
        }

        await RequestResetAsync(host, player.Email.ToUpperInvariant());
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());

        Assert.Equal(4, (await host.Mail.ToAsync(player.Email)).Count);
        Assert.Equal("valid", await StateOfAsync(host, known[^1]));

        // After an hour, emails are sent again.
        host.Clock.Advance(Window + TimeSpan.FromMinutes(1));
        await RequestResetAsync(host, player.Email);
        await host.Mail.WaitForAsync(player.Email, 5);
    }

    [Theory(DisplayName = "FR-010 one connection may ask for 10 emails per hour, reset and confirmation emails together")]
    [InlineData(null, 10)]
    [InlineData("2", 2)]
    public async Task FR010OneConnectionHasOneLimitForEmailRequests(string? setting, int allowed)
    {
        await using var host = await services.StartHostAsync(
            setting is null ? null : new Dictionary<string, string> { ["LIMIT_EMAIL_REQUESTS"] = setting });
        var player = await host.ConfirmedPlayerAsync();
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
        var player = await host.ConfirmedPlayerAsync();
        var token = await ResetTokenAsync(host, player.Email);
        var password = NewPassword();
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        using var client = host.Connect("192.0.2.130");

        using var response = await client.ResetPasswordAsync(token, password);
        await AssertResetAsync(response);
        using var again = await client.ResetPasswordAsync(token, NewPassword());
        await again.AssertErrorAsync(400, "link_used");

        var records = await host.SecurityRecordsAsync();
        var record = Assert.Single(records, one => one.Type == "passwordReset");
        Assert.Equal("192.0.2.130", record.IpAddress);
        Assert.Equal(await host.AccountIdAsync(player), record.AccountId);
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
        var player = await host.ConfirmedPlayerAsync();
        await ResetTokenAsync(host, player.Email);
        Assert.Empty(await host.LimitRecordsAsync());

        await RequestResetAsync(host, player.Email, "192.0.2.131");
        await host.WaitForSecurityRecordsAsync(all => all.Any(one => one.Type == "limitReached"));
        await RequestResetAsync(host, player.Email, "192.0.2.132");
        await host.DisposeAsync();

        var record = Assert.Single(await host.LimitRecordsAsync());
        Assert.Equal("192.0.2.131", record.IpAddress);
        Assert.Equal(await host.AccountIdAsync(player), record.AccountId);
    }

    // Accounts

    private static async Task<(SignUpDetails Details, string Token)> UnconfirmedAsync(TestHost host)
    {
        var details = SignUpDetails.New();
        var email = await host.SignUpAndWaitForEmailAsync(details);
        return (details, email.TokenFor(AccountRequests.ConfirmEmailPage));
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
        return await host.WaitForResetTokenAsync(email, known);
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
        await Waiting.UntilAsync(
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

    private static async Task AssertSessionAsync(TestHost host, string cookie, HttpStatusCode expected)
    {
        using var response = await host.GetAccountAsync(cookie);
        Assert.Equal(expected, response.StatusCode);
    }

    private static Task<string> StateOfAsync(TestHost host, string token, string purpose = ResetPurpose) =>
        host.LinkStateAsync(token, purpose);

    // What no endpoint shows. data-model.md names the tables and columns.

    /// <summary>The links of the account that are neither used nor replaced.</summary>
    private static async Task<long> CountOpenLinksAsync(TestHost host, SignUpDetails details)
    {
        var id = await host.AccountIdAsync(details);
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(
            """
            SELECT count(*) FROM "EmailLinks"
            WHERE "AccountId" = @id AND "UsedAt" IS NULL AND "ReplacedAt" IS NULL
            """, database);
        query.Parameters.AddWithValue("id", id);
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
}
