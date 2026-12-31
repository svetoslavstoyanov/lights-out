using Npgsql;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>
/// Reads the accounts and names in the tables of data-model.md of 002, for what no endpoint shows.
/// The database is that of the host of one test, which no other test uses.
/// </summary>
public static class AccountRows
{
    public static async Task<Guid> AccountIdAsync(this TestHost host, SignUpDetails player) =>
        (Guid)(await host.ScalarAsync(
            """SELECT "Id" FROM "Accounts" WHERE lower("Email") = lower(@value)""", player.Email))!;

    /// <summary>The whole row of the account, to see that nothing of it changes.</summary>
    public static async Task<string> AccountRowAsync(this TestHost host, SignUpDetails player) =>
        (string)(await host.ScalarAsync(
            """SELECT row_to_json(a)::text FROM "Accounts" AS a WHERE lower(a."Email") = lower(@value)""",
            player.Email))!;

    /// <summary>How many accounts have this name, ignoring upper and lower case.</summary>
    public static async Task<long> AccountsNamedAsync(this TestHost host, string name) =>
        (long)(await host.ScalarAsync(
            """SELECT count(*) FROM "Accounts" WHERE lower("UserName") = lower(@value)""", name))!;

    public static async Task<long> CountRowsAsync(this TestHost host, string table) =>
        (long)(await host.ScalarAsync($"""SELECT count(*) FROM "{table}" """))!;

    private static async Task<object?> ScalarAsync(this TestHost host, string query, string? value = null)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var command = new NpgsqlCommand(query, database);
        if (value is not null)
        {
            command.Parameters.AddWithValue("value", value);
        }

        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }
}
