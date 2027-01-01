using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Features.Accounts.Services;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests of confirmEmail do not show, above all what may happen while the
/// password is checked. The steps of the lock itself are in LoginLockTests.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class EmailConfirmationTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string Password = "violet kettle orbit 9";
    private const string WrongPassword = "copper lantern river 4";

    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public EmailConfirmationTests(TestDatabase database)
    {
        _database = database;
        _api = new TestApi(database.Port);
        _app = _api.WithEndpoints(_ => { }, _clock);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    private async Task<(Account Account, string Token)> SaveAsync()
    {
        var account = TestDatabase.NewAccount();
        account.PasswordHash = await new Argon2idHasher(new SemaphoreSlim(1)).HashAsync(Password);
        await using var data = _database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
        var link = await new EmailLinks(_clock).AddAsync(data, account.Id, EmailLinkPurpose.ConfirmEmail, Cancel);
        return (account, link.Token);
    }

    /// <summary>The result is "confirmed" or the code of the error.</summary>
    private static async Task<string> ConfirmAsync(WebApplicationFactory<Program> app, string token, string password)
    {
        using var client = app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/email-confirmations", UriKind.Relative), new { token, password }, Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return response.StatusCode == HttpStatusCode.NoContent
            ? "confirmed"
            : (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("code").GetString()!;
    }

    private async Task<Account?> ReadAsync(Account account)
    {
        await using var data = _database.Open();
        return await data.Users.SingleOrDefaultAsync(one => one.Id == account.Id, Cancel);
    }

    private async Task<int> AttemptsAsync(Account account)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(account.NormalizedEmail!));
        await using var data = _database.Open();
        return (await data.LoginAttempts.SingleOrDefaultAsync(one => one.EmailHash == hash, Cancel))?.Attempts.Count ?? 0;
    }

    private async Task<List<SecurityRecordType>> RecordsAsync(Account account)
    {
        await using var data = _database.Open();
        return await data.SecurityRecords.Where(one => one.AccountId == account.Id)
            .OrderBy(one => one.Id).Select(one => one.Type).ToListAsync(Cancel);
    }

    [Fact]
    public async Task Of20WrongPasswordsAtTheSameMomentOnly5AreChecked()
    {
        var (account, token) = await SaveAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => ConfirmAsync(_app, token, WrongPassword)));

        Assert.Equal(5, answers.Count(answer => answer == "wrong_password"));
        Assert.Equal(15, answers.Count(answer => answer == "login_locked"));
        var records = await RecordsAsync(account);
        Assert.Equal(5, records.Count(type => type == SecurityRecordType.LoginFailed));
        Assert.Single(records, type => type == SecurityRecordType.LoginLocked);
        Assert.Equal("login_locked", await ConfirmAsync(_app, token, Password));
        Assert.False((await ReadAsync(account))!.EmailConfirmed);
    }

    [Fact]
    public async Task ALinkThatDoesNotWorkIsNotAnAttempt()
    {
        var (account, token) = await SaveAsync();
        _clock.Advance(TimeSpan.FromHours(24));

        for (var time = 0; time < 6; time++)
        {
            Assert.Equal("link_expired", await ConfirmAsync(_app, token, WrongPassword));
        }

        Assert.Equal(0, await AttemptsAsync(account));
        Assert.Empty(await RecordsAsync(account));
    }

    [Fact]
    public async Task ConfirmingCountsTowardsTheLoginsOfAConnection()
    {
        await using var app = _api.WithEndpoints(_ => { }, _clock, ("LIMIT_LOGINS", "2"));
        var (_, token) = await SaveAsync();

        Assert.Equal("wrong_password", await ConfirmAsync(app, token, WrongPassword));
        Assert.Equal("wrong_password", await ConfirmAsync(app, token, WrongPassword));
        Assert.Equal("too_many_requests", await ConfirmAsync(app, token, Password));
    }

    [Fact]
    public async Task NoLogLineHasTheTokenThePasswordOrTheAddress()
    {
        var (account, token) = await SaveAsync();

        Assert.Equal("wrong_password", await ConfirmAsync(_app, token, WrongPassword));
        Assert.Equal("confirmed", await ConfirmAsync(_app, token, Password));

        Assert.NotEmpty(_api.Logs.Lines);
        Assert.All(_api.Logs.Lines, line =>
        {
            Assert.DoesNotContain(token, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Password, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(WrongPassword, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(account.Email!, line, StringComparison.OrdinalIgnoreCase);
        });
    }

    // While the password is checked

    /// <summary>
    /// Confirms in an API whose password check waits until <paramref name="meanwhile"/> has ended. The
    /// attempt is saved then, and nothing in the database may wait for the check.
    /// </summary>
    private async Task<string> ConfirmDuringAsync(Account account, string token, string password, Func<Task> meanwhile)
    {
        using var places = new SemaphoreSlim(0);
        await using var app = _app.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(new Argon2idHasher(places))));
        var before = await AttemptsAsync(account);
        var confirming = ConfirmAsync(app, token, password);
        for (var time = 0; await AttemptsAsync(account) == before; time++)
        {
            Assert.True(time < 400, "The attempt is not saved before the password is checked");
            await Task.Delay(50, Cancel);
        }

        await using (var data = _database.Open())
        {
            // An open transaction would keep its locks and one of the few connections.
            Assert.Equal(0, await data.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE state LIKE 'idle in transaction%'
                """).SingleAsync(Cancel));
        }

        await meanwhile();
        places.Release();
        return await confirming;
    }

    private async Task ChangeAsync(Func<AppDbContext, Task> change)
    {
        await using var data = _database.Open();
        await change(data);
    }

    [Fact]
    public async Task TheOldPasswordDoesNotConfirmANewSignUp()
    {
        var (account, token) = await SaveAsync();

        var answer = await ConfirmDuringAsync(account, token, Password, async () =>
        {
            using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.2");
            using var signUp = await client.PostAsJsonAsync(new Uri("/api/v1/accounts", UriKind.Relative), new
            {
                email = account.Email,
                password = WrongPassword,
                displayName = $"p{Guid.NewGuid():N}"[..20],
                language = "en",
                isAtLeast16 = true,
                termsVersion = LegalVersions.Terms,
                privacyVersion = LegalVersions.Privacy,
            }, Cancel);
            Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
        });

        Assert.Equal("link_replaced", answer);
        Assert.False((await ReadAsync(account))!.EmailConfirmed);
        Assert.DoesNotContain(SecurityRecordType.EmailConfirmed, await RecordsAsync(account));
        // It was not the password of the account any more, so the attempt still counts.
        Assert.Equal(1, await AttemptsAsync(account));
    }

    [Theory]
    [InlineData("used", "link_used")]
    [InlineData("replaced", "link_replaced")]
    [InlineData("expired", "link_expired")]
    [InlineData("deleted", "link_unknown")]
    public async Task ALinkThatStopsWorkingMeanwhileConfirmsNothing(string change, string code)
    {
        var (account, token) = await SaveAsync();

        var answer = await ConfirmDuringAsync(account, token, Password, () => ChangeAsync(data =>
        {
            var now = _clock.GetUtcNow();
            var links = data.EmailLinks.Where(link => link.AccountId == account.Id);
            switch (change)
            {
                case "used":
                    return links.ExecuteUpdateAsync(set => set.SetProperty(link => link.UsedAt, now), Cancel);
                case "replaced":
                    return links.ExecuteUpdateAsync(set => set.SetProperty(link => link.ReplacedAt, now), Cancel);
                case "expired":
                    _clock.Advance(TimeSpan.FromHours(24));
                    return Task.CompletedTask;
                default:
                    // With its links.
                    return data.Users.Where(one => one.Id == account.Id).ExecuteDeleteAsync(Cancel);
            }
        }));

        Assert.Equal(code, answer);
        Assert.NotEqual(true, (await ReadAsync(account))?.EmailConfirmed);
        // The password was right, so only the attempt for an account that is gone still counts.
        Assert.Equal(change == "deleted" ? 1 : 0, await AttemptsAsync(account));
    }

    [Fact]
    public async Task AWrongPasswordForAnAccountThatIsDeletedMeanwhileIsStillWrong()
    {
        var (account, token) = await SaveAsync();

        var answer = await ConfirmDuringAsync(account, token, WrongPassword, () => ChangeAsync(data =>
            data.Users.Where(one => one.Id == account.Id).ExecuteDeleteAsync(Cancel)));

        Assert.Equal("wrong_password", answer);
    }
}
