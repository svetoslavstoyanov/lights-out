using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// US1-AS2, AS4 and AS7: <c>confirmEmail</c>, <c>requestConfirmationEmail</c> and
/// <c>checkEmailLink</c>. The limits of connections and addresses are in LimitTests, and logging in
/// is in the tests of US2.
/// </summary>
[Trait("Needs", "Docker")]
public class ConfirmEmailTests(TestServices services)
{
    private const string WrongPassword = "not-the-password-of-sign-up";

    private static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(24);
    private static readonly TimeSpan UnconfirmedLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);

    private static readonly string[] InvalidCodes = ["validation_failed", "bad_request"];
    private static readonly int[] FillLengths = [101, 129, 250];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Confirming

    [Fact]
    public async Task US1AS2TheLinkAndThePasswordConfirmTheAccount()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        Assert.False(await IsConfirmedAsync(host, player.Details));
        using var client = host.Connect("192.0.2.110");

        using var response = await client.ConfirmEmailAsync(player.Token, player.Details.Password);

        await AssertConfirmedAsync(response);
        Assert.True(await IsConfirmedAsync(host, player.Details), "the account is still unconfirmed");
        var record = Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "emailConfirmed");
        Assert.Equal("192.0.2.110", record.IpAddress);
        Assert.NotNull(record.AccountId);
    }

    [Fact]
    public async Task US1AS2TheLinkOfTheEmailLeadsToTheWebApp()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();

        var email = await host.SignUpAndWaitForEmailAsync(details);

        var link = email.LinkTo(AccountRequests.ConfirmEmailPage);
        Assert.StartsWith(TestHost.WebUrl + AccountRequests.ConfirmEmailPage + "?token=", link.AbsoluteUri);
    }

    [Fact]
    public async Task US1AS2UsesOfOneLinkAtTheSameMomentConfirmOnlyOnce()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);

        // Fewer than the 5 attempts that would lock.
        var answers = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => ConfirmAsync(host, player.Token, player.Details.Password)));

        Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.NoContent));
        foreach (var answer in answers.Where(answer => answer.StatusCode != HttpStatusCode.NoContent))
        {
            await AssertErrorAsync(answer, 400, "link_used");
        }

        Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "emailConfirmed");
    }

    // A wrong password

    [Fact]
    public async Task US1AS7AWrongPasswordLeavesTheAccountUnconfirmedAndTheLinkWorking()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);

        using var wrong = await ConfirmAsync(host, player.Token, WrongPassword);

        await AssertErrorAsync(wrong, 400, "wrong_password");
        Assert.False(await IsConfirmedAsync(host, player.Details));
        Assert.Equal("valid", await StateOfAsync(host, player.Token));
        var record = Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "loginFailed");
        Assert.NotNull(record.AccountId);
        using var right = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertConfirmedAsync(right);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("eleven-char")]
    [InlineData("pässwörd-with-other-letters")]
    [InlineData("a-tab\tin-the-password")]
    public async Task US1AS7APasswordThatNoAccountMayHaveIsAWrongPasswordAndCounts(string password)
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await ConfirmAsync(host, player.Token, password);
            await AssertErrorAsync(wrong, 400, "wrong_password");
        }

        using var locked = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertLockedAsync(locked);
    }

    [Fact]
    public async Task US1AS7TheRightPasswordAfter4WrongOnesConfirmsAndForgetsTheAttempts()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        await FailAsync(host, player.Token, 4);
        Assert.Equal(1, await CountAsync(host, "LoginAttempts"));

        using var right = await ConfirmAsync(host, player.Token, player.Details.Password);

        await AssertConfirmedAsync(right);
        Assert.Equal(0, await CountAsync(host, "LoginAttempts"));
        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "loginLocked");
    }

    // The login lock

    [Fact]
    public async Task US1AS7After5WrongPasswordsTheRightOneIsRefusedToo()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        var other = await SignUpAsync(host);
        await FailAsync(host, player.Token, 4);
        var sinceLock = Stopwatch.StartNew();
        // The fifth is still checked.
        await FailAsync(host, player.Token, 1);

        using var right = await ConfirmAsync(host, player.Token, player.Details.Password);
        var seconds = await AssertLockedAsync(right);
        using var wrong = await ConfirmAsync(host, player.Token, WrongPassword);
        await AssertLockedAsync(wrong);

        Assert.InRange(seconds, 900 - (int)sinceLock.Elapsed.TotalSeconds - 1, 900);
        Assert.False(await IsConfirmedAsync(host, player.Details));
        Assert.Equal("valid", await StateOfAsync(host, player.Token));
        var records = await host.SecurityRecordsAsync();
        // Attempts that are refused during the lock add no record.
        Assert.Equal(5, records.Count(one => one.Type == "loginFailed"));
        Assert.Single(records, one => one.Type == "loginLocked");
        // The lock is for one address only.
        using var another = await ConfirmAsync(host, other.Token, other.Details.Password);
        await AssertConfirmedAsync(another);
    }

    [Fact(DisplayName = "FR-010 entering the password to confirm counts towards the 30 attempts of one connection")]
    public async Task FR010ThePasswordsOfTheConfirmationPageCountAsLoginAttempts()
    {
        await using var host = await services.StartHostAsync();
        using var busy = host.Connect();
        // 5 wrong passwords lock one address, so 30 attempts need 6 of them.
        for (var account = 0; account < 6; account++)
        {
            var player = await SignUpAsync(host);
            for (var attempt = 0; attempt < 5; attempt++)
            {
                using var wrong = await busy.ConfirmEmailAsync(player.Token, WrongPassword);
                Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
            }
        }

        var next = await SignUpAsync(host);
        using var refused = await busy.ConfirmEmailAsync(next.Token, next.Details.Password);
        var seconds = await refused.AssertTooManyRequestsAsync();

        Assert.InRange(seconds, 1, 900);
        Assert.False(await IsConfirmedAsync(host, next.Details));
        using var other = host.Connect();
        using var confirmed = await other.ConfirmEmailAsync(next.Token, next.Details.Password);
        await AssertConfirmedAsync(confirmed);
    }

    [Fact]
    public async Task US1AS7TheLockOpensAfter15MinutesAndRefusedAttemptsDoNotMakeItLonger()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        await FailAsync(host, player.Token, 5);
        host.Clock.Advance(LockTime - TimeSpan.FromSeconds(30));

        using var early = await ConfirmAsync(host, player.Token, player.Details.Password);
        var seconds = await AssertLockedAsync(early);
        Assert.InRange(seconds, 1, 30);
        for (var again = 0; again < 5; again++)
        {
            using var more = await ConfirmAsync(host, player.Token, WrongPassword);
            Assert.InRange(await AssertLockedAsync(more), 1, seconds);
        }

        host.Clock.Advance(TimeSpan.FromSeconds(seconds));

        using var right = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertConfirmedAsync(right);
    }

    [Fact]
    public async Task US1AS7AfterTheLockThereAre5NewAttempts()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        await FailAsync(host, player.Token, 5);
        host.Clock.Advance(LockTime);

        await FailAsync(host, player.Token, 4);

        using var right = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertConfirmedAsync(right);
    }

    [Theory]
    [InlineData(14, true)]
    [InlineData(15, false)]
    public async Task US1AS7Only5WrongPasswordsWithin15MinutesLock(int minutesLater, bool locks)
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        await FailAsync(host, player.Token, 4);
        host.Clock.Advance(TimeSpan.FromMinutes(minutesLater));
        await FailAsync(host, player.Token, 1);

        using var right = await ConfirmAsync(host, player.Token, player.Details.Password);

        if (locks)
        {
            await AssertLockedAsync(right);
        }
        else
        {
            await AssertConfirmedAsync(right);
        }
    }

    [Fact]
    public async Task US1AS7SigningUpAgainAndANewLinkDoNotOpenTheLock()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        await FailAsync(host, player.Token, 5);
        var again = SignUpDetails.New(player.Details.Email);
        using var client = host.Connect();
        using var signUp = await client.SignUpAsync(again);
        Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
        var newest = await NewTokenAsync(host, again.Email, 2, player.Token);

        using var locked = await ConfirmAsync(host, newest, again.Password);

        await AssertLockedAsync(locked);
    }

    // Checking a link

    [Fact]
    public async Task US1AS2CheckingALinkDoesNotUseIt()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);

        // As often as an email program may open it, and more often than the 5 attempts of the lock.
        for (var check = 0; check < 8; check++)
        {
            Assert.Equal("valid", await StateOfAsync(host, player.Token));
        }

        Assert.False(await IsConfirmedAsync(host, player.Details));
        using var response = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertConfirmedAsync(response);
    }

    // Links that do not work

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task US1AS4AUsedLinkSaysThatItIsUsed(bool rightPassword)
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        using var first = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertConfirmedAsync(first);

        using var second = await ConfirmAsync(
            host, player.Token, rightPassword ? player.Details.Password : WrongPassword);

        await AssertErrorAsync(second, 400, "link_used");
        Assert.Equal("used", await StateOfAsync(host, player.Token));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task US1AS4ALinkThatANewerOneReplacedSaysSo(bool rightPassword)
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        var second = await RequestNewTokenAsync(host, player.Details.Email, 2, player.Token);
        await WaitForStateAsync(host, player.Token, "replaced");

        var third = await RequestNewTokenAsync(host, player.Details.Email, 3, player.Token, second);
        await WaitForStateAsync(host, second, "replaced");

        using var old = await ConfirmAsync(
            host, player.Token, rightPassword ? player.Details.Password : WrongPassword);
        await AssertErrorAsync(old, 400, "link_replaced");
        Assert.False(await IsConfirmedAsync(host, player.Details));
        Assert.Equal("replaced", await StateOfAsync(host, player.Token));
        Assert.Equal("valid", await StateOfAsync(host, third));
        using var newest = await ConfirmAsync(host, third, player.Details.Password);
        await AssertConfirmedAsync(newest);
    }

    [Fact]
    public async Task US1AS4ANewSignUpReplacesOlderLinksAtOnceAlsoWhenItsEmailCannotBeSent()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        host.MailServer.Behaviour = MailServer.State.Refusing;
        using var client = host.Connect();

        using var signUp = await client.SignUpAsync(SignUpDetails.New(player.Details.Email));

        Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
        Assert.Equal("replaced", await StateOfAsync(host, player.Token));
        using var old = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertErrorAsync(old, 400, "link_replaced");
    }

    [Fact]
    public async Task US1AS4ALinkWorksUntil24HoursHavePassed()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        host.Clock.Advance(LinkLifetime - TimeSpan.FromMinutes(1));

        Assert.Equal("valid", await StateOfAsync(host, player.Token));
        using var response = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertConfirmedAsync(response);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task US1AS4ALinkExpiresAfter24Hours(bool rightPassword)
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        host.Clock.Advance(LinkLifetime + TimeSpan.FromSeconds(1));

        Assert.Equal("expired", await StateOfAsync(host, player.Token));
        using var response = await ConfirmAsync(
            host, player.Token, rightPassword ? player.Details.Password : WrongPassword);

        await AssertErrorAsync(response, 400, "link_expired");
        Assert.False(await IsConfirmedAsync(host, player.Details));
    }

    [Fact]
    public async Task US1AS4AfterALinkExpiredANewOneCanBeAskedForAndHasItsOwn24Hours()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        host.Clock.Advance(LinkLifetime + TimeSpan.FromHours(1));

        var newest = await RequestNewTokenAsync(host, player.Details.Email, 2, player.Token);

        host.Clock.Advance(LinkLifetime - TimeSpan.FromMinutes(1));
        Assert.Equal("valid", await StateOfAsync(host, newest));
        host.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        Assert.Equal("expired", await StateOfAsync(host, newest));
    }

    [Fact]
    public async Task US1AS4AUsedLinkStaysUsedAfterItsTime()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        using var confirmed = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertConfirmedAsync(confirmed);

        host.Clock.Advance(LinkLifetime + TimeSpan.FromHours(1));

        Assert.Equal("used", await StateOfAsync(host, player.Token));
        using var again = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertErrorAsync(again, 400, "link_used");
    }

    [Fact]
    public async Task US1AS4AReplacedLinkStaysReplacedAfterItsTime()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        await RequestNewTokenAsync(host, player.Details.Email, 2, player.Token);
        await WaitForStateAsync(host, player.Token, "replaced");

        host.Clock.Advance(LinkLifetime + TimeSpan.FromHours(1));

        Assert.Equal("replaced", await StateOfAsync(host, player.Token));
        using var old = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertErrorAsync(old, 400, "link_replaced");
    }

    [Theory]
    [InlineData("made-up")]
    [InlineData("changed")]
    [InlineData("shortened")]
    public async Task US1AS4AnUnknownLinkSaysSo(string kind)
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        var token = kind switch
        {
            "changed" => (player.Token[0] == 'A' ? "B" : "A") + player.Token[1..],
            "shortened" => player.Token[..^4],
            _ => Guid.NewGuid().ToString("N"),
        };

        Assert.Equal("unknown", await StateOfAsync(host, token));
        using var response = await ConfirmAsync(host, token, player.Details.Password);

        await AssertErrorAsync(response, 400, "link_unknown");
        Assert.False(await IsConfirmedAsync(host, player.Details));
    }

    [Fact]
    public async Task US1AS4AConfirmationLinkIsNotAValidResetLink()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);

        Assert.NotEqual("valid", await StateOfAsync(host, player.Token, "resetPassword"));
        Assert.Equal("valid", await StateOfAsync(host, player.Token));
    }

    [Fact]
    public async Task US1AS4ALinkIsDeleted7DaysAfterItExpired()
    {
        await using var host = await services.StartHostAsync();
        var older = await SignUpAsync(host);
        using var first = await ConfirmAsync(host, older.Token, older.Details.Password);
        await AssertConfirmedAsync(first);
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        var younger = await SignUpAsync(host);
        using var second = await ConfirmAsync(host, younger.Token, younger.Details.Password);
        await AssertConfirmedAsync(second);
        var untilDeleted = LinkLifetime + TimeSpan.FromDays(7);

        // The older link expired more than 7 days ago, the younger one a minute less than that.
        host.Clock.Advance(untilDeleted - TimeSpan.FromMinutes(1));

        await WaitUntilAsync(async () => await StateOfAsync(host, older.Token) == "unknown", "the old link is kept");
        Assert.Equal("used", await StateOfAsync(host, younger.Token));
        host.Clock.Advance(TimeSpan.FromHours(1));
        await WaitForCleanupAsync(
            host, async () => await StateOfAsync(host, younger.Token) == "unknown", "the link is kept");
        Assert.True(await IsConfirmedAsync(host, younger.Details), "the confirmed account is gone");
    }

    // Requests with wrong fields

    [Theory]
    [InlineData("""{"password":"a-password-of-enough-length"}""", "token", "required")]
    [InlineData("""{"token":"","password":"a-password-of-enough-length"}""", "token", "required")]
    [InlineData("""{"token":"abc"}""", "password", "required")]
    [InlineData("""{"token":"abc","password":""}""", "password", "required")]
    [InlineData("""{"token":"abc","password":"{129}"}""", "password", "too_long")]
    [InlineData("""{"token":"{101}","password":"a-password-of-enough-length"}""", "token", null)]
    public async Task US1AS2ConfirmingWithAMissingOrTooLongFieldIsRefused(string body, string field, string? code)
    {
        await using var host = await services.StartHostAsync();

        using var response = await SendJsonAsync(host, "/api/v1/email-confirmations", Fill(body));

        await AssertFieldErrorAsync(response, field, code);
    }

    [Theory]
    [InlineData("""{"purpose":"confirmEmail"}""")]
    [InlineData("""{"token":"abc"}""")]
    [InlineData("""{"token":"abc","purpose":"somethingElse"}""")]
    [InlineData("""{"token":"{101}","purpose":"confirmEmail"}""")]
    public async Task US1AS4CheckingWithAMissingOrWrongFieldIsRefused(string body)
    {
        await using var host = await services.StartHostAsync();

        using var response = await SendJsonAsync(host, "/api/v1/email-link-checks", Fill(body));

        var error = await ReadErrorAsync(response, 400);
        Assert.Contains(error.GetProperty("code").GetString(), InvalidCodes);
    }

    [Theory]
    [InlineData("{}", "required")]
    [InlineData("""{"email":""}""", "required")]
    [InlineData("""{"email":"not-an-address"}""", "invalid_email")]
    [InlineData("""{"email":"{250}@test.example"}""", "too_long")]
    public async Task US1AS4AskingForALinkWithoutAProperAddressIsRefused(string body, string code)
    {
        await using var host = await services.StartHostAsync();

        using var response = await SendJsonAsync(host, "/api/v1/confirmation-emails", Fill(body));

        await AssertFieldErrorAsync(response, "email", code);
    }

    // Asking for a new link

    [Fact]
    public async Task US1AS4SC004AskingForALinkAnswersTheSameForEveryAddress()
    {
        await using var host = await services.StartHostAsync();
        var unconfirmed = await SignUpAsync(host);
        var confirmed = await SignUpAsync(host);
        using var confirmation = await ConfirmAsync(host, confirmed.Token, confirmed.Details.Password);
        await AssertConfirmedAsync(confirmation);
        var locked = await SignUpAsync(host);
        await FailAsync(host, locked.Token, 5);
        var unknown = TestData.NewEmail();

        var answers = new List<string>();
        foreach (var address in new[]
        {
            unknown, unconfirmed.Details.Email.ToUpperInvariant(), confirmed.Details.Email, locked.Details.Email,
        })
        {
            using var client = host.Connect();
            using var response = await client.RequestConfirmationEmailAsync(address);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            AssertNoStore(response);
            answers.Add(await response.WholeAnswerAsync());
        }

        Assert.All(answers, answer => Assert.Equal(answers[0], answer));
        // A normal stop first sends what waits.
        await host.DisposeAsync();
        Assert.Empty(await host.Mail.ToAsync(unknown));
        Assert.Single(await host.Mail.ToAsync(confirmed.Details.Email));
        Assert.Equal(2, (await host.Mail.ToAsync(unconfirmed.Details.Email)).Count);
        Assert.Equal(2, (await host.Mail.ToAsync(locked.Details.Email)).Count);
    }

    // As in PasswordResetTests: every look at the accounts is held back, because an answer that waits for
    // one takes longer for some addresses than for others.
    [Fact(DisplayName = "FR-011 SC-004 the answer to a request for a new link does not wait for the account to be looked up")]
    public async Task FR011TheAnswerForANewLinkDoesNotWaitForTheAccount()
    {
        await using var host = await services.StartHostAsync();
        var confirmed = await host.ConfirmedPlayerAsync();
        var unconfirmed = (await SignUpAsync(host)).Details;
        await using var database = await host.OpenDatabaseAsync();
        await using var held = await database.BeginTransactionAsync(Cancel);
        await using (var hold = new NpgsqlCommand("""LOCK TABLE "Accounts" IN ACCESS EXCLUSIVE MODE""", database, held))
        {
            await hold.ExecuteNonQueryAsync(Cancel);
        }

        foreach (var address in new[] { confirmed.Email, unconfirmed.Email, TestData.NewEmail() })
        {
            using var client = host.Connect();
            var request = client.RequestConfirmationEmailAsync(address);
            Assert.Same(request, await Task.WhenAny(request, Task.Delay(TimeSpan.FromSeconds(5), Cancel)));
            using var response = await request;
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }

        // The email follows once the accounts can be read again.
        await held.RollbackAsync(Cancel);
        await host.Mail.WaitForAsync(unconfirmed.Email, 2);
    }

    // Emails that cannot be sent

    [Fact]
    public async Task US1AS4AnOlderLinkKeepsWorkingWhenTheNewerEmailCannotBeSent()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var before = host.MailServer.Connections;
        using var client = host.Connect();
        using var request = await client.RequestConfirmationEmailAsync(player.Details.Email);
        Assert.Equal(HttpStatusCode.Accepted, request.StatusCode);

        // The first try and both retries.
        await WaitForTriesAsync(host, before + 3);
        host.MailServer.Behaviour = MailServer.State.Working;
        // Emails are sent one at a time, so after this one the last try has ended.
        await SignUpAsync(host);

        Assert.Equal("valid", await StateOfAsync(host, player.Token));
        Assert.Single(await host.Mail.ToAsync(player.Details.Email));
        // The links of the failed tries are gone: one link for each of the two players.
        Assert.Equal(2, await CountAsync(host, "EmailLinks"));
        using var response = await ConfirmAsync(host, player.Token, player.Details.Password);
        await AssertConfirmedAsync(response);
    }

    [Fact]
    public async Task US1AS4TheEmailOfALaterTryHasTheLinkThatWorks()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var before = host.MailServer.Connections;
        using var client = host.Connect();
        using var request = await client.RequestConfirmationEmailAsync(player.Details.Email);
        Assert.Equal(HttpStatusCode.Accepted, request.StatusCode);
        await WaitForTriesAsync(host, before + 1);
        Assert.Equal("valid", await StateOfAsync(host, player.Token));

        host.MailServer.Behaviour = MailServer.State.Working;
        await WaitForTriesAsync(host, before + 2);
        var newest = await NewTokenAsync(host, player.Details.Email, 2, player.Token);

        await WaitForStateAsync(host, player.Token, "replaced");
        Assert.Equal("valid", await StateOfAsync(host, newest));
        using var response = await ConfirmAsync(host, newest, player.Details.Password);
        await AssertConfirmedAsync(response);
    }

    [Fact]
    public async Task US1AS4AfterTheFirstEmailCouldNotBeSentItCanBeAskedForAgain()
    {
        await using var host = await services.StartHostAsync();
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var details = SignUpDetails.New();
        using var client = host.Connect();
        using var signUp = await client.SignUpAsync(details);
        Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
        await WaitForTriesAsync(host, 3);
        host.MailServer.Behaviour = MailServer.State.Working;
        await SignUpAsync(host);
        Assert.Empty(await host.Mail.ToAsync(details.Email));

        var token = await RequestNewTokenAsync(host, details.Email, 1);

        using var response = await ConfirmAsync(host, token, details.Password);
        await AssertConfirmedAsync(response);
    }

    // Accounts that are never confirmed

    [Fact]
    public async Task US1AS4AnUnconfirmedAccountIsDeleted7DaysAfterSignUp()
    {
        await using var host = await services.StartHostAsync();
        var confirmed = await SignUpAsync(host);
        using var confirmation = await ConfirmAsync(host, confirmed.Token, confirmed.Details.Password);
        await AssertConfirmedAsync(confirmation);
        var older = await SignUpAsync(host);
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        var younger = await SignUpAsync(host);

        // The older one is more than 7 days old, the younger one a minute less.
        host.Clock.Advance(UnconfirmedLifetime - TimeSpan.FromMinutes(1));

        await WaitUntilAsync(async () => !await ExistsAsync(host, older.Details), "the old account is kept");
        Assert.True(await ExistsAsync(host, younger.Details), "the account is gone before its 7 days");
        host.Clock.Advance(TimeSpan.FromHours(1));
        await WaitForCleanupAsync(
            host, async () => !await ExistsAsync(host, younger.Details), "the account is kept after 7 days");
        Assert.True(await IsConfirmedAsync(host, confirmed.Details), "the confirmed account is gone");
        Assert.Equal("unknown", await StateOfAsync(host, younger.Token));
        using var response = await ConfirmAsync(host, younger.Token, younger.Details.Password);
        await AssertErrorAsync(response, 400, "link_unknown");
        // The name is free again.
        await host.SignUpAndWaitForEmailAsync(
            SignUpDetails.New() with { DisplayName = younger.Details.DisplayName });
    }

    [Fact]
    public async Task US1AS4The7DaysStartAgainWithANewSignUpButNotWithANewLink()
    {
        await using var host = await services.StartHostAsync();
        var signsUpAgain = await SignUpAsync(host);
        var asksForALink = await SignUpAsync(host);
        host.Clock.Advance(TimeSpan.FromDays(6));
        await RequestNewTokenAsync(host, asksForALink.Details.Email, 2, asksForALink.Token);
        var again = SignUpDetails.New(signsUpAgain.Details.Email);
        using var client = host.Connect();
        using var signUp = await client.SignUpAsync(again);
        Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
        await host.Mail.WaitForAsync(again.Email, 2);

        host.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));

        await WaitUntilAsync(
            async () => !await ExistsAsync(host, asksForALink.Details), "a new link made the 7 days start again");
        Assert.True(await ExistsAsync(host, again), "the account is gone 1 day after its latest sign-up");
        host.Clock.Advance(TimeSpan.FromDays(6));
        await WaitForCleanupAsync(
            host, async () => !await ExistsAsync(host, again), "the account is kept after 7 days");
    }

    // Helpers

    /// <summary>A player who signed up and got the confirmation email.</summary>
    private sealed record Player(SignUpDetails Details, string Token);

    private static async Task<Player> SignUpAsync(TestHost host)
    {
        var details = SignUpDetails.New();
        var email = await host.SignUpAndWaitForEmailAsync(details);
        return new(details, email.TokenFor(AccountRequests.ConfirmEmailPage));
    }

    /// <summary>Every attempt comes from a new connection, so that no limit of a connection counts.</summary>
    private static async Task<HttpResponseMessage> ConfirmAsync(TestHost host, string token, string password)
    {
        using var client = host.Connect();
        return await client.ConfirmEmailAsync(token, password);
    }

    private static async Task FailAsync(TestHost host, string token, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await ConfirmAsync(host, token, WrongPassword);
            await AssertErrorAsync(response, 400, "wrong_password");
        }
    }

    private static async Task<string> RequestNewTokenAsync(
        TestHost host, string email, int emails, params string[] known)
    {
        using var client = host.Connect();
        using var response = await client.RequestConfirmationEmailAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return await NewTokenAsync(host, email, emails, known);
    }

    /// <summary>Waits for this many emails and returns the one token that the test does not know yet.</summary>
    private static async Task<string> NewTokenAsync(TestHost host, string email, int emails, params string[] known)
    {
        var arrived = await host.Mail.WaitForAsync(email, emails);
        return Assert.Single(
            arrived.Where(one => one.Links.Any(link => link.AbsolutePath == AccountRequests.ConfirmEmailPage))
                .Select(one => one.TokenFor(AccountRequests.ConfirmEmailPage)),
            token => !known.Contains(token));
    }

    private static async Task<string> StateOfAsync(TestHost host, string token, string purpose = "confirmEmail")
    {
        using var client = host.Connect();
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/email-link-checks", UriKind.Relative), new { token, purpose }, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        var check = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        return check.GetProperty("state").GetString()!;
    }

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
    /// Waits for the hourly cleanup, when what it should delete is already due. Should its next run not
    /// have been planned yet when the test moved the clock, another hour starts it.
    /// </summary>
    private static async Task WaitForCleanupAsync(TestHost host, Func<Task<bool>> done, string otherwise)
    {
        var sinceHour = Stopwatch.StartNew();
        await WaitUntilAsync(
            async () =>
            {
                if (await done())
                {
                    return true;
                }

                if (sinceHour.Elapsed > TimeSpan.FromSeconds(2))
                {
                    host.Clock.Advance(TimeSpan.FromHours(1));
                    sinceHour.Restart();
                }

                return false;
            },
            otherwise);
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

    private static async Task<bool?> EmailConfirmedAsync(TestHost host, SignUpDetails details)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(
            """SELECT "EmailConfirmed" FROM "Accounts" WHERE "UserName" = @name""", database);
        query.Parameters.AddWithValue("name", details.DisplayName);
        return (bool?)await query.ExecuteScalarAsync(Cancel);
    }

    private static async Task<bool> IsConfirmedAsync(TestHost host, SignUpDetails details)
    {
        var confirmed = await EmailConfirmedAsync(host, details);
        Assert.NotNull(confirmed);
        return confirmed.Value;
    }

    private static async Task<bool> ExistsAsync(TestHost host, SignUpDetails details) =>
        await EmailConfirmedAsync(host, details) is not null;

    private static async Task<long> CountAsync(TestHost host, string table)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand($"""SELECT count(*) FROM "{table}" """, database);
        return (long)(await query.ExecuteScalarAsync(Cancel))!;
    }

    // Answers

    private static void AssertNoStore(HttpResponseMessage response) =>
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");

    private static async Task AssertConfirmedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertNoStore(response);
    }

    private static async Task<JsonElement> ReadErrorAsync(HttpResponseMessage response, int status)
    {
        Assert.Equal(status, (int)response.StatusCode);
        AssertNoStore(response);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal(status, error.GetProperty("status").GetInt32());
        Assert.Matches("^[0-9a-f]{32}$", error.GetProperty("traceId").GetString());
        return error;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, int status, string code)
    {
        var error = await ReadErrorAsync(response, status);
        Assert.Equal(code, error.GetProperty("code").GetString());
    }

    private static async Task AssertFieldErrorAsync(HttpResponseMessage response, string field, string? code)
    {
        var error = await ReadErrorAsync(response, 400);
        Assert.Equal("validation_failed", error.GetProperty("code").GetString());
        var codes = error.GetProperty("errors").GetProperty(field).EnumerateArray().Select(one => one.GetString());
        if (code is null)
        {
            Assert.NotEmpty(codes);
        }
        else
        {
            Assert.Contains(code, codes);
        }
    }

    /// <summary>Checks a refusal by the login lock and returns the seconds until the next try.</summary>
    private static async Task<int> AssertLockedAsync(HttpResponseMessage response)
    {
        var error = await ReadErrorAsync(response, 429);
        Assert.Equal("login_locked", error.GetProperty("code").GetString());
        var seconds = error.GetProperty("retryAfter").GetInt32();
        Assert.True(seconds >= 1, $"retryAfter is {seconds}");
        Assert.Equal(TimeSpan.FromSeconds(seconds), response.Headers.RetryAfter?.Delta);
        return seconds;
    }

    private static async Task<HttpResponseMessage> SendJsonAsync(TestHost host, string path, string body)
    {
        using var client = host.Connect();
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        return await client.PostAsync(new Uri(path, UriKind.Relative), content, Cancel);
    }

    /// <summary>Writes that many letters where a text has a number in braces.</summary>
    private static string Fill(string body) =>
        FillLengths.Aggregate(
            body, (text, length) => text.Replace($"{{{length}}}", new string('a', length), StringComparison.Ordinal));
}
