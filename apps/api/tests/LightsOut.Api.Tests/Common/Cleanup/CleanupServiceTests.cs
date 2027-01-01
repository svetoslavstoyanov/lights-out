using System.Diagnostics;
using System.Net;
using LightsOut.Api.Tests.Common.Security;

namespace LightsOut.Api.Tests.Common.Cleanup;

/// <summary>What a failure of the cleanup does.</summary>
public sealed class CleanupServiceTests : IAsyncDisposable
{
    private readonly StoppedClock _clock = new();
    private readonly TestApi _api = new(cleansUp: true);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _api.DisposeAsync();

    private string[] Failures() =>
        [.. _api.Logs.Lines.Where(line => line.Contains("LightsOut.Api.Common.Cleanup", StringComparison.Ordinal))];

    private static async Task UntilAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "It did not happen");
            await Task.Delay(20, Cancel);
        }
    }

    [Fact]
    public async Task WithoutADatabaseTheApiKeepsRunningAndEachRunLogsItsFailure()
    {
        await using var app = _api.WithEndpoints(_ => { }, _clock);
        using var client = app.ConnectFrom("127.0.0.1");
        await UntilAsync(() => Failures().Length == 1);

        _clock.Advance(TimeSpan.FromHours(1));
        await UntilAsync(() => Failures().Length == 2);

        using var response = await client.GetAsync(new Uri("/not-an-endpoint", UriKind.Relative), Cancel);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.All(Failures(), line => Assert.StartsWith("Error ", line, StringComparison.Ordinal));
        Assert.All(_api.Logs.Lines, line =>
        {
            Assert.DoesNotContain("hidden-", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("127.0.0.1", line, StringComparison.OrdinalIgnoreCase);
        });
    }
}
