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

        await response.AssertNoContentAsync();
        Assert.True(await IsConfirmedAsync(host, player.Details), "the account is still unconfirmed");
        var record = Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "emailConfirmed");
        Assert.Equal("192.0.2.110", record.IpAddress);
        Assert.NotNull(record.AccountId);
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
            await answer.AssertErrorAsync(400, "link_used");
        }

        Assert.Equal("used", await StateOfAsync(host, player.Token));
        Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "emailConfirmed");
    }

    // A wrong password

    [Fact]
    public async Task US1AS7AWrongPasswordLeavesTheAccountUnconfirmedAndTheLinkWorking()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);

        using var wrong = await ConfirmAsync(host, player.Token, WrongPassword);

        await wrong.AssertErrorAsync(400, "wrong_password");
        Assert.False(await IsConfirmedAsync(host, player.Details));
        Assert.Equal("valid", await StateOfAsync(host, player.Token));
        var record = Assert.Single(await host.SecurityRecordsAsync(), one => one.Type == "loginFailed");
        Assert.NotNull(record.AccountId);
        using var right = await ConfirmAsync(host, player.Token, player.Details.Password);
        await right.AssertNoContentAsync();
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
        var seconds = await right.AssertLockedAsync();
        using var wrong = await ConfirmAsync(host, player.Token, WrongPassword);
        await wrong.AssertLockedAsync();

        Assert.InRange(seconds, 900 - (int)sinceLock.Elapsed.TotalSeconds - 1, 900);
        Assert.False(await IsConfirmedAsync(host, player.Details));
        Assert.Equal("valid", await StateOfAsync(host, player.Token));
        var records = await host.SecurityRecordsAsync();
        // Attempts that are refused during the lock add no record.
        Assert.Equal(5, records.Count(one => one.Type == "loginFailed"));
        Assert.Single(records, one => one.Type == "loginLocked");
        // Signing up again, with its new link, does not open the lock.
        var again = SignUpDetails.New(player.Details.Email);
        await host.SignUpAsync(again);
        var newest = await NewTokenAsync(host, again.Email, 2, player.Token);
        using var stillLocked = await ConfirmAsync(host, newest, again.Password);
        await stillLocked.AssertLockedAsync();
        // The lock is for one address only.
        using var another = await ConfirmAsync(host, other.Token, other.Details.Password);
        await another.AssertNoContentAsync();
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
        await response.AssertNoContentAsync();
    }

    // Links that do not work

    [Fact]
    public async Task US1AS4ALinkThatANewerOneReplacedSaysSo()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        var second = await RequestNewTokenAsync(host, player.Details.Email, 2, player.Token);
        await WaitForStateAsync(host, player.Token, "replaced");

        var third = await RequestNewTokenAsync(host, player.Details.Email, 3, player.Token, second);
        await WaitForStateAsync(host, second, "replaced");

        using var old = await ConfirmAsync(host, player.Token, player.Details.Password);
        await old.AssertErrorAsync(400, "link_replaced");
        Assert.False(await IsConfirmedAsync(host, player.Details));
        Assert.Equal("replaced", await StateOfAsync(host, player.Token));
        Assert.Equal("valid", await StateOfAsync(host, third));
        using var newest = await ConfirmAsync(host, third, player.Details.Password);
        await newest.AssertNoContentAsync();
    }

    [Fact]
    public async Task US1AS4ALinkExpiresAfter24Hours()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        host.Clock.Advance(LinkLifetime - TimeSpan.FromMinutes(1));
        Assert.Equal("valid", await StateOfAsync(host, player.Token));
        host.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));

        Assert.Equal("expired", await StateOfAsync(host, player.Token));
        using var response = await ConfirmAsync(host, player.Token, player.Details.Password);

        await response.AssertErrorAsync(400, "link_expired");
        Assert.False(await IsConfirmedAsync(host, player.Details));
    }

    [Fact]
    public async Task US1AS4AnUnknownLinkSaysSo()
    {
        await using var host = await services.StartHostAsync();
        var player = await SignUpAsync(host);
        // One character of a real token is changed.
        var token = (player.Token[0] == 'A' ? "B" : "A") + player.Token[1..];

        Assert.Equal("unknown", await StateOfAsync(host, token));
        using var response = await ConfirmAsync(host, token, player.Details.Password);

        await response.AssertErrorAsync(400, "link_unknown");
        Assert.False(await IsConfirmedAsync(host, player.Details));
    }

    [Fact]
    public async Task US1AS4ALinkIsDeleted7DaysAfterItExpired()
    {
        await using var host = await services.StartHostAsync();
        var older = await SignUpAsync(host);
        using var first = await ConfirmAsync(host, older.Token, older.Details.Password);
        await first.AssertNoContentAsync();
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        var younger = await SignUpAsync(host);
        using var second = await ConfirmAsync(host, younger.Token, younger.Details.Password);
        await second.AssertNoContentAsync();
        var untilDeleted = LinkLifetime + TimeSpan.FromDays(7);

        // The older link expired more than 7 days ago, the younger one a minute less than that.
        host.Clock.Advance(untilDeleted - TimeSpan.FromMinutes(1));

        await Waiting.UntilAsync(async () => await StateOfAsync(host, older.Token) == "unknown", "the old link is kept");
        Assert.Equal("used", await StateOfAsync(host, younger.Token));
        host.Clock.Advance(TimeSpan.FromHours(1));
        await host.ForCleanupAsync(
            async () => await StateOfAsync(host, younger.Token) == "unknown", "the link is kept");
        Assert.True(await IsConfirmedAsync(host, younger.Details), "the confirmed account is gone");
    }

    // Requests with wrong fields

    // Asking for a new link

    [Fact]
    public async Task US1AS4SC004AskingForALinkAnswersTheSameForEveryAddress()
    {
        await using var host = await services.StartHostAsync();
        var unconfirmed = await SignUpAsync(host);
        var confirmed = await SignUpAsync(host);
        using var confirmation = await ConfirmAsync(host, confirmed.Token, confirmed.Details.Password);
        await confirmation.AssertNoContentAsync();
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
            Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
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

    // Accounts that are never confirmed

    [Fact]
    public async Task US1AS4AnUnconfirmedAccountIsDeleted7DaysAfterSignUp()
    {
        await using var host = await services.StartHostAsync();
        var confirmed = await SignUpAsync(host);
        using var confirmation = await ConfirmAsync(host, confirmed.Token, confirmed.Details.Password);
        await confirmation.AssertNoContentAsync();
        var older = await SignUpAsync(host);
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        var younger = await SignUpAsync(host);
        // A new link does not make the 7 days start again.
        await RequestNewTokenAsync(host, older.Details.Email, 2, older.Token);

        // The older one is more than 7 days old, the younger one a minute less.
        host.Clock.Advance(UnconfirmedLifetime - TimeSpan.FromMinutes(1));

        await Waiting.UntilAsync(async () => !await ExistsAsync(host, older.Details), "the old account is kept");
        Assert.True(await ExistsAsync(host, younger.Details), "the account is gone before its 7 days");
        host.Clock.Advance(TimeSpan.FromHours(1));
        await host.ForCleanupAsync(
            async () => !await ExistsAsync(host, younger.Details), "the account is kept after 7 days");
        Assert.True(await IsConfirmedAsync(host, confirmed.Details), "the confirmed account is gone");
        Assert.Equal("unknown", await StateOfAsync(host, younger.Token));
        using var response = await ConfirmAsync(host, younger.Token, younger.Details.Password);
        await response.AssertErrorAsync(400, "link_unknown");
        // The name is free again.
        await host.SignUpAndWaitForEmailAsync(
            SignUpDetails.New() with { DisplayName = younger.Details.DisplayName });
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
            await response.AssertErrorAsync(400, "wrong_password");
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

    private static Task<string> StateOfAsync(TestHost host, string token) => host.LinkStateAsync(token, "confirmEmail");

    // The API marks older links after the mail server has accepted the newer email.
    private static Task WaitForStateAsync(TestHost host, string token, string state) =>
        Waiting.UntilAsync(async () => await StateOfAsync(host, token) == state, $"the link did not become {state}");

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
}
