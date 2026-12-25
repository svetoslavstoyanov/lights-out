using System.Diagnostics;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>One row of the security records.</summary>
/// <param name="Text">The whole row as JSON, with every column.</param>
public sealed record SecurityRecord(string Type, DateTime At, string? IpAddress, Guid? AccountId, string Text);

/// <summary>
/// Reads the security records, which no endpoint shows. Every query for them is here. data-model.md
/// names the fields but not the tables, so these names follow Entity Framework's defaults: the table
/// "SecurityRecords" with the columns "Id", "Type", "At", "IpAddress" (inet) and "AccountId", and
/// "Type" as the text of data-model.md.
/// </summary>
public static class SecurityRecords
{
    private const string All = """
        SELECT r."Type", r."At", host(r."IpAddress"), r."AccountId", row_to_json(r)::text
        FROM "SecurityRecords" AS r
        ORDER BY r."Id"
        """;

    public static async Task<IReadOnlyList<SecurityRecord>> SecurityRecordsAsync(this TestHost host)
    {
        var cancel = TestContext.Current.CancellationToken;
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(All, database);
        await using var rows = await query.ExecuteReaderAsync(cancel);
        var records = new List<SecurityRecord>();
        while (await rows.ReadAsync(cancel))
        {
            records.Add(new SecurityRecord(
                rows.GetString(0),
                rows.GetDateTime(1),
                await rows.IsDBNullAsync(2, cancel) ? null : rows.GetString(2),
                await rows.IsDBNullAsync(3, cancel) ? null : rows.GetGuid(3),
                rows.GetString(4)));
        }

        return records;
    }

    /// <summary>The records of reached limits.</summary>
    public static async Task<IReadOnlyList<SecurityRecord>> LimitRecordsAsync(this TestHost host) =>
        [.. (await host.SecurityRecordsAsync()).Where(record => record.Type == "limitReached")];

    /// <summary>
    /// Waits, at most 30 seconds of real time, until the records are as wanted. For what the API
    /// does after its answer.
    /// </summary>
    public static async Task<IReadOnlyList<SecurityRecord>> WaitForSecurityRecordsAsync(
        this TestHost host,
        Func<IReadOnlyList<SecurityRecord>, bool> wanted)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var records = await host.SecurityRecordsAsync();
            if (wanted(records))
            {
                return records;
            }

            Assert.True(
                waited.Elapsed < TimeSpan.FromSeconds(30),
                $"the security records did not change as expected: {string.Join(' ', records.Select(one => one.Text))}");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }
}
