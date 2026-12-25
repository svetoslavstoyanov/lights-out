using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LightsOut.Api.Tests.Status;

public class StatusTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> GetReportAsync(HttpClient client) =>
        await client.GetFromJsonAsync<JsonElement>(new Uri("/api/v1/status", UriKind.Relative), Cancel);

    /// <summary>The one line about the database, after a check that no line has details of the connection.</summary>
    private static string ReasonIn(RecordedLogs logs)
    {
        Assert.All(
            logs.Lines.Where(line => !line.Contains("Microsoft.Hosting.Lifetime", StringComparison.Ordinal)),
            line =>
            {
                Assert.DoesNotContain("127.0.0.1", line, StringComparison.Ordinal);
                Assert.DoesNotContain(TestApi.DatabaseUser, line, StringComparison.Ordinal);
                Assert.DoesNotContain(TestApi.DatabasePassword, line, StringComparison.Ordinal);
            });
        var reason = Assert.Single(logs.Lines, line => !line.StartsWith("Information", StringComparison.Ordinal));
        Assert.StartsWith("Warning", reason, StringComparison.Ordinal);
        Assert.Matches(@"\[traceId, [0-9a-f]{32}\]", reason);
        return reason;
    }

    [Fact]
    public async Task AStoppedDatabaseIsUnavailableAndOnlyTheLogSaysWhy()
    {
        await using var api = new TestApi();
        using var client = api.CreateClient();

        var report = await GetReportAsync(client);

        Assert.Equal("ok", report.GetProperty("api").GetString());
        Assert.Equal("unavailable", report.GetProperty("database").GetString());
        Assert.Equal("1.2.3", report.GetProperty("version").GetString());
        var reason = ReasonIn(api.Logs);
        Assert.Contains("System.Net.Sockets.SocketException", reason, StringComparison.Ordinal);
        Assert.Contains("DatabaseCheck.cs:line", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTimeOfTheCheckComesFromTheTimeProvider()
    {
        await using var api = new TestApi();
        await using var later = api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new StoppedClock())));
        using var client = later.CreateClient();

        var report = await GetReportAsync(client);

        Assert.Equal(StoppedClock.Now, report.GetProperty("checkedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task ASlowDatabaseIsUnavailableAfter2Seconds()
    {
        // The system accepts connections for it, and nothing ever answers.
        using var database = new TcpListener(IPAddress.Loopback, 0);
        database.Start();
        await using var api = new TestApi(((IPEndPoint)database.LocalEndpoint).Port);
        using var client = api.CreateClient();

        var watch = Stopwatch.StartNew();
        var report = await GetReportAsync(client);
        watch.Stop();

        Assert.Equal("unavailable", report.GetProperty("database").GetString());
        Assert.Matches("System.TimeoutException|CanceledException", ReasonIn(api.Logs));
        // Far below the 15 seconds that Npgsql waits, with room for a busy computer.
        Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(1.9), TimeSpan.FromSeconds(10));
        Assert.InRange(
            report.GetProperty("checkedAt").GetDateTimeOffset(),
            DateTimeOffset.UtcNow.AddSeconds(-1),
            DateTimeOffset.UtcNow);
    }

    [Fact]
    [Trait("Needs", "Docker")]
    public async Task AWrongPasswordIsLoggedWithTheErrorCodeOfPostgreSql()
    {
        await using var postgres = new PostgreSqlBuilder(TestApi.DatabaseImage)
            .WithDatabase("test").WithUsername(TestApi.DatabaseUser).WithPassword("another-password").Build();
        await postgres.StartAsync(Cancel);
        var port = new NpgsqlConnectionStringBuilder(postgres.GetConnectionString()).Port;
        await using var api = new TestApi(port);
        using var client = api.CreateClient();

        var report = await GetReportAsync(client);

        Assert.Equal("unavailable", report.GetProperty("database").GetString());
        Assert.Contains("Npgsql.PostgresException 28P01", ReasonIn(api.Logs), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Needs", "Docker")]
    public async Task AWorkingDatabaseAddsNothingToTheLogButTheRequest()
    {
        await using var postgres = new PostgreSqlBuilder(TestApi.DatabaseImage)
            .WithDatabase("test").WithUsername(TestApi.DatabaseUser).WithPassword(TestApi.DatabasePassword).Build();
        await postgres.StartAsync(Cancel);
        var port = new NpgsqlConnectionStringBuilder(postgres.GetConnectionString()).Port;
        await using var api = new TestApi(port);
        using var client = api.CreateClient();

        var report = await GetReportAsync(client);

        Assert.Equal("ok", report.GetProperty("database").GetString());
        // The lines about the start are left out here. On a busy computer, some come after the request.
        var line = Assert.Single(
            api.Logs.Lines,
            line => !line.Contains("Microsoft.Hosting.Lifetime", StringComparison.Ordinal));
        Assert.Contains("/api/v1/status", line, StringComparison.Ordinal);
    }

    private sealed class StoppedClock : TimeProvider
    {
        public static readonly DateTimeOffset Now = new(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
