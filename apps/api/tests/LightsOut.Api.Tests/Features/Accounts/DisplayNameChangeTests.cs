using System.Net.Http.Json;
using System.Text.Json;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using LightsOut.Api.Tests.Features.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests of changeDisplayName do not show: what happens at the same moment, in both
/// orders, and what is left after a failure. The database is shared, so each test has accounts and names
/// of its own.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class DisplayNameChangeTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private const string Password = "violet kettle orbit 9";

    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public DisplayNameChangeTests(TestDatabase database)
    {
        _database = database;
        _api = new TestApi(database.Port);
        _app = _api.WithEndpoints(_ => { });
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    private sealed record Player(Account Account, string Key, string OtherKey);

    private static string NewName() => $"Player{Guid.NewGuid():N}"[..20];

    /// <summary>A confirmed account with two sessions, and a name that is reserved through its address.</summary>
    private async Task<Player> SaveAsync(string? reserved = null)
    {
        var account = TestDatabase.NewAccount(NewName());
        account.EmailConfirmed = true;
        account.PasswordHash = await new Argon2idHasher(new SemaphoreSlim(1)).HashAsync(Password);
        await using var data = _database.Open();
        data.Users.Add(account);
        var sessions = new TestSessions(TimeProvider.System);
        var key = sessions.Add(data, account.Id, stayLoggedIn: false);
        var otherKey = sessions.Add(data, account.Id, stayLoggedIn: true);
        if (reserved is not null)
        {
            data.ReservedNames.Add(new ReservedName
            {
                AccountId = account.Id,
                NormalizedName = reserved.ToUpperInvariant(),
                ReservedAt = DateTimeOffset.UtcNow,
            });
        }

        await data.SaveChangesAsync(Cancel);
        return new(account, key, otherKey);
    }

    /// <summary>The result is "done", the code of the error or, for a wrong field, its code.</summary>
    private async Task<string> SendAsync(string path, object body, string? key = null)
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/v1/{path}", UriKind.Relative))
        {
            Content = JsonContent.Create(body),
        };
        if (key is not null)
        {
            request.Headers.Add("Cookie", $"session={key}");
        }

        using var response = await client.SendAsync(request, Cancel);
        Assert.True(response.Headers.CacheControl?.NoStore);
        if (response.IsSuccessStatusCode)
        {
            return "done";
        }

        var error = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        return error.TryGetProperty("errors", out var fields)
            ? fields.GetProperty("displayName")[0].GetString()!
            : error.GetProperty("code").GetString()!;
    }

    private Task<string> ChangeAsync(string key, string name) =>
        SendAsync("display-name-changes", new { displayName = name }, key);

    private Task<string> SignUpAsync(string email, string name) => SendAsync("accounts", new
    {
        email,
        password = Password,
        displayName = name,
        language = "en",
        isAtLeast16 = true,
        termsVersion = LegalVersions.Terms,
        privacyVersion = LegalVersions.Privacy,
    });

    /// <summary>Waits until this many queries wait for another transaction.</summary>
    private async Task UntilWaitingAsync(int number)
    {
        await using var data = _database.Open();
        for (var time = 0; await data.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE wait_event_type = 'Lock'
            """).SingleAsync(Cancel) != number; time++)
        {
            Assert.True(time < 500, $"There were never {number} queries that wait");
            await Task.Delay(20, Cancel);
        }
    }

    /// <summary>
    /// Starts both while another transaction has done <paramref name="hold"/>, the second one when the
    /// first one waits, and returns their answers.
    /// </summary>
    private async Task<(string First, string Second)> InOrderAsync(
        Func<AppDbContext, Task> hold, Func<Task<string>> first, Func<Task<string>> second)
    {
        await using var other = _database.Open();
        await using var transaction = await other.Database.BeginTransactionAsync(Cancel);
        await hold(other);
        var one = first();
        await UntilWaitingAsync(1);
        var two = second();
        await UntilWaitingAsync(2);
        await transaction.RollbackAsync(Cancel);
        return (await one, await two);
    }

    /// <summary>The name of the account, the one that is reserved through its address, and its recorded changes.</summary>
    private async Task<(string? Name, string? Reserved, int Changes)> StateAsync(Account account)
    {
        await using var data = _database.Open();
        return (
            await data.Users.Where(one => one.Id == account.Id).Select(one => one.UserName).SingleOrDefaultAsync(Cancel),
            await data.ReservedNames.Where(one => one.AccountId == account.Id)
                .Select(one => one.NormalizedName).SingleOrDefaultAsync(Cancel),
            await data.SecurityRecords.CountAsync(
                one => one.AccountId == account.Id && one.Type == SecurityRecordType.DisplayNameChanged, Cancel));
    }

    // One change

    [Fact]
    public async Task AChangeKeepsAnotherNameThatIsReservedThroughTheAddressAndLogsNoName()
    {
        var (reserved, name) = (NewName(), NewName());
        var player = await SaveAsync(reserved);

        Assert.Equal("done", await ChangeAsync(player.Key, name));

        Assert.Equal((name, reserved.ToUpperInvariant(), 1), await StateAsync(player.Account));
        Assert.NotEmpty(_api.Logs.Lines);
        Assert.All(_api.Logs.Lines, line => Assert.All([name, player.Account.UserName!], one =>
            Assert.DoesNotContain(one, line, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task TenInvalidNamesUseUpTheLimitForAValidOne()
    {
        var player = await SaveAsync();
        for (var attempt = 0; attempt < 10; attempt++)
        {
            Assert.Equal("invalid_characters", await ChangeAsync(player.Key, "   "));
        }

        Assert.Equal("too_many_requests", await ChangeAsync(player.Key, NewName()));

        Assert.Equal((player.Account.UserName, null, 0), await StateAsync(player.Account));
    }

    [Fact]
    public async Task AnErrorInTheLastStepChangesNothing()
    {
        var reserved = NewName();
        var player = await SaveAsync(reserved);
        await using var data = _database.Open();
        // It fails at the very end, when everything is written and only the commit is left.
        await data.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE 'refused'; END $$;
            CREATE CONSTRAINT TRIGGER refuse AFTER INSERT ON "SecurityRecords"
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION refuse()
            """, Cancel);
        try
        {
            Assert.Equal("internal_error", await ChangeAsync(player.Key, reserved));
        }
        finally
        {
            await data.Database.ExecuteSqlRawAsync("DROP FUNCTION refuse() CASCADE", Cancel);
        }

        Assert.Equal((player.Account.UserName, reserved.ToUpperInvariant(), 0), await StateAsync(player.Account));
    }

    // At the same moment

    [Fact]
    public async Task AChangeWaitsForASignUpWithTheNameAndThenFindsItTaken()
    {
        var player = await SaveAsync();
        var (name, email) = (NewName(), $"{Guid.NewGuid():N}@example.com");

        // The sign-up has the name and waits for its address.
        var answers = await InOrderAsync(
            data => data.LockTextAsync(TextLock.Address, email.ToUpperInvariant()),
            () => SignUpAsync(email, name),
            () => ChangeAsync(player.Key, name.ToLowerInvariant()));

        Assert.Equal(("done", "taken"), answers);
        Assert.Equal((player.Account.UserName, null, 0), await StateAsync(player.Account));
    }

    [Fact]
    public async Task ASignUpWaitsForAChangeToTheNameAndThenFindsItTaken()
    {
        var player = await SaveAsync();
        var name = NewName();

        // The change waits for its account. The sign-up can only wait for the name, so the change has it already.
        var answers = await InOrderAsync(
            data => data.LockAccountByIdAsync(player.Account.Id, Cancel),
            () => ChangeAsync(player.Key, name),
            () => SignUpAsync($"{Guid.NewGuid():N}@example.com", name.ToLowerInvariant()));

        Assert.Equal(("done", "taken"), answers);
        Assert.Equal((name, null, 1), await StateAsync(player.Account));
    }

    /// <summary>Someone signs up with the address of the player and the name that the player takes.</summary>
    [Theory]
    [InlineData(true, "done")]
    [InlineData(false, "taken")]
    public async Task ASignUpWithTheOwnAddressNeverKeepsTheNewNameReserved(bool signUpFirst, string signUpAnswer)
    {
        var player = await SaveAsync();
        var name = NewName();
        Task<string> Change() => ChangeAsync(player.Key, name);
        Task<string> SignUp() => SignUpAsync(player.Account.Email!, name);

        var answers = await InOrderAsync(
            data => data.LockAccountByIdAsync(player.Account.Id, Cancel),
            signUpFirst ? SignUp : Change,
            signUpFirst ? Change : SignUp);

        Assert.Equal(signUpFirst ? (signUpAnswer, "done") : ("done", signUpAnswer), answers);
        Assert.Equal((name, null, 1), await StateAsync(player.Account));
    }

    /// <summary>Both wait for the account, one behind the other. PostgreSQL gives it to them in this order.</summary>
    [Theory]
    [InlineData(true, "not_logged_in")]
    [InlineData(false, "done")]
    public async Task ADeletionAtTheSameMomentLeavesNoName(bool deletionFirst, string changeAnswer)
    {
        var player = await SaveAsync();
        var name = NewName();
        Task<string> Change() => ChangeAsync(player.Key, name);
        Task<string> Delete() => SendAsync("account-deletions", new { password = Password }, player.OtherKey);

        var answers = await InOrderAsync(
            data => data.LockAccountByIdAsync(player.Account.Id, Cancel),
            deletionFirst ? Delete : Change,
            deletionFirst ? Change : Delete);

        Assert.Equal(deletionFirst ? ("done", changeAnswer) : (changeAnswer, "done"), answers);
        Assert.Equal((null, null, 0), await StateAsync(player.Account));
        Assert.Equal("done", await SignUpAsync($"{Guid.NewGuid():N}@example.com", name));
        Assert.Equal("done", await SignUpAsync($"{Guid.NewGuid():N}@example.com", player.Account.UserName!));
    }
}
