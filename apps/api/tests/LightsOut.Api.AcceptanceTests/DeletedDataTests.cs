using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LightsOut.Api.AcceptanceTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>What is left of an account after its deletion: SC-002, FR-007 and FR-009.</summary>
[Trait("Needs", "Docker")]
public class DeletedDataTests(TestServices services)
{
    private const string DeletingAddress = "192.0.2.200";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // SC-002

    [Theory(DisplayName = "SC-002 FR-007 FR-008 once the emails are done, no table and no log line has the address, name or password hash, and another player keeps everything")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SC002NothingOfTheAccountIsLeft(bool emailsCanBeSentAgain)
    {
        var logs = new LogLines();
        await using var host = await services.StartHostAsync(
            services: all => all.AddSingleton<ILoggerProvider>(logs));
        var other = await FilledPlayerAsync(host);
        var player = await FilledPlayerAsync(host);
        // Emails are sent one at a time, so after this one nothing of the setup is still running.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());

        var personal = await PersonalDataAsync(host, player);
        var before = await AllRowsAsync(host);
        AssertFound(before, "Accounts", personal["address"]);
        AssertFound(before, "Accounts", personal["display name"]);
        AssertFound(before, "Accounts", personal["password hash"]);
        AssertFound(before, "ReservedNames", personal["reserved name"]);
        AssertFound(before, "LoginAttempts", personal["address as the key of its failed logins"]);
        foreach (var table in new[] { "Accounts", "Sessions", "EmailLinks", "ReservedNames", "SecurityRecords" })
        {
            AssertFound(before, table, player.Id.ToString());
        }

        var others = RowsOf(before, other, await PersonalDataAsync(host, other));
        foreach (var table in new[] { "Accounts", "Sessions", "EmailLinks", "ReservedNames", "LoginAttempts", "SecurityRecords" })
        {
            Assert.Contains(others, row => row.Table == table);
        }

        // An email of the account waits for its next try while the account is deleted.
        host.MailServer.Behaviour = MailServer.State.Refusing;
        var connections = host.MailServer.Connections;
        using (var client = host.Connect())
        {
            using var reset = await client.RequestPasswordResetEmailAsync(player.Details.Email);
            Assert.Equal(HttpStatusCode.Accepted, reset.StatusCode);
        }

        await host.MailServer.WaitForConnectionAsync(connections + 1);
        await DeleteAccountAsync(host, player);
        if (emailsCanBeSentAgain)
        {
            host.MailServer.Behaviour = MailServer.State.Working;
        }

        // Stopping sends what waits, with every try that is left. The database stays.
        await host.DisposeAsync();

        // The three of the setup, and the final email if it could be sent. The waiting one sent nothing.
        Assert.Equal(emailsCanBeSentAgain ? 4 : 3, (await host.Mail.ToAsync(player.Details.Email)).Count);

        var after = await AllRowsAsync(host);
        Assert.All(personal, one => Assert.Empty(
            after.Where(row => Has(row.Text, one.Value)).Select(row => $"the {one.Key} is in {row.Table}: {row.Text}")));
        // FR-009: nothing links what is left to the account, but for the list of FR-007.
        Assert.Equal(
            ["DeletedAccounts"],
            after.Where(row => Has(row.Text, player.Id.ToString())).Select(row => row.Table));
        Assert.All(others, row => Assert.Contains(row, after));

        var lines = logs.Lines.ToArray();
        // The log was read: it has the line of the deletion, and that of an email that was given up.
        Assert.Contains(lines, line => line.Contains("account-deletions", StringComparison.Ordinal));
        if (!emailsCanBeSentAgain)
        {
            Assert.Contains(lines, line => line.Contains("was not sent", StringComparison.Ordinal));
        }

        Assert.All(personal, one => Assert.Empty(
            lines.Where(line => Has(line, one.Value)).Select(line => $"the {one.Key} is in the log: {line}")));
    }

    [Fact(DisplayName = "SC-002 US3-AS1 after name changes and a deletion, no table and no log line has the old or new name or the address")]
    public async Task SC002NoNameOfARenamedAccountIsLeft()
    {
        var logs = new LogLines();
        await using var host = await services.StartHostAsync(
            services: all => all.AddSingleton<ILoggerProvider>(logs));
        var other = await LoggedInPlayerAsync(host);
        var player = await FilledPlayerAsync(host);
        var renamed = SignUpDetails.New().DisplayName;
        // A refused try, a change, and a change of the upper and lower case only.
        using (var taken = await host.ChangeDisplayNameAsync(player.Session.Pair, other.Details.DisplayName))
        {
            await taken.AssertFieldErrorsAsync(("displayName", "taken"));
        }

        foreach (var name in new[] { renamed, renamed.ToUpperInvariant() })
        {
            using var change = await host.ChangeDisplayNameAsync(player.Session.Pair, name);
            await change.AssertNoContentAsync();
        }

        var names = new[] { player.Details.DisplayName, renamed, player.ReservedName!, player.Details.Email };
        AssertFound(await AllRowsAsync(host), "Accounts", renamed);

        await DeleteAccountAsync(host, player);
        await host.DisposeAsync();

        var after = await AllRowsAsync(host);
        var lines = logs.Lines.ToArray();
        Assert.Contains(lines, line => line.Contains("display-name-changes", StringComparison.Ordinal));
        Assert.All(names, one => Assert.Empty(after.Where(row => Has(row.Text, one)).Select(row => $"{one} is in {row.Table}")));
        Assert.All(names, one => Assert.DoesNotContain(lines, line => Has(line, one)));
    }

    // FR-009

    [Fact(DisplayName = "FR-009 the security records of a deleted account stay without it, and are deleted after 90 days and not before")]
    public async Task FR009SecurityRecordsStayWithoutTheAccountFor90Days()
    {
        await using var host = await services.StartHostAsync();
        // Older records, whose end shows that the cleanup has run.
        var other = await FilledPlayerAsync(host);
        var otherRecords = (await host.SecurityRecordsAsync()).Select(IdOf).ToHashSet();
        host.Clock.Advance(TimeSpan.FromDays(2));
        var player = await FilledPlayerAsync(host);
        var personal = await PersonalDataAsync(host, player);
        var before = (await host.SecurityRecordsAsync()).Where(record => record.AccountId == player.Id).ToArray();
        Assert.NotEmpty(before);
        var earliest = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);

        await DeleteAccountAsync(host, player);

        var latest = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1);
        var records = await host.SecurityRecordsAsync();
        Assert.All(before, old =>
        {
            var kept = Assert.Single(records, record => IdOf(record) == IdOf(old));
            Assert.Equal((old.Type, old.At, old.IpAddress), (kept.Type, kept.At, kept.IpAddress));
            Assert.Null(kept.AccountId);
        });
        var deletion = Assert.Single(records, record => record.Type == "accountDeleted");
        Assert.Null(deletion.AccountId);
        Assert.Equal(DeletingAddress, deletion.IpAddress);
        Assert.InRange(deletion.At, earliest, latest);
        Assert.DoesNotContain(records, record =>
            Has(record.Text, player.Id.ToString()) || personal.Values.Any(value => Has(record.Text, value)));
        var ofPlayer = before.Append(deletion).Select(IdOf).ToHashSet();

