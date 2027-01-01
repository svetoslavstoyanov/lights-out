using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Tests.Common.Email;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Npgsql;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// The emails about accounts, and what may happen while one waits or is sent. The mail
/// server of these tests can hold an email back, so that something else happens first.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class AccountEmailsTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private readonly StoppedClock _clock = new();
    private readonly TestMailServer _server = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;
    private readonly string _email = $"{Guid.NewGuid():N}@example.com";

    public AccountEmailsTests(TestDatabase database)
    {
        _database = database;
        _api = new TestApi(database.Port);
        _app = _api.WithEndpoints(
            _ => { }, _clock, ("SMTP_URL", $"smtp://127.0.0.1:{_server.Port}"), ("WEB_URL", "http://web.test"));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private string Normalized => _email.ToUpperInvariant();

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
        await _server.DisposeAsync();
    }

    private async Task PostAsync(string path, object body, HttpStatusCode expected = HttpStatusCode.Accepted)
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var response = await client.PostAsJsonAsync(new Uri(path, UriKind.Relative), body, Cancel);
        Assert.Equal(expected, response.StatusCode);
    }

    /// <summary>Signs up and returns the display name.</summary>
    private async Task<string> SignUpAsync()
    {
        var name = $"p{Guid.NewGuid():N}"[..20];
        await PostAsync("/api/v1/accounts", new
        {
            email = _email,
            password = "violet kettle orbit 9",
            displayName = name,
            language = "en",
            isAtLeast16 = true,
            termsVersion = LegalVersions.Terms,
            privacyVersion = LegalVersions.Privacy,
        });
        return name;
    }

    private Task AskAsync() => PostAsync("/api/v1/confirmation-emails", new { email = _email });

    private Task AskForResetAsync() => PostAsync("/api/v1/password-reset-emails", new { email = _email });

    private async Task<string> StateAsync(string token, string purpose = "confirmEmail")
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/email-link-checks", UriKind.Relative), new { token, purpose }, Cancel);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("state").GetString()!;
    }

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        for (var time = 0; !await condition(); time++)
        {
            Assert.True(time < 1000, "It did not happen");
            await Task.Delay(20, Cancel);
        }
    }

    private static Task UntilAsync(Func<bool> condition) => UntilAsync(() => Task.FromResult(condition()));

    /// <summary>The accepted emails, once there are this many.</summary>
    private async Task<(string Subject, string Text)[]> EmailsAsync(int count)
    {
        await UntilAsync(() => _server.Accepted.Count >= count);
        return [.. _server.Accepted.Select(email =>
        {
            using var raw = new MemoryStream(Encoding.UTF8.GetBytes(email.Raw));
            using var message = MimeMessage.Load(raw, Cancel);
            return (message.Subject!, message.TextBody!);
        })];
    }

    private static string TokenIn((string Subject, string Text) email) =>
        Regex.Match(
            email.Text,
            @"^http://web\.test/(?:confirm-email|reset-password)\?token=([0-9a-f]{64})\r?$",
            RegexOptions.Multiline).Groups[1].Value;

    /// <summary>Waits until all jobs have ended, and counts the emails that arrived.</summary>
    private async Task<int> StopAsync()
    {
        await _app.DisposeAsync();
        return _server.Accepted.Count;
    }

    private async Task<List<EmailLink>> LinksAsync()
    {
        await using var data = _database.Open();
        return await data.EmailLinks.Where(link => data.Users.Any(one => one.Id == link.AccountId && one.NormalizedEmail == Normalized))
            .OrderBy(link => link.CreatedAt).ToListAsync(Cancel);
    }

    /// <summary>Confirms as the endpoint of T025 will: the account is locked first, then the link is used.</summary>
    private async Task ConfirmAsync(string token)
    {
        await using var data = _database.Open();
        var link = (await TestLinks.In(data, _clock).FindAsync(token, EmailLinkPurpose.ConfirmEmail)).Link!;
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.LockAccountAsync(Normalized, Cancel);
        Assert.True(await TestLinks.In(data, _clock).TryUseAsync(link));
        await data.Users.Where(one => one.NormalizedEmail == Normalized)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.EmailConfirmed, true), Cancel);
        await transaction.CommitAsync(Cancel);
    }

    /// <summary>
    /// Does this while the next email is at the mail server, which then answers. The email is the last
    /// that was asked for.
    /// </summary>
    private async Task WhileSendingAsync(Func<Task> start, Func<Task> meanwhile, string answer = "250 OK")
    {
        using var go = new ManualResetEventSlim();
        var before = _server.Tries.Count;
        _server.Answer = _ =>
        {
            go.Wait(TimeSpan.FromSeconds(8));
            return answer;
        };
        await start();
        await UntilAsync(() => _server.Tries.Count > before);
        try
        {
            await meanwhile();
        }
        finally
        {
            _server.Answer = _ => "250 OK";
            go.Set();
        }

        await UntilAsync(() => _server.Accepted.Count + _clock.Waits.Count(wait => wait == TimeSpan.FromSeconds(10)) > before);
    }

    // The texts are those of plan.md.
    [Fact]
    public async Task ASignUpSendsTheConfirmationEmail()
    {
        var name = await SignUpAsync();

        var email = Assert.Single(await EmailsAsync(1));
        Assert.Equal("Confirm your email address", email.Subject);
        Assert.StartsWith(
            $"Someone signed up for Test Product with this email address and the display name {name}.", email.Text, StringComparison.Ordinal);
        Assert.Equal("valid", await StateAsync(TokenIn(email)));
        Assert.All(_api.Logs.Lines, line =>
        {
            Assert.DoesNotContain(_email, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(name, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(TokenIn(email), line, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task AConfirmedAccountIsToldAboutASignUpButGetsNoLink()
    {
        await SignUpAsync();
        await ConfirmAsync(TokenIn((await EmailsAsync(1))[0]));

        await AskAsync();
        await SignUpAsync();

        var email = (await EmailsAsync(2))[1];
        Assert.Equal("You already have an account", email.Subject);
        Assert.Contains("\nhttp://web.test/log-in\n", email.Text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("\nhttp://web.test/forgot-password\n", email.Text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Equal(2, await StopAsync());
        Assert.Single(await LinksAsync());
    }

    [Fact]
    public async Task AnOlderLinkWorksUntilTheMailServerHasTheNewerOne()
    {
        await SignUpAsync();
        var first = TokenIn((await EmailsAsync(1))[0]);

        await WhileSendingAsync(AskAsync, async () => Assert.Equal("valid", await StateAsync(first)));

        await UntilAsync(async () => await StateAsync(first) == "replaced");
        Assert.Equal("valid", await StateAsync(TokenIn((await EmailsAsync(2))[1])));
    }

    [Fact]
    public async Task AFailedTryLeavesOnlyTheOlderLinkAndTheNextTryMakesANewOne()
    {
        await SignUpAsync();
        var first = TokenIn((await EmailsAsync(1))[0]);
        List<EmailLink> during = [];

        await WhileSendingAsync(AskAsync, async () => during = await LinksAsync(), "451 Later");

        Assert.Equal(2, during.Count);
        Assert.Equal("valid", await StateAsync(first));
        var left = Assert.Single(await LinksAsync());
        _clock.Advance(TimeSpan.FromSeconds(10));
        var second = TokenIn((await EmailsAsync(2))[1]);
        await UntilAsync(async () => await StateAsync(first) == "replaced");
        Assert.Equal("valid", await StateAsync(second));
        var newest = Assert.Single(await LinksAsync(), link => link.Id != left.Id);
        Assert.DoesNotContain(during, link => link.Id == newest.Id);
    }

    // After a request to reset the password

    /// <summary>Signs up and confirms, which sends one email.</summary>
    private async Task SignUpAndConfirmAsync()
    {
        await SignUpAsync();
        await ConfirmAsync(TokenIn((await EmailsAsync(1))[0]));
    }

    [Fact]
    public async Task AConfirmedAccountGetsTheLinkToResetItsPassword()
    {
        await SignUpAndConfirmAsync();

        await AskForResetAsync();

        var email = (await EmailsAsync(2))[1];
        var token = TokenIn(email);
        Assert.Equal("Reset your password", email.Subject);
        Assert.StartsWith(
            $"""
            Someone asked to reset the password of the Test Product account with this email address.

            If this was you, open this link and choose a new password:

            http://web.test/reset-password?token={token}

            The link works for 1 hour. If you got several of these emails, only the link in the newest one works.

            If this was not you, please ignore this email. Your password stays as it is.


            """.ReplaceLineEndings("\n"),
            email.Text.ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
        Assert.Equal("valid", await StateAsync(token, "resetPassword"));
        Assert.All(_api.Logs.Lines, line =>
        {
            Assert.DoesNotContain(_email, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(token, line, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task AnUnconfirmedAccountIsToldToFinishSigningUpAndGetsNoLink()
    {
        await SignUpAsync();
        await EmailsAsync(1);

        await AskForResetAsync();

        var email = (await EmailsAsync(2))[1];
        Assert.Equal("Finish signing up", email.Subject);
        Assert.StartsWith(
            """
            Someone asked to reset the password for this email address at Test Product. Signing up with this address was not finished, so there is no password to reset.

            If this was you, sign up again and choose a new password:

            http://web.test/sign-up

            Then open the link in the email that we send you after that.

            If this was not you, you do not need to do anything. An account that is not confirmed cannot be used, and we delete it 7 days after the latest sign-up.


            """.ReplaceLineEndings("\n"),
            email.Text.ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
        await StopAsync();
        Assert.Equal(EmailLinkPurpose.ConfirmEmail, Assert.Single(await LinksAsync()).Purpose);
    }

    // Nothing in the database may wait for the mail server.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheAccountIsFreeWhileAnEmailAfterAResetRequestIsSent(bool confirmed)
    {
        await SignUpAsync();
        var first = TokenIn((await EmailsAsync(1))[0]);
        if (confirmed)
        {
            await ConfirmAsync(first);
        }

        await WhileSendingAsync(AskForResetAsync, async () =>
        {
            await using var data = _database.Open();
            await data.Users.FromSql($"""SELECT * FROM "Accounts" WHERE "NormalizedEmail" = {Normalized} FOR UPDATE NOWAIT""")
                .SingleAsync(Cancel);
        });
    }

    [Fact]
    public async Task AnAccountThatWasConfirmedBeforeTheNextTryGetsTheResetLinkInstead()
    {
        await SignUpAsync();
        var first = TokenIn((await EmailsAsync(1))[0]);

        await WhileSendingAsync(AskForResetAsync, () => ConfirmAsync(first), "451 Later");
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal("valid", await StateAsync(TokenIn((await EmailsAsync(2))[1]), "resetPassword"));
    }

    // After a deletion. No account has the address in these tests, as after a real one.

    private void AddAccountDeleted(string language = "en") =>
        _app.Services.GetRequiredService<IAccountEmails>().AddAccountDeleted(_email, language);

    [Fact]
    public async Task TheFinalEmailNeedsNoAccount()
    {
        AddAccountDeleted();

        var email = Assert.Single(await EmailsAsync(1));
        Assert.Equal(_email, Assert.Single(_server.Accepted).To);
        Assert.Equal("Your account was deleted", email.Subject);
        Assert.Equal(
            """
            Your Test Product account with this email address was deleted.

            If you asked for this, you do not need to do anything.

            If you did not ask for this, write to us at support@example.com. Someone may know your password. Change it wherever else you use it, and also the password of your email account.

            Test Product
            localhost
            Questions or problems? support@example.com

            """.ReplaceLineEndings("\n"),
            email.Text.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task TheFinalEmailIsInTheLanguageOfTheAccount()
    {
        AddAccountDeleted("en-XA");

        var email = Assert.Single(await EmailsAsync(1));
        Assert.Equal("Ýööúúŕ ááććööúúńţ ŵááš ďééĺééţééď", email.Subject);
    }

    [Fact]
    public async Task TheFinalEmailIsTriedThreeTimesAndNoLogLineHasItsAddress()
    {
        _server.Answer = to => $"451 <{to}> is busy";

        AddAccountDeleted();
        // A stop does not wait between the tries.
        await StopAsync();

        Assert.Equal([_email, _email, _email], _server.Tries);
        Assert.Single(_api.Logs.Lines, line => line.Contains("[kind, account_deleted]", StringComparison.Ordinal));
        Assert.All(_api.Logs.Lines, line => Assert.DoesNotContain(_email, line, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TheFinalEmailIsSentOverEveryLimitAndCountsTowardsNone()
    {
        var limits = _app.Services.GetRequiredService<EmailLimits>();
        Limit[] all = [limits.Resets, limits.SignUps, limits.NewLinks];
        // Of the 3 places of each limit, one is left.
        Assert.All(all, limit => Assert.True(limit.TryEnter(Normalized, out _) && limit.TryEnter(Normalized, out _)));

        AddAccountDeleted();
        await EmailsAsync(1);
        Assert.All(all, limit => Assert.True(limit.TryEnter(Normalized, out _)));
        Assert.All(all, limit => Assert.False(limit.TryEnter(Normalized, out _)));

        AddAccountDeleted();
        await EmailsAsync(2);
    }

    // Changes while an email is at the mail server

    [Theory]
    [InlineData("250 OK")]
    [InlineData("451 Later")]
    public async Task ASignUpDuringTheSendingReplacesThatLinkToo(string answer)
    {
        await SignUpAsync();
        await EmailsAsync(1);
        var name = "";

        await WhileSendingAsync(AskAsync, async () => name = await SignUpAsync(), answer);
        // The request has another try, after the email of the sign-up.
        var emails = await EmailsAsync(answer[0] == '2' ? 3 : 2);

        Assert.Contains(name, emails[^1].Text, StringComparison.Ordinal);
        await UntilAsync(async () => (await LinksAsync()).Count(link => link.ReplacedAt is null) == 1);
        Assert.Equal("valid", await StateAsync(TokenIn(emails[^1])));
        Assert.All(emails[..^1], email => Assert.NotEqual(TokenIn(emails[^1]), TokenIn(email)));
        foreach (var email in emails[..^1])
        {
            Assert.Equal("replaced", await StateAsync(TokenIn(email)));
        }
    }

    [Fact]
    public async Task ConfirmingWithTheOlderLinkDuringTheSendingUsesUpTheNewerOne()
    {
        await SignUpAsync();
        var first = TokenIn((await EmailsAsync(1))[0]);

        await WhileSendingAsync(AskAsync, () => ConfirmAsync(first));

        var second = TokenIn((await EmailsAsync(2))[1]);
        await StopAsync();
        Assert.All(await LinksAsync(), link => Assert.True(link is { UsedAt: not null, ReplacedAt: null }));
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task AResetDuringTheSendingUsesUpTheNewerLinkToo()
    {
        await SignUpAndConfirmAsync();
        await AskForResetAsync();
        var older = TokenIn((await EmailsAsync(2))[1]);

        await WhileSendingAsync(AskForResetAsync, () => PostAsync(
            "/api/v1/password-resets", new { token = older, password = "copper lantern river 4" }, HttpStatusCode.NoContent));

        // The email that was on its way arrives, and then the notice.
        var emails = await EmailsAsync(4);
        Assert.Equal(["Reset your password", "Your password was changed"], emails[2..].Select(email => email.Subject));
        await StopAsync();
        var links = (await LinksAsync()).Where(link => link.Purpose == EmailLinkPurpose.ResetPassword).ToArray();
        Assert.Equal(2, links.Length);
        Assert.All(links, link => Assert.True(link is { UsedAt: not null, ReplacedAt: null }));
    }

    [Fact]
    public async Task AnAccountThatWasConfirmedBeforeTheNextTryGetsNothingMore()
    {
        await SignUpAsync();
        var first = TokenIn((await EmailsAsync(1))[0]);

        await WhileSendingAsync(AskAsync, () => ConfirmAsync(first), "451 Later");

        // A stop runs the try that waits.
        Assert.Equal(1, await StopAsync());
        Assert.Single(await LinksAsync());
    }

    [Fact]
    public async Task AnAccountThatIsDeletedDuringTheSendingIsNoProblem()
    {
        await SignUpAsync();
        await EmailsAsync(1);

        await WhileSendingAsync(AskAsync, async () =>
        {
            await using var data = _database.Open();
            await data.Users.Where(one => one.NormalizedEmail == Normalized).ExecuteDeleteAsync(Cancel);
        });

        Assert.Equal(2, await StopAsync());
        Assert.DoesNotContain(_api.Logs.Lines, line => line.StartsWith("Error", StringComparison.Ordinal));
    }

    // A change that has begun but is not saved yet, when the job wants to make its link

    [Fact]
    public async Task AJobWaitsForASignUpAndThenWritesAboutTheNewAccount()
    {
        await SignUpAsync();
        await EmailsAsync(1);
        await using var data = _database.Open();
        await using var signUp = await ChangeAsync(data, set => set.SetProperty(one => one.UserName, "newer-name"));

        await AskAsync();
        await UntilOneWaitsAsync();
        await signUp.CommitAsync(Cancel);

        Assert.Contains("the display name newer-name.", (await EmailsAsync(2))[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AJobWaitsForAConfirmationAndThenSendsNothingAndTakesNoPlace()
    {
        await SignUpAsync();
        await EmailsAsync(1);
        await using var data = _database.Open();
        await using var confirmation = await ChangeAsync(data, set => set.SetProperty(one => one.EmailConfirmed, true));

        await AskAsync();
        await UntilOneWaitsAsync();
        await confirmation.CommitAsync(Cancel);

        Assert.Equal(1, await StopAsync());
        Assert.Single(await LinksAsync());
    }

    private async Task<IDbContextTransaction> ChangeAsync(
        LightsOut.Api.Data.AppDbContext data, Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<Account>> change)
    {
        var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.Users.Where(one => one.NormalizedEmail == Normalized).ExecuteUpdateAsync(change, Cancel);
        return transaction;
    }

    private async Task UntilOneWaitsAsync()
    {
        await using var connection = new NpgsqlConnection(_database.Open().Database.GetConnectionString());
        await connection.OpenAsync(Cancel);
        await using var query = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE NOT granted", connection);
        await UntilAsync(async () => (long)(await query.ExecuteScalarAsync(Cancel))! > 0);
    }

    // The limit

    // The record names the account, which the job has locked at that moment.
    [Fact]
    public async Task ARequestOverTheLimitIsRecordedAndChangesNoLink()
    {
        await SignUpAsync();
        for (var number = 0; number < 4; number++)
        {
            await AskAsync();
        }

        var newest = TokenIn((await EmailsAsync(4))[3]);
        await UntilAsync(async () =>
        {
            await using var data = _database.Open();
            return await data.SecurityRecords.AnyAsync(
                one => one.Type == SecurityRecordType.LimitReached
                    && data.Users.Any(account => account.Id == one.AccountId && account.NormalizedEmail == Normalized),
                Cancel);
        });
        Assert.Equal("valid", await StateAsync(newest));
        Assert.Equal(4, await StopAsync());
        Assert.Equal(4, (await LinksAsync()).Count);
    }
}
