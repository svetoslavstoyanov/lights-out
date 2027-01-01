using System.Diagnostics;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// Specs/004, FR-007: an action that changes several tables happens completely or not at all. The
/// database refuses one kind of change after the other, each only at the end of its transaction. So
/// what the action saved in another transaction before it would stay, and the test sees it.
/// </summary>
[Trait("Needs", "Docker")]
public class AllOrNothingTests(TestServices services)
{
    private const string AnyPassword = "not-the-password-of-sign-up";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>One request that changes several tables.</summary>
    /// <param name="ChecksPassword">It counts as a login attempt, which stays when the rest is undone.</param>
    private sealed record Change(string Path, object? Body, string? Cookie = null, string Method = "POST", bool ChecksPassword = false);

    [Theory(DisplayName = "004 FR-007 an action that fails at any of its changes leaves nothing changed and sends no email")]
    [InlineData("sign up", "INSERT Accounts", "INSERT SecurityRecords")]
    [InlineData("sign up again", "UPDATE Accounts", "UPDATE EmailLinks", "INSERT SecurityRecords")]
    [InlineData("sign up with a confirmed address", "INSERT ReservedNames")]
    [InlineData("confirm", "UPDATE EmailLinks", "UPDATE Accounts", "DELETE LoginAttempts", "INSERT SecurityRecords")]
    [InlineData("log in", "DELETE Sessions", "INSERT Sessions", "DELETE LoginAttempts", "INSERT SecurityRecords")]
    [InlineData("log out", "DELETE Sessions", "INSERT SecurityRecords")]
    [InlineData("reset", "UPDATE EmailLinks", "UPDATE Accounts", "DELETE Sessions", "DELETE LoginAttempts", "INSERT SecurityRecords")]
    [InlineData("change the name", "UPDATE Accounts", "DELETE ReservedNames", "INSERT SecurityRecords")]
    [InlineData("change the password", "DELETE Sessions", "INSERT Sessions", "UPDATE Accounts", "UPDATE EmailLinks", "DELETE LoginAttempts", "INSERT SecurityRecords")]
    [InlineData("delete", "DELETE Accounts", "INSERT DeletedAccounts", "DELETE LoginAttempts", "INSERT SecurityRecords")]
    public async Task AFailedActionChangesNothing(string action, params string[] changes)
    {
        var logs = new LogLines();
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "100" },
            all => all.AddSingleton<ILoggerProvider>(logs));
        await ExecuteAsync(
            host,
            """
            CREATE FUNCTION refuse_change() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN RAISE EXCEPTION 'the test refuses this change'; END $$;
            """);
        var emails = new List<(string Address, int Count)>();

        foreach (var change in changes)
        {
            var (kind, table) = (change.Split(' ')[0], change.Split(' ')[1]);
            var player = SignUpDetails.New();
            var request = await PrepareAsync(host, action, player);
            emails.Add((player.Email, (await host.Mail.ToAsync(player.Email)).Count));
            var before = await AllRowsAsync(host);
            var attempts = await AttemptsAsync(host);
            await ExecuteAsync(
                host,
                $"""
                CREATE CONSTRAINT TRIGGER refuse_change AFTER {kind} ON "{table}"
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION refuse_change();
                """);

            var failed = await SendAsync(host, request);

            // No cookie is set or removed either.
            Assert.Equal($"{change}: 500", $"{change}: {failed.Status}");
            Assert.DoesNotContain("Set-Cookie", failed.Text, StringComparison.Ordinal);
            Assert.EndsWith("""{"status":500,"code":"internal_error","traceId":"*"}""", failed.Text, StringComparison.Ordinal);
            Assert.Equal(before, await AllRowsAsync(host));
            Assert.Equal(attempts + (request.ChecksPassword ? 1 : 0), await AttemptsAsync(host));
            Assert.Equal($"{request.Method} {request.Path} 500", (await logs.RequestAsync(failed.TraceId)).Request);
            var problem = Assert.Single(logs.ProblemsOf(failed.TraceId));
            Assert.Equal((LogLevel.Error, "LogFailure"), (problem.Level, problem.Event));
            Assert.StartsWith($"Unexpected failure, trace ID {failed.TraceId}: ", problem.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("the test refuses", problem.Text, StringComparison.Ordinal);

            // It was only the refused change that stopped it.
            await ExecuteAsync(host, $"""DROP TRIGGER refuse_change ON "{table}";""");
            if (change == changes[^1])
            {
                var done = await SendAsync(host, request);
                Assert.InRange(done.Status, 200, 299);
                Assert.NotEqual(before, await AllRowsAsync(host));
                // The email of the one that worked.
                emails.RemoveAt(emails.Count - 1);
            }
        }

        // A normal stop first sends what waits.
        await host.DisposeAsync();
        foreach (var (address, count) in emails)
        {
            Assert.Equal(count, (await host.Mail.ToAsync(address)).Count);
        }
    }

    /// <summary>Makes a player with something in every table that the action changes.</summary>
    private static async Task<Change> PrepareAsync(TestHost host, string action, SignUpDetails player)
    {
        if (action == "sign up")
        {
            return new("/api/v1/accounts", SignUpCalls.Request(player));
        }

        var token = (await host.SignUpAndWaitForEmailAsync(player)).TokenFor(AccountRequests.ConfirmEmailPage);
        if (action == "sign up again")
        {
            return new("/api/v1/accounts", SignUpCalls.Request(SignUpDetails.New(player.Email)));
        }

        if (action == "confirm")
        {
            await FailLoginAsync(host, player);
            return new("/api/v1/email-confirmations", new { token, password = player.Password }, ChecksPassword: true);
        }

        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(token, player.Password);
        await confirmed.AssertNoContentAsync();
        // Its name is reserved through the address.
        var reserved = SignUpDetails.New(player.Email);
        using var again = await client.SignUpAsync(reserved);
        await SignUpCalls.AssertAcceptedAsync(again);
        await host.Mail.WaitForAsync(player.Email, 2);
        if (action == "sign up with a confirmed address")
        {
            return new("/api/v1/accounts", SignUpCalls.Request(SignUpDetails.New(player.Email)));
        }

        var cookie = (await host.LogInPlayerAsync(player)).Pair;
        using var asked = await client.RequestPasswordResetEmailAsync(player.Email);
        Assert.Equal(202, (int)asked.StatusCode);
        var emails = await host.Mail.WaitForAsync(player.Email, 3);
        var reset = emails.Single(one => one.Links.Any(link => link.AbsolutePath == AccountRequests.ResetPasswordPage))
            .TokenFor(AccountRequests.ResetPasswordPage);
        await FailLoginAsync(host, player);
        var newPassword = $"pw-{Guid.NewGuid():N}";
        return action switch
        {
            "log in" => new(
                "/api/v1/sessions", new { email = player.Email, password = player.Password, stayLoggedIn = false }, cookie, ChecksPassword: true),
            "log out" => new("/api/v1/sessions/current", null, cookie, "DELETE"),
            "reset" => new("/api/v1/password-resets", new { token = reset, password = newPassword }),
            "change the name" => new(AccountRequests.DisplayNameChangesPath, new { displayName = reserved.DisplayName }, cookie),
            "change the password" => new(
                AccountRequests.PasswordChangesPath, new { currentPassword = player.Password, newPassword }, cookie, ChecksPassword: true),
            "delete" => new(AccountRequests.AccountDeletionsPath, new { password = player.Password }, cookie, ChecksPassword: true),
            _ => throw new UnreachableException(action),
        };
    }

    private static async Task<RawAnswer> SendAsync(TestHost host, Change change)
    {
        using var client = host.Connect();
        return await client.SendRawAsync(
            change.Method,
            change.Path,
            change.Body is null ? null : JsonSerializer.SerializeToUtf8Bytes(change.Body),
            cookie: change.Cookie);
    }

    private static async Task FailLoginAsync(TestHost host, SignUpDetails player)
    {
        using var client = host.Connect();
        using var response = await client.LogInAsync(player.Email, AnyPassword);
        await response.AssertErrorAsync(401, "invalid_credentials");
    }

    /// <summary>
    /// Every row of every table. Without the login attempts, which are counted on their own, and without
    /// the last activity, which a slow test may renew.
    /// </summary>
    private static async Task<IReadOnlyList<string>> AllRowsAsync(TestHost host)
    {
        await using var database = await host.OpenDatabaseAsync();
        var tables = await ReadAsync(
            database,
            """
            SELECT tablename::text FROM pg_tables
            WHERE schemaname = 'public' AND tablename <> 'LoginAttempts' ORDER BY tablename
            """);
        var rows = new List<string>();
        foreach (var table in tables)
        {
            rows.AddRange(await ReadAsync(
                database,
                $"""SELECT '{table} ' || (to_jsonb(r) - 'LastActivityAt')::text FROM "{table}" AS r ORDER BY 1"""));
        }

        return rows;
    }

    private static async Task<long> AttemptsAsync(TestHost host)
    {
        await using var database = await host.OpenDatabaseAsync();
        return long.Parse(
            Assert.Single(await ReadAsync(database, """SELECT coalesce(sum(cardinality("Attempts")), 0)::text FROM "LoginAttempts" """)),
            System.Globalization.CultureInfo.InvariantCulture);
    }

    // The names of tables come from this test and from the database itself.
#pragma warning disable CA2100
    private static async Task<List<string>> ReadAsync(NpgsqlConnection database, string text)
    {
        await using var query = new NpgsqlCommand(text, database);
        await using var found = await query.ExecuteReaderAsync(Cancel);
        var rows = new List<string>();
        while (await found.ReadAsync(Cancel))
        {
            rows.Add(found.GetString(0));
        }

        return rows;
    }

    private static async Task ExecuteAsync(TestHost host, string text)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var command = new NpgsqlCommand(text, database);
        await command.ExecuteNonQueryAsync(Cancel);
    }
#pragma warning restore CA2100
}
