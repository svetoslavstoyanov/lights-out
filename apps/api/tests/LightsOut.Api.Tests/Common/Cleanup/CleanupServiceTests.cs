using System.Diagnostics;
using System.Net;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Common.Cleanup;

/// <summary>When the cleanup runs in the API, and what a failure or a stop does.</summary>
public sealed class CleanupServiceTests : IAsyncDisposable
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    private readonly StoppedClock _clock = new();
    private readonly TestDatabase _database = new();
    private TestApi _api = new(cleansUp: true);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _api.DisposeAsync();
        await _database.DisposeAsync();
    }

    private string[] Failures() =>
        [.. _api.Logs.Lines.Where(line => line.Contains("LightsOut.Api.Common.Cleanup", StringComparison.Ordinal))];

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!await condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "It did not happen");
            await Task.Delay(20, Cancel);
        }
    }

    private async Task SaveOldRecordAsync()
    {
        await using var data = _database.Open();
        data.Add(new SecurityRecord { At = _clock.GetUtcNow() - TimeSpan.FromDays(90), IpAddress = IPAddress.Loopback });
        await data.SaveChangesAsync(Cancel);
    }

    private Task UntilNoRecordAsync() => UntilAsync(async () =>
    {
        await using var data = _database.Open();
        return !await data.SecurityRecords.AnyAsync(Cancel);
    });

    [Fact]
    [Trait("Needs", "Docker")]
    public async Task ItRunsAtTheStartAndThenEveryHour()
    {
        await _database.InitializeAsync();
        _api = new TestApi(_database.Port, cleansUp: true);
        await SaveOldRecordAsync();
        await using var app = _api.WithEndpoints(_ => { }, _clock);

        using var client = app.CreateClient();
        await UntilNoRecordAsync();

        for (var time = 0; time < 2; time++)
        {
            await SaveOldRecordAsync();
            _clock.Advance(Hour);
            await UntilNoRecordAsync();
        }

        Assert.Empty(Failures());
    }

    [Fact]
    public async Task WithoutADatabaseTheApiKeepsRunningAndEachRunLogsItsFailure()
    {
        await using var app = _api.WithEndpoints(_ => { }, _clock);
        using var client = app.ConnectFrom("127.0.0.1");
        await UntilAsync(() => Task.FromResult(Failures().Length == 1));

        _clock.Advance(Hour);
        await UntilAsync(() => Task.FromResult(Failures().Length == 2));

        using var response = await client.GetAsync(new Uri("/not-an-endpoint", UriKind.Relative), Cancel);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.All(Failures(), line => Assert.StartsWith("Error ", line, StringComparison.Ordinal));
        Assert.All(_api.Logs.Lines, line =>
        {
            Assert.DoesNotContain("hidden-", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("127.0.0.1", line, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    [Trait("Needs", "Docker")]
    public async Task AStopEndsARunThatWaits()
    {
        await _database.InitializeAsync();
        _api = new TestApi(_database.Port, cleansUp: true);
        await using var data = _database.Open();
        await using var transaction = await data.Database.BeginTransactionAsync(Cancel);
        await data.Database.ExecuteSqlAsync($"""LOCK TABLE "Accounts" """, Cancel);
        var app = _api.WithEndpoints(_ => { }, _clock);
        using var client = app.CreateClient();
        await UntilAsync(async () => await data.Database
            .SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM pg_locks WHERE NOT granted""").SingleAsync(Cancel) > 0);
        var watch = Stopwatch.StartNew();

        await app.DisposeAsync();

        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
        // It is not a failure.
        Assert.Empty(Failures());
    }
}
