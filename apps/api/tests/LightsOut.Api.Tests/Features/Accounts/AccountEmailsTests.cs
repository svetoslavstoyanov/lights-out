using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Tests.Common.Email;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests do not show of the emails about accounts: a failed try, a slow mail server and
/// the limits of the last email. The mail server of these tests can hold an email back.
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

    private async Task PostAsync(string path, object body)
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var response = await client.PostAsJsonAsync(new Uri(path, UriKind.Relative), body, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    private Task SignUpAsync() => PostAsync("/api/v1/accounts", new
    {
        email = _email,
        password = "violet kettle orbit 9",
        displayName = $"p{Guid.NewGuid():N}"[..20],
        language = "en",
        isAtLeast16 = true,
        termsVersion = LegalVersions.Terms,
        privacyVersion = LegalVersions.Privacy,
    });

    private Task AskAsync() => PostAsync("/api/v1/confirmation-emails", new { email = _email });

    private Task AskForResetAsync() => PostAsync("/api/v1/password-reset-emails", new { email = _email });

    private async Task<string> StateAsync(string token)
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/email-link-checks", UriKind.Relative), new { token, purpose = "confirmEmail" }, Cancel);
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

    private Task UntilAcceptedAsync(int count) => UntilAsync(() => _server.Accepted.Count >= count);

    /// <summary>The newest email, once there are this many.</summary>
    private async Task<MimeMessage> EmailAsync(int count)
    {
        await UntilAcceptedAsync(count);
        using var raw = new MemoryStream(Encoding.UTF8.GetBytes(_server.Accepted.Last().Raw));
        return MimeMessage.Load(raw, Cancel);
    }

    private async Task<string> TokenAsync(int count)
    {
        using var message = await EmailAsync(count);
        return Regex.Match(
            message.TextBody!, @"^http://web\.test/confirm-email\?token=([0-9a-f]{64})\r?$", RegexOptions.Multiline).Groups[1].Value;
    }

    private async Task<List<EmailLink>> LinksAsync()
    {
        await using var data = _database.Open();
        return await data.EmailLinks.Where(link => data.Users.Any(one => one.Id == link.AccountId && one.NormalizedEmail == Normalized))
            .OrderBy(link => link.CreatedAt).ToListAsync(Cancel);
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

    [Fact]
    public async Task AFailedTryLeavesOnlyTheOlderLinkAndTheNextTryMakesANewOne()
    {
        await SignUpAsync();
        var first = await TokenAsync(1);
        List<EmailLink> during = [];

        await WhileSendingAsync(AskAsync, async () => during = await LinksAsync(), "451 Later");

        Assert.Equal(2, during.Count);
        Assert.Equal("valid", await StateAsync(first));
        var left = Assert.Single(await LinksAsync());
        _clock.Advance(TimeSpan.FromSeconds(10));
        var second = await TokenAsync(2);
        await UntilAsync(async () => await StateAsync(first) == "replaced");
        Assert.Equal("valid", await StateAsync(second));
        var newest = Assert.Single(await LinksAsync(), link => link.Id != left.Id);
        Assert.DoesNotContain(during, link => link.Id == newest.Id);
    }

    // Nothing in the database may wait for the mail server.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheAccountIsFreeWhileAnEmailAfterAResetRequestIsSent(bool confirmed)
    {
        await SignUpAsync();
        await UntilAcceptedAsync(1);
        if (confirmed)
        {
            await using var data = _database.Open();
            await data.Users.Where(one => one.NormalizedEmail == Normalized)
                .ExecuteUpdateAsync(set => set.SetProperty(one => one.EmailConfirmed, true), Cancel);
        }

        await WhileSendingAsync(AskForResetAsync, async () =>
        {
            await using var data = _database.Open();
            await data.Users.FromSql($"""SELECT * FROM "Accounts" WHERE "NormalizedEmail" = {Normalized} FOR UPDATE NOWAIT""")
                .SingleAsync(Cancel);
        });
    }

    [Fact]
    public async Task ANoticeThatWaitsNeverReachesANewAccountWithTheSameAddress()
    {
        var account = TestDatabase.NewAccount(email: _email);
        await using var data = _database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
        _server.Answer = _ => "451 Later";
        _app.Services.GetRequiredService<IAccountEmails>().AddPasswordChanged(account.Id, IPAddress.Loopback);
        await UntilAsync(() => _clock.Waits.Contains(TimeSpan.FromSeconds(10)));

        data.Users.Remove(account);
        await data.SaveChangesAsync(Cancel);
        data.Users.Add(TestDatabase.NewAccount(email: _email));
        await data.SaveChangesAsync(Cancel);
        _server.Answer = _ => "250 OK";
        // A stop runs the try that waits.
        await _app.DisposeAsync();

        Assert.Single(_server.Tries);
        Assert.Empty(_server.Accepted);
    }

    // No account has the address in these tests, as after a real deletion.
    private void AddAccountDeleted(string language = "en") =>
        _app.Services.GetRequiredService<IAccountEmails>().AddAccountDeleted(_email, language);

    [Fact]
    public async Task TheFinalEmailIsInTheLanguageOfTheAccount()
    {
        AddAccountDeleted("en-XA");

        using var email = await EmailAsync(1);
        Assert.Equal("Ýööúúŕ ááććööúúńţ ŵááš ďééĺééţééď", email.Subject);
    }

    [Fact]
    public async Task TheFinalEmailIsTriedThreeTimesAndNoLogLineHasItsAddress()
    {
        _server.Answer = to => $"451 <{to}> is busy";

        AddAccountDeleted();
        // A stop does not wait between the tries.
        await _app.DisposeAsync();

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
        await UntilAcceptedAsync(1);
        Assert.All(all, limit => Assert.True(limit.TryEnter(Normalized, out _)));
        Assert.All(all, limit => Assert.False(limit.TryEnter(Normalized, out _)));

        AddAccountDeleted();
        await UntilAcceptedAsync(2);
    }
}
