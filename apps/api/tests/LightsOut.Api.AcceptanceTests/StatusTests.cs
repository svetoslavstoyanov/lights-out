using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// GET /api/v1/status, as agreed in specs/001-project-setup/contracts/openapi.yaml and data-model.md.
/// </summary>
[Trait("Needs", "Docker")]
public class StatusTests
{
    private const string Version = "7.8.9-acceptance";

    // Made up and unlike any word of an answer, so that finding one in an answer means a leak.
    private const string DatabaseUser = "secretuser_kq7";
    private const string DatabasePassword = "secretpassword_zv4";
    private const string DatabaseName = "secretdatabase_mx9";

    public enum Database
    {
        Working,
        Stopped,
        Silent,
        RefusingTheLogin,
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task US2AS1WorkingApiAndDatabaseAreReportedWithVersionAndCheckTime()
    {
        await using var postgres = await StartPostgresAsync();
        await using var api = new Api(postgres.GetConnectionString());
        using var client = api.CreateClient();

        var before = DateTimeOffset.UtcNow;
        using var response = await GetStatusAsync(client);
        var after = DateTimeOffset.UtcNow;

        var report = await ReadReportAsync(response);
        AssertReport(report, "ok", before, after);
    }

    [Fact]
    public async Task US2AS2DatabaseStoppedWhileTheApiRunsIsReportedAsUnavailableInUnder3Seconds()
    {
        await using var postgres = await StartPostgresAsync();
        await using var api = new Api(postgres.GetConnectionString());
        using var client = api.CreateClient();
        using var working = await GetStatusAsync(client);
        Assert.Equal("ok", (await ReadReportAsync(working)).GetProperty("database").GetString());

        await postgres.StopAsync(Cancel);

        await AssertUnavailableInUnder3SecondsAsync(client);
    }

    [Fact]
    public async Task US2AS2DatabaseStoppedBeforeTheFirstCheckIsReportedAsUnavailableInUnder3Seconds()
    {
        await using var postgres = await StartPostgresAsync();
        var connection = postgres.GetConnectionString();
        await postgres.StopAsync(Cancel);
        await using var api = new Api(connection);
        using var client = api.CreateClient();

        await AssertUnavailableInUnder3SecondsAsync(client);
    }

    // A paused container keeps its port open: connections are accepted and nothing answers.
    [Fact]
    public async Task US2AS2DatabaseThatStopsAnsweringIsReportedAsUnavailableInUnder3Seconds()
    {
        await using var postgres = await StartPostgresAsync();
        await using var api = new Api(postgres.GetConnectionString());
        using var client = api.CreateClient();
        using var working = await GetStatusAsync(client);
        Assert.Equal("ok", (await ReadReportAsync(working)).GetProperty("database").GetString());

        await postgres.PauseAsync(Cancel);

        await AssertUnavailableInUnder3SecondsAsync(client);
    }

    [Fact]
    public async Task US2AS2DatabaseSilentFromTheFirstCheckIsReportedAsUnavailableInUnder3Seconds()
    {
        await using var postgres = await StartPostgresAsync();
        await postgres.PauseAsync(Cancel);
        await using var api = new Api(postgres.GetConnectionString());
        using var client = api.CreateClient();

        await AssertUnavailableInUnder3SecondsAsync(client);
    }