        // The other's records are now 90 days and 1 hour old, the player's 88 days and 1 hour.
        host.Clock.Advance(TimeSpan.FromDays(88) + TimeSpan.FromHours(1));

        records = await host.WaitForSecurityRecordsAsync(
            all => all.All(record => !otherRecords.Contains(IdOf(record))));
        Assert.Subset(records.Select(IdOf).ToHashSet(), ofPlayer);
        Assert.NotEqual(other.Id, player.Id);

        host.Clock.Advance(TimeSpan.FromDays(2));

        await host.WaitForSecurityRecordsAsync(all => all.All(record => !ofPlayer.Contains(IdOf(record))));
    }

    // FR-007

    [Fact(DisplayName = "FR-007 the ID and time of a deletion are kept for 30 days and then deleted")]
    public async Task FR007TheDeletedAccountIsListedFor30Days()
    {
        await using var host = await services.StartHostAsync();
        var first = await LoggedInPlayerAsync(host);
        var second = await LoggedInPlayerAsync(host);
        var earliest = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        await DeleteAccountAsync(host, first);
        var latest = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1);
        var listed = Assert.Single(await DeletedAccountsAsync(host));
        Assert.Equal(first.Id, listed.Key);
        Assert.InRange(listed.Value, earliest, latest);
        host.Clock.Advance(TimeSpan.FromHours(2));
        await DeleteAccountAsync(host, second);
        Assert.Equal(
            new[] { first.Id, second.Id }.Order(),
            (await DeletedAccountsAsync(host)).Keys.Order());

        // The first is now 30 days and 1 hour old, the second 29 days and 23 hours.
        host.Clock.Advance(TimeSpan.FromDays(30) - TimeSpan.FromHours(1));

        await WaitUntilAsync(
            async () => !(await DeletedAccountsAsync(host)).ContainsKey(first.Id),
            "the row of a deletion of more than 30 days ago is still there");
        Assert.Equal(second.Id, Assert.Single(await DeletedAccountsAsync(host)).Key);

        host.Clock.Advance(TimeSpan.FromHours(2));

        await WaitUntilAsync(
            async () => (await DeletedAccountsAsync(host)).Count == 0,
            "the row of the second deletion is still there after 30 days");
    }

    // Players

    private sealed record Player(SignUpDetails Details, Guid Id, LoginSession Session, string? ReservedName = null);

    private static async Task<Player> LoggedInPlayerAsync(TestHost host)
    {
        var details = await host.ConfirmedPlayerAsync();
        var session = await host.LogInPlayerAsync(details);
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand("""SELECT "Id" FROM "Accounts" WHERE "Email" = @email""", database);
        query.Parameters.AddWithValue("email", details.Email);
        return new(details, (Guid)(await query.ExecuteScalarAsync(Cancel))!, session);
    }

    /// <summary>
    /// A player with something in as many tables as an account can have: two sessions, a name held
    /// through the address, an unused reset link, failed logins and security records. The address has
    /// got three emails.
    /// </summary>
    private static async Task<Player> FilledPlayerAsync(TestHost host)
    {
        var player = await LoggedInPlayerAsync(host);
        var details = player.Details;
        await host.LogInPlayerAsync(details, stayLoggedIn: true);

        var again = SignUpDetails.New(details.Email);
        using var client = host.Connect();
        using var signUp = await client.SignUpAsync(again);
        Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
        await host.Mail.WaitForAsync(details.Email, 2);

        using var reset = await client.RequestPasswordResetEmailAsync(details.Email);
        Assert.Equal(HttpStatusCode.Accepted, reset.StatusCode);
        await host.Mail.WaitForAsync(details.Email, 3);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var wrong = await client.LogInAsync(details.Email, again.Password);
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        return player with { ReservedName = again.DisplayName };
    }

    private static async Task DeleteAccountAsync(TestHost host, Player player)
    {
        using var response = await host.DeleteAccountAsync(player.Session.Pair, player.Details.Password, DeletingAddress);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    // The search

    private sealed record Row(string Table, string Text);

    /// <summary>
    /// Every row of every table, as PostgreSQL writes the whole row, so with every column of every
    /// type. The list of tables comes from the database, so a table that is added later is searched too.
    /// </summary>
    private static async Task<IReadOnlyList<Row>> AllRowsAsync(TestHost host)
    {
        await using var database = await host.OpenDatabaseAsync();
        var tables = new List<(string Name, string Quoted)>();
        await using (var list = new NpgsqlCommand(
            """
            SELECT c.relname::text, format('%I.%I', n.nspname, c.relname)
            FROM pg_class AS c JOIN pg_namespace AS n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p', 'm') AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')
            """,
            database))
        {
            await using var found = await list.ExecuteReaderAsync(Cancel);
            while (await found.ReadAsync(Cancel))
            {
                tables.Add((found.GetString(0), found.GetString(1)));
            }
        }

        var rows = new List<Row>();
        foreach (var (name, quoted) in tables)
        {
            // The name comes from the database itself, quoted by it.
#pragma warning disable CA2100
            await using var query = new NpgsqlCommand($"SELECT whole_row::text FROM {quoted} AS whole_row", database);
#pragma warning restore CA2100
            await using var found = await query.ExecuteReaderAsync(Cancel);
            while (await found.ReadAsync(Cancel))
            {
                rows.Add(new(name, found.GetString(0)));
            }
        }

        return rows;
    }

    /// <summary>
    /// What must be gone, each in every form to search for. A column of bytes is written in hex, so
    /// the hex of each text is searched too, and the hash by which failed logins are counted.
    /// </summary>
    private static async Task<Dictionary<string, string>> PersonalDataAsync(TestHost host, Player player)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand("""SELECT "PasswordHash" FROM "Accounts" WHERE "Id" = @id""", database);
        query.Parameters.AddWithValue("id", player.Id);
        var personal = new Dictionary<string, string>
        {
            ["address"] = player.Details.Email,
            ["display name"] = player.Details.DisplayName,
            ["reserved name"] = player.ReservedName!,
            ["password hash"] = (string)(await query.ExecuteScalarAsync(Cancel))!,
        };
        foreach (var (name, value) in personal.ToArray())
        {
            personal[$"{name} as bytes"] = Convert.ToHexString(Encoding.UTF8.GetBytes(value));
            personal[$"normalised {name} as bytes"] = Convert.ToHexString(Encoding.UTF8.GetBytes(value.ToUpperInvariant()));
        }

        personal["address as the key of its failed logins"] =
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(player.Details.Email.ToUpperInvariant())));
        return personal;
    }

    // Names and addresses are also stored in upper case.
    private static bool Has(string text, string value) => text.Contains(value, StringComparison.OrdinalIgnoreCase);

    private static void AssertFound(IReadOnlyList<Row> rows, string table, string value) =>
        Assert.True(
            rows.Any(row => row.Table == table && Has(row.Text, value)),
            $"the search does not find {value} in {table}, so it proves nothing");

    private static IReadOnlyList<Row> RowsOf(IReadOnlyList<Row> rows, Player player, Dictionary<string, string> personal) =>
        [.. rows.Where(row => Has(row.Text, player.Id.ToString()) || personal.Values.Any(value => Has(row.Text, value)))];

    // What no endpoint shows.

    private static long IdOf(SecurityRecord record) => JsonElement.Parse(record.Text).GetProperty("Id").GetInt64();

    private static async Task<Dictionary<Guid, DateTime>> DeletedAccountsAsync(TestHost host)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand("""SELECT "AccountId", "DeletedAt" FROM "DeletedAccounts" """, database);
        await using var rows = await query.ExecuteReaderAsync(Cancel);
        var listed = new Dictionary<Guid, DateTime>();
        while (await rows.ReadAsync(Cancel))
        {
            listed.Add(rows.GetGuid(0), rows.GetDateTime(1));
        }

        return listed;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> done, string otherwise)
    {
        var waited = Stopwatch.StartNew();
        while (!await done())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), otherwise);
            await Task.Delay(100, Cancel);
        }
    }
}
