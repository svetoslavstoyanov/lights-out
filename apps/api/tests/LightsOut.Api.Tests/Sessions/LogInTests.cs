using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightsOut.Api.Accounts;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Data;
using LightsOut.Api.Sessions;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using NSec.Cryptography;

namespace LightsOut.Api.Tests.Sessions;

/// <summary>
/// What the acceptance tests of logIn do not show, above all what may happen while the password is
/// checked. The steps of the lock itself are in LoginLockTests.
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

    /// <summary>The account of the session with this key, or null.</summary>
    private async Task<Guid?> SessionOfAsync(string key)
    {
        var hash = HashOf(key);
        await using var data = _database.Open();
        return (await data.Sessions.SingleOrDefaultAsync(one => one.KeyHash == hash, Cancel))?.AccountId;
    }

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
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/sessions", UriKind.Relative))
        {
            Content = JsonContent.Create(new { email, password, stayLoggedIn = false }),
        };
        if (oldKey is not null)
        {
            request.Headers.Add("Cookie", $"session={oldKey}");
        }

        using var response = await client.SendAsync(request, Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return (SetCookieHeaderValue.Parse(Assert.Single(response.Headers.GetValues("Set-Cookie"))).Value.Value, null);
        }

        Assert.False(response.Headers.Contains("Set-Cookie"));
        return (null, (await response.Content.ReadFromJsonAsync<JsonElement>(Cancel)).GetProperty("code").GetString());
    }

    // The old session of the browser

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALoginEndsOnlyTheSessionOfTheSameBrowser(bool samePlayer)
    {
        var first = await SaveAsync();
        var second = samePlayer ? first : await SaveAsync();
        var (old, _) = await LogInAsync(_app, first.Email!, Password);
        var (elsewhere, _) = await LogInAsync(_app, first.Email!, Password);

        var (key, _) = await LogInAsync(_app, second.Email!, Password, old);

        Assert.Null(await SessionOfAsync(old!));
        Assert.Equal(first.Id, await SessionOfAsync(elsewhere!));
        Assert.Equal(second.Id, await SessionOfAsync(key!));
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
        Assert.Equal(player.Id, await SessionOfAsync(old!));
    }

    [Fact]
    public async Task AMissingChoiceToStayLoggedInIsRequired()
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");

        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/sessions", UriKind.Relative), new { email = "a@example.com", password = Password }, Cancel);

        var error = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal("validation_failed", error.GetProperty("code").GetString());
        Assert.Equal("""{"stayLoggedIn":["required"]}""", error.GetProperty("errors").GetRawText());
    }

    // After the settings of the hash changed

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

    // While the password is checked

    /// <summary>
    /// Logs in <paramref name="times"/> times in an API whose password checks wait until
    /// <paramref name="meanwhile"/> has ended. Every attempt is saved then, and nothing in the
    /// database may wait for a check. After that, one password is checked or hashed at a time.
    /// </summary>
    private async Task<(string? Key, string? Code)[]> LogInDuringAsync(
        string email, string password, Func<Task> meanwhile, int times = 1)
    {
        using var places = new SemaphoreSlim(0);
        await using var app = _app.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(new Argon2idHasher(places))));
        var logins = Enumerable.Range(0, times).Select(_ => LogInAsync(app, email, password)).ToArray();
        for (var time = 0; await AttemptsAsync(email) < times; time++)
        {
            Assert.True(time < 400, "The attempts are not saved before the password is checked");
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
        Assert.DoesNotContain(logins, login => login.IsCompleted);
        await meanwhile();
        places.Release();
        return await Task.WhenAll(logins);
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

        var answers = await LogInDuringAsync(email, password, () => Task.CompletedTask);

        Assert.Equal("invalid_credentials", Assert.Single(answers).Code);
        Assert.Equal(1, await AttemptsAsync(email));
    }

    [Theory]
    [InlineData("new password")]
    [InlineData("deleted")]
    public async Task TheOldPasswordStartsNoSessionAfterAChange(string change)
    {
        var account = await SaveAsync();
        var newHash = await HashAsync(WrongPassword);

        var answers = await LogInDuringAsync(account.Email!, Password, () => ChangeAsync(data =>
        {
            var row = data.Users.Where(one => one.Id == account.Id);
            return change == "deleted"
                ? row.ExecuteDeleteAsync(Cancel)
                : row.ExecuteUpdateAsync(set => set.SetProperty(one => one.PasswordHash, newHash), Cancel);
        }));

        Assert.Equal("invalid_credentials", Assert.Single(answers).Code);
        Assert.Equal(0, await SessionsAsync(account));
        Assert.Equal(1, await AttemptsAsync(account.Email!));
    }

    [Fact]
    public async Task LoginsAtTheSameMomentAllSucceedWhenOneOfThemReplacesTheHash()
    {
        var account = await SaveAsync(hash: OldHash());

        // All check the old hash before the first of them can replace it.
        var answers = await LogInDuringAsync(account.Email!, Password, () => Task.CompletedTask, times: 3);

        Assert.All(answers, answer => Assert.NotNull(answer.Key));
        Assert.Equal(3, await SessionsAsync(account));
        Assert.Equal(0, await AttemptsAsync(account.Email!));
        Assert.StartsWith("$argon2id$v=19$m=19456,", await StoredHashAsync(account), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANewHashOfTheOldPasswordDoesNotReplaceANewPassword()
    {
        var account = await SaveAsync(hash: OldHash());
        var newHash = await HashAsync(WrongPassword);

        var answers = await LogInDuringAsync(account.Email!, Password, () => ChangeAsync(data =>
            data.Users.Where(one => one.Id == account.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(one => one.PasswordHash, newHash), Cancel)));

        Assert.Equal("invalid_credentials", Assert.Single(answers).Code);
        Assert.Equal(newHash, await StoredHashAsync(account));
        Assert.Equal(0, await SessionsAsync(account));
    }
}