    [Theory]
    [InlineData(Database.Working)]
    [InlineData(Database.Stopped)]
    [InlineData(Database.Silent)]
    [InlineData(Database.RefusingTheLogin)]
    public async Task AnswerMustNotBeStored(Database database)
    {
        await using var postgres = await StartPostgresAsync();
        await using var api = new Api(await PutIntoStateAsync(postgres, database));
        using var client = api.CreateClient();

        using var response = await GetStatusAsync(client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData(Database.Working)]
    [InlineData(Database.Stopped)]
    [InlineData(Database.Silent)]
    [InlineData(Database.RefusingTheLogin)]
    public async Task AnswerHasNoConnectionDetailsOrFailureText(Database database)
    {
        await using var postgres = await StartPostgresAsync();
        var host = postgres.Hostname;
        var port = postgres.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort)
            .ToString(CultureInfo.InvariantCulture);
        await using var api = new Api(await PutIntoStateAsync(postgres, database));
        using var client = api.CreateClient();

        using var response = await GetStatusAsync(client);

        var report = await ReadReportAsync(response);
        Assert.Equal(
            database == Database.Working ? "ok" : "unavailable",
            report.GetProperty("database").GetString());

        // The check time is left out: its digits could contain the port by chance.
        var body = await response.Content.ReadAsStringAsync(Cancel);
        var answer = $"{response.Headers}{response.Content.Headers}{body}"
            .Replace(report.GetProperty("checkedAt").GetRawText(), "", StringComparison.Ordinal);
        string[] details =
            [host, "127.0.0.1", port, DatabaseUser, DatabasePassword, DatabaseName, "Npgsql", "Exception"];
        Assert.All(
            details,
            detail => Assert.DoesNotContain(detail, answer, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<PostgreSqlContainer> StartPostgresAsync()
    {
        var postgres = new PostgreSqlBuilder(
            "postgres:18.7@sha256:5bf055c7e002b432aea71501b03b09c53097f68e4456a87529efb48637fae579")
            .WithUsername(DatabaseUser)
            .WithPassword(DatabasePassword)
            .WithDatabase(DatabaseName)
            .Build();
        await postgres.StartAsync(Cancel);
        return postgres;
    }

    /// <returns>The connection string for the API.</returns>
    private static async Task<string> PutIntoStateAsync(PostgreSqlContainer postgres, Database database)
    {
        var connection = postgres.GetConnectionString();
        switch (database)
        {
            case Database.Stopped:
                await postgres.StopAsync(Cancel);
                break;
            case Database.Silent:
                await postgres.PauseAsync(Cancel);
                break;
            case Database.RefusingTheLogin:
                var wrong = connection.Replace(DatabasePassword, "wrongpassword_hd2", StringComparison.Ordinal);
                Assert.NotEqual(connection, wrong);
                return wrong;
        }

        return connection;
    }

    private static Task<HttpResponseMessage> GetStatusAsync(HttpClient client) =>
        client.GetAsync(new Uri("/api/v1/status", UriKind.Relative), Cancel);

    /// <summary>Checks everything that holds for every report and returns its JSON.</summary>
    private static async Task<JsonElement> ReadReportAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
        Assert.Equal(
            ["api", "checkedAt", "database", "version"],
            json.RootElement.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal));
        return json.RootElement.Clone();
    }

    private static void AssertReport(
        JsonElement report,
        string database,
        DateTimeOffset before,
        DateTimeOffset after)
    {
        Assert.Equal("ok", report.GetProperty("api").GetString());
        Assert.Equal(database, report.GetProperty("database").GetString());
        Assert.Equal(Version, report.GetProperty("version").GetString());

        var text = report.GetProperty("checkedAt").GetString();
        // RFC 3339 date and time, in UTC.
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|\+00:00)$", text);
        var checkedAt = DateTimeOffset.Parse(text!, CultureInfo.InvariantCulture);
        // A second of room, for a time written without fractions.
        Assert.InRange(checkedAt, before.AddSeconds(-1), after.AddSeconds(1));
    }

    private static async Task AssertUnavailableInUnder3SecondsAsync(HttpClient client)
    {
        var before = DateTimeOffset.UtcNow;
        var watch = Stopwatch.StartNew();
        using var response = await GetStatusAsync(client);
        watch.Stop();
        var after = DateTimeOffset.UtcNow;

        var report = await ReadReportAsync(response);
        AssertReport(report, "unavailable", before, after);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
        // The time is set when the check ends, not when it starts.
        var checkedAt = report.GetProperty("checkedAt").GetDateTimeOffset();
        Assert.InRange(checkedAt, after.AddSeconds(-1), after.AddSeconds(1));
    }

    /// <summary>The real API with settings for tests.</summary>
    private sealed class Api(string databaseConnection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("PRODUCT_NAME", "Test Product");
            builder.UseSetting("PRODUCT_DOMAIN", "localhost");
            builder.UseSetting("SUPPORT_EMAIL", "support@example.com");
            builder.UseSetting("APP_VERSION", Version);
            builder.UseSetting("ConnectionStrings:Database", databaseConnection);
        }

        // So that an answer that never comes fails the test instead of hanging it.
        protected override void ConfigureClient(HttpClient client)
        {
            base.ConfigureClient(client);
            client.Timeout = TimeSpan.FromSeconds(10);
        }
    }
}
