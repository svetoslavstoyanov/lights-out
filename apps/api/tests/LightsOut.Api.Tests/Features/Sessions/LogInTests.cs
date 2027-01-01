using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using NSec.Cryptography;

namespace LightsOut.Api.Tests.Features.Sessions;

/// <summary>
/// What the acceptance tests of logIn do not show: a hash with old settings, and what may happen while the
/// password is checked.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class LogInTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string Password = "violet kettle orbit 9";
    private const string WrongPassword = "copper lantern river 4";

    // Less memory than today's settings.
    private const string OldSettings = "$argon2id$v=19$m=4882,t=2,p=1$";

    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public LogInTests(TestDatabase database)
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

    private static Task<string> HashAsync(string password) => new Argon2idHasher(new SemaphoreSlim(1)).HashAsync(password);

    /// <summary>A hash of the password from before the settings changed.</summary>
    private static string OldHash()
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = PasswordBasedKeyDerivationAlgorithm
            .Argon2id(new Argon2Parameters { DegreeOfParallelism = 1, MemorySize = 4882, NumberOfPasses = 2 })
            .DeriveBytes(Encoding.UTF8.GetBytes(Password), salt, 32);
        return OldSettings + $"{Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(hash).TrimEnd('=')}";
    }

    private async Task<string> StoredHashAsync(Account account)
    {
        await using var data = _database.Open();
        return (await data.Users.SingleAsync(one => one.Id == account.Id, Cancel)).PasswordHash!;
    }

    private async Task<Account> SaveAsync(bool confirmed = true, string? hash = null)
    {
        var account = TestDatabase.NewAccount();
        account.PasswordHash = hash ?? await HashAsync(Password);
        account.EmailConfirmed = confirmed;
        await ChangeAsync(async data =>
        {
            data.Users.Add(account);
            await data.SaveChangesAsync(Cancel);
        });
        return account;
    }

    private async Task ChangeAsync(Func<AppDbContext, Task> change)
    {
        await using var data = _database.Open();
        await change(data);
    }

    private static byte[] HashOf(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text));

    private async Task<int> SessionsAsync(Account account)
    {
        await using var data = _database.Open();
        return await data.Sessions.CountAsync(one => one.AccountId == account.Id, Cancel);
    }

    private async Task<int> AttemptsAsync(string email)
    {
        var hash = HashOf(email.ToUpperInvariant());
        await using var data = _database.Open();
        return (await data.LoginAttempts.SingleOrDefaultAsync(one => one.EmailHash == hash, Cancel))?.Attempts.Count ?? 0;
    }

    /// <summary>The key of the new session, or the code of the error.</summary>
    private static async Task<(string? Key, string? Code)> LogInAsync(
        WebApplicationFactory<Program> app, string email, string password, string? oldKey = null)
    {
        using var client = app.ConnectFrom("127.0.0.1", "192.0.2.1");
        if (oldKey is not null)
        {
            client.DefaultRequestHeaders.Add("Cookie", $"session={oldKey}");
        }

        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/sessions", UriKind.Relative), new { email, password, stayLoggedIn = false }, Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return (SetCookieHeaderValue.Parse(Assert.Single(response.Headers.GetValues("Set-Cookie"))).Value.Value, null);
        }

        Assert.False(response.Headers.Contains("Set-Cookie"));
        return (null, (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task ARefusedLoginLeavesTheSessionOfTheBrowser()
    {
        var player = await SaveAsync();
        var unconfirmed = await SaveAsync(confirmed: false);
        var (old, _) = await LogInAsync(_app, player.Email!, Password);

        Assert.Equal("invalid_credentials", (await LogInAsync(_app, unconfirmed.Email!, Password, old)).Code);
        for (var time = 0; time < 5; time++)
        {
            Assert.Equal("invalid_credentials", (await LogInAsync(_app, player.Email!, WrongPassword, old)).Code);
        }

        Assert.Equal("login_locked", (await LogInAsync(_app, player.Email!, Password, old)).Code);
        Assert.Equal(1, await SessionsAsync(player));
    }

    [Fact]
    public async Task OnlyALoginReplacesAHashWithOldSettings()
    {
        var old = OldHash();
        var player = await SaveAsync(hash: old);
        var unconfirmed = await SaveAsync(confirmed: false, hash: old);

        Assert.Equal("invalid_credentials", (await LogInAsync(_app, player.Email!, WrongPassword)).Code);
        // A new hash would take time that shows that the password was right.
        Assert.Equal("invalid_credentials", (await LogInAsync(_app, unconfirmed.Email!, Password)).Code);
        Assert.Equal(old, await StoredHashAsync(player));
        Assert.Equal(old, await StoredHashAsync(unconfirmed));

        Assert.NotNull((await LogInAsync(_app, player.Email!, Password)).Key);
        var renewed = await StoredHashAsync(player);
        Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", renewed, StringComparison.Ordinal);

        // The same password still works, and the new hash stays.
        Assert.NotNull((await LogInAsync(_app, player.Email!, Password)).Key);
        Assert.Equal(renewed, await StoredHashAsync(player));
    }

    /// <summary>
    /// Logs in to an API whose password check waits until <paramref name="meanwhile"/> has ended. The
    /// attempt is saved then, and nothing in the database may wait for the check.
    /// </summary>
    private async Task<string?> LogInDuringAsync(string email, string password, Func<Task> meanwhile)
    {
        using var places = new SemaphoreSlim(0);
        await using var app = _app.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(new Argon2idHasher(places))));
        var login = LogInAsync(app, email, password);
        for (var time = 0; await AttemptsAsync(email) == 0; time++)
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

        // Without an answer before a password was hashed, also for an address without an account.
        await Task.Delay(300, Cancel);
        Assert.False(login.IsCompleted);
        await meanwhile();
        places.Release();
        return (await login).Code;
    }

    [Theory]
    [InlineData("unknown", Password)]
    [InlineData("unconfirmed", Password)]
    [InlineData("confirmed", WrongPassword)]
    public async Task EveryFailedLoginWaitsForAPasswordCheck(string kind, string password)
    {
        var email = kind == "unknown"
            ? TestDatabase.NewAccount().Email!
            : (await SaveAsync(confirmed: kind == "confirmed")).Email!;

        Assert.Equal("invalid_credentials", await LogInDuringAsync(email, password, () => Task.CompletedTask));
        Assert.Equal(1, await AttemptsAsync(email));
    }

    [Theory]
    [InlineData("new password")]
    [InlineData("deleted")]
    public async Task TheOldPasswordStartsNoSessionAfterAChange(string change)
    {
        // A login with this hash also wants to replace it.
        var account = await SaveAsync(hash: OldHash());
        var newHash = await HashAsync(WrongPassword);

        var code = await LogInDuringAsync(account.Email!, Password, () => ChangeAsync(data =>
        {
            var row = data.Users.Where(one => one.Id == account.Id);
            return change == "deleted"
                ? row.ExecuteDeleteAsync(Cancel)
                : row.ExecuteUpdateAsync(set => set.SetProperty(one => one.PasswordHash, newHash), Cancel);
        }));

        Assert.Equal("invalid_credentials", code);
        Assert.Equal(0, await SessionsAsync(account));
        Assert.Equal(1, await AttemptsAsync(account.Email!));
        if (change == "new password")
        {
            Assert.Equal(newHash, await StoredHashAsync(account));
        }
    }
}
