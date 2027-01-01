using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests of signUp do not show. The database is shared, so each test has
/// addresses and names of its own.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class SignUpTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private static readonly IPAddress Visitor = IPAddress.Parse("192.0.2.1");

    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public SignUpTests(TestDatabase database)
    {
        _database = database;
        _api = new TestApi(database.Port);
        _app = _api.WithEndpoints(_ => { }, _clock, ("LIMIT_SIGN_UPS", "1000"));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    private static string NewName() => $"p{Guid.NewGuid():N}"[..20];

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private static JsonObject Request(string email, string name) => new()
    {
        ["email"] = email,
        ["password"] = "violet kettle orbit 9",
        ["displayName"] = name,
        ["language"] = "en",
        ["isAtLeast16"] = true,
        ["termsVersion"] = LegalVersions.Terms,
        ["privacyVersion"] = LegalVersions.Privacy,
    };

    /// <summary>Sends a sign-up. The result is "accepted", or the wrong fields as JSON, or the code of the error.</summary>
    private async Task<string> SignUpAsync(string request)
    {
        using var client = _app.ConnectFrom("127.0.0.1", Visitor.ToString());
        using var content = new StringContent(request, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(new Uri("/api/v1/accounts", UriKind.Relative), content, Cancel);
        var body = await response.Content.ReadAsStringAsync(Cancel);
        if (response.StatusCode == HttpStatusCode.Accepted)
        {
            return "accepted";
        }

        var error = JsonElement.Parse(body);
        return error.TryGetProperty("errors", out var fields) ? fields.GetRawText() : error.GetProperty("code").GetString()!;
    }

    private Task<string> SignUpAsync(string email, string name) => SignUpAsync(Request(email, name).ToJsonString());

    private const string Taken = """{"displayName":["taken"]}""";

    private async Task<Account> SaveConfirmedAsync()
    {
        var account = TestDatabase.NewAccount();
        account.EmailConfirmed = true;
        await using var data = _database.Open();
        data.Users.Add(account);
        await data.SaveChangesAsync(Cancel);
        return account;
    }

    private async Task<Account?> AccountAsync(string email)
    {
        await using var data = _database.Open();
        var normalized = email.ToUpperInvariant();
        return await data.Users.SingleOrDefaultAsync(one => one.NormalizedEmail == normalized, Cancel);
    }

    private async Task<ReservedName?> ReservedAsync(Account account)
    {
        await using var data = _database.Open();
        return await data.ReservedNames.SingleOrDefaultAsync(one => one.AccountId == account.Id, Cancel);
    }

    private async Task<List<SecurityRecordType>> RecordsAsync(Guid account)
    {
        await using var data = _database.Open();
        return await data.SecurityRecords.Where(one => one.AccountId == account)
            .OrderBy(one => one.Id).Select(one => one.Type).ToListAsync(Cancel);
    }

    // The fields

    [Theory]
    [InlineData("password", "kurz-ü", """{"password":["too_short","invalid_characters"]}""")]
    [InlineData("displayName", "-", """{"displayName":["too_short","invalid_characters"]}""")]
    // Only a password of nothing but spaces counts as missing.
    [InlineData("displayName", "    ", """{"displayName":["invalid_characters"]}""")]
    [InlineData("termsVersion", " ", """{"termsVersion":["outdated"]}""")]
    [InlineData("email", "  ", """{"email":["required"]}""")]
    [InlineData("email", "two words@example.com", """{"email":["invalid_email"]}""")]
    [InlineData("email", "player@example.com\n", """{"email":["invalid_email"]}""")]
    public async Task AFieldHasEveryCodeThatApplies(string field, string value, string expected)
    {
        var request = Request(NewEmail(), NewName());
        request[field] = value;

        Assert.Equal(expected, await SignUpAsync(request.ToJsonString()));
    }

    // Half of a character that UTF-16 writes in two parts. PostgreSQL cannot store it.
    [Fact]
    public async Task ABrokenCharacterIsABadRequest() =>
        Assert.Equal(
            "bad_request",
            await SignUpAsync(Request("name@example.com", NewName()).ToJsonString().Replace("name@", "\\ud800@", StringComparison.Ordinal)));

    // This letter becomes two in the form that is compared, so 254 of them would not fit into the column.
    [Fact]
    public async Task TheLengthOfAnAddressIsThatOfItsNormalForm() =>
        Assert.Equal(
            """{"email":["too_long"]}""",
            await SignUpAsync($"{new string('\u0958', 200)}@example.com", NewName()));

    // A new, an unconfirmed and a confirmed address

    [Fact]
    public async Task ANewSignUpReplacesTheWholeUnconfirmedAccountAndItsLinks()
    {
        var email = NewEmail();
        Assert.Equal("accepted", await SignUpAsync(email, NewName()));
        var first = (await AccountAsync(email))!;
        // The emails have links too, for a moment, because no mail server answers here.
        var link = Guid.NewGuid();
        await using (var data = _database.Open())
        {
            data.EmailLinks.Add(new EmailLink
            {
                Id = link,
                AccountId = first.Id,
                Purpose = EmailLinkPurpose.ConfirmEmail,
                TokenHash = Guid.NewGuid().ToByteArray(),
                CreatedAt = _clock.GetUtcNow(),
                ExpiresAt = _clock.GetUtcNow().AddHours(24),
            });
            await data.SaveChangesAsync(Cancel);
        }

        _clock.Advance(TimeSpan.FromDays(1));
        var name = NewName();
        var request = Request(email.ToUpperInvariant(), name);
        request["language"] = "en-XA";
        Assert.Equal("accepted", await SignUpAsync(request.ToJsonString()));

        var second = (await AccountAsync(email))!;
        Assert.Equal(
            (first.Id, name, name.ToUpperInvariant(), email.ToUpperInvariant(), "en-XA"),
            (second.Id, second.UserName, second.NormalizedUserName, second.Email, second.Language));
        Assert.Equal((_clock.GetUtcNow(), _clock.GetUtcNow()), (second.SignedUpAt, second.TermsAcceptedAt));
        Assert.StartsWith("$argon2id$", second.PasswordHash, StringComparison.Ordinal);
        Assert.NotEqual(first.PasswordHash, second.PasswordHash);
        Assert.Equal([SecurityRecordType.SignedUp, SecurityRecordType.SignedUp], await RecordsAsync(first.Id));
        await using var after = _database.Open();
        Assert.Equal(_clock.GetUtcNow(), (await after.EmailLinks.SingleAsync(one => one.Id == link, Cancel)).ReplacedAt);
    }

    [Fact]
    public async Task AConfirmedAccountKeepsEverythingAndItsAddressHoldsOnlyTheLatestName()
    {
        var owner = await SaveConfirmedAsync();
        var (first, second) = (NewName(), NewName());

        Assert.Equal("accepted", await SignUpAsync(owner.Email!, first));
        Assert.Equal(Taken, await SignUpAsync(NewEmail(), first.ToUpperInvariant()));
        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal("accepted", await SignUpAsync(owner.Email!.ToUpperInvariant(), first));
        Assert.Equal(_clock.GetUtcNow(), (await ReservedAsync(owner))!.ReservedAt);
        Assert.Equal("accepted", await SignUpAsync(owner.Email!, second));
        Assert.Equal("accepted", await SignUpAsync(NewEmail(), first));
        Assert.Equal(Taken, await SignUpAsync(NewEmail(), second));
        Assert.Equal(Taken, await SignUpAsync(owner.Email!, owner.UserName!));

        Assert.Equal(second.ToUpperInvariant(), (await ReservedAsync(owner))!.NormalizedName);
        var stored = (await AccountAsync(owner.Email!))!;
        Assert.Equal(
            (owner.UserName, owner.PasswordHash, owner.ConcurrencyStamp, true),
            (stored.UserName, stored.PasswordHash, stored.ConcurrencyStamp, stored.EmailConfirmed));
        Assert.Empty(await RecordsAsync(owner.Id));
    }

    // The limit of the address

    [Fact]
    public async Task ATakenNameTakesNoPlaceAndComesAlsoOverTheLimit()
    {
        var holder = await SaveConfirmedAsync();
        foreach (var email in new[] { NewEmail(), (await SaveConfirmedAsync()).Email! })
        {
            for (var time = 0; time < 5; time++)
            {
                Assert.Equal(Taken, await SignUpAsync(email, holder.UserName!));
            }

            for (var time = 0; time < 3; time++)
            {
                Assert.Equal("accepted", await SignUpAsync(email, NewName()));
            }

            var refused = NewName();
            Assert.Equal("accepted", await SignUpAsync(email, refused));
            Assert.Equal(Taken, await SignUpAsync(email, holder.UserName!));
            // The one over the limit holds no name.
            Assert.Equal("accepted", await SignUpAsync(NewEmail(), refused));
            // Each address has one record of the limit, with its account.
            Assert.Single(await RecordsAsync((await AccountAsync(email))!.Id), SecurityRecordType.LimitReached);
        }
    }

    // The name and the address are locked in the database

    [Fact]
    public async Task PeopleWhoTakeOneNameAtTheSameMomentWaitForEachOther()
    {
        var owners = new List<string>();
        for (var number = 0; number < 5; number++)
        {
            owners.Add((await SaveConfirmedAsync()).Email!);
        }

        // Not more often than the limit of an address allows.
        for (var round = 0; round < 3; round++)
        {
            var name = NewName();
            var addresses = owners.Concat(Enumerable.Range(0, 5).Select(_ => NewEmail()));

            var answers = await Task.WhenAll(addresses.Select((email, number) =>
                SignUpAsync(email, number % 2 == 0 ? name : name.ToUpperInvariant())));

            Assert.Single(answers, answer => answer == "accepted");
            Assert.All(answers.Where(answer => answer != "accepted"), answer => Assert.Equal(Taken, answer));
        }
    }

    // Two names and two addresses in every combination would block each other without one order of the locks.
    [Fact]
    public async Task SignUpsThatShareNamesAndAddressesNeverFail()
    {
        for (var round = 0; round < 5; round++)
        {
            string[] names = [NewName(), NewName()];
            string[] addresses = [NewEmail(), (await SaveConfirmedAsync()).Email!];

            var answers = await Task.WhenAll(Enumerable.Range(0, 16).Select(number =>
                SignUpAsync(addresses[number % 2], names[number / 2 % 2])));

            Assert.All(answers, answer => Assert.Contains(answer, new[] { "accepted", Taken }));
        }
    }

    [Fact]
    public async Task ASignUpThatFailsLeavesNothingBehindAndFreesItsLocks()
    {
        var email = NewEmail();
        var name = NewName();
        await using (var data = _database.Open())
        {
            // The last change of a sign-up fails, after the account was written.
            await data.Database.ExecuteSqlRawAsync(
                """
                CREATE FUNCTION refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE 'refused'; END $$;
                CREATE TRIGGER refuse BEFORE UPDATE ON "EmailLinks" FOR EACH STATEMENT EXECUTE FUNCTION refuse();
                """,
                Cancel);
            try
            {
                Assert.Equal("internal_error", await SignUpAsync(email, name));
            }
            finally
            {
                await data.Database.ExecuteSqlRawAsync("DROP FUNCTION refuse CASCADE", Cancel);
            }
        }

        Assert.Null(await AccountAsync(email));
        Assert.Equal("accepted", await SignUpAsync(NewEmail(), name));
        Assert.Equal("accepted", await SignUpAsync(email, NewName()));
        // Only its place in the limit is gone, so 1 of 3 is left.
        var limit = _app.Services.GetRequiredService<EmailLimits>().SignUps;
        Assert.True(limit.TryEnter(email.ToUpperInvariant(), out _));
        Assert.False(limit.TryEnter(email.ToUpperInvariant(), out _));
        Assert.All(_api.Logs.Lines, line =>
        {
            Assert.DoesNotContain(email, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(name, line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("violet kettle", line, StringComparison.OrdinalIgnoreCase);
        });
    }

    // Someone confirms the address while a sign-up for it is on its way.
    [Fact]
    public async Task ASignUpWaitsForAChangeOfItsAccountAndThenSeesIt()
    {
        var email = NewEmail();
        Assert.Equal("accepted", await SignUpAsync(email, NewName()));
        var before = (await AccountAsync(email))!;
        await using var data = _database.Open();
        await using var confirming = await data.Database.BeginTransactionAsync(Cancel);
        await data.Users.Where(one => one.Id == before.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.EmailConfirmed, true), Cancel);

        var signUp = SignUpAsync(email, NewName());
        await UntilOneWaitsAsync();
        await confirming.CommitAsync(Cancel);

        Assert.Equal("accepted", await signUp);
        var after = (await AccountAsync(email))!;
        Assert.Equal((before.UserName, before.PasswordHash), (after.UserName, after.PasswordHash));
        Assert.NotNull(await ReservedAsync(after));
    }

    // The cleanup deletes the name that the address holds while a sign-up for it is on its way.
    [Fact]
    public async Task ASignUpHoldsItsNameAlsoWhenTheCleanupDeletesTheOldOneMeanwhile()
    {
        var owner = await SaveConfirmedAsync();
        Assert.Equal("accepted", await SignUpAsync(owner.Email!, NewName()));
        var name = NewName();
        await using var data = _database.Open();
        await using var cleanup = await data.Database.BeginTransactionAsync(Cancel);
        await data.ReservedNames.Where(one => one.AccountId == owner.Id).ExecuteDeleteAsync(Cancel);

        var signUp = SignUpAsync(owner.Email!, name);
        await UntilOneWaitsAsync();
        await cleanup.CommitAsync(Cancel);

        Assert.Equal("accepted", await signUp);
        Assert.Equal(name.ToUpperInvariant(), (await ReservedAsync(owner))!.NormalizedName);
    }

    private async Task UntilOneWaitsAsync()
    {
        await using var connection = new NpgsqlConnection(_database.Open().Database.GetConnectionString());
        await connection.OpenAsync(Cancel);
        await using var query = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE NOT granted", connection);
        for (var time = 0; (long)(await query.ExecuteScalarAsync(Cancel))! == 0; time++)
        {
            Assert.True(time < 400, "Nothing waits");
            await Task.Delay(50, Cancel);
        }
    }
}
