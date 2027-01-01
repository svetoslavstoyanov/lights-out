using System.Diagnostics;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>Waiting for what the API does after its answer, each at most 30 seconds of real time.</summary>
public static class Waiting
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static async Task UntilAsync(Func<Task<bool>> done, string otherwise)
    {
        var waited = Stopwatch.StartNew();
        while (!await done())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), otherwise);
            await Task.Delay(100, Cancel);
        }
    }

    /// <summary>
    /// Waits for the hourly cleanup, when what it should delete is already due. Should its next run not
    /// have been planned yet when the test moved the clock, another hour starts it.
    /// </summary>
    public static Task ForCleanupAsync(this TestHost host, Func<Task<bool>> done, string otherwise)
    {
        var sinceHour = Stopwatch.StartNew();
        return UntilAsync(
            async () =>
            {
                if (await done())
                {
                    return true;
                }

                if (sinceHour.Elapsed > TimeSpan.FromSeconds(2))
                {
                    host.Clock.Advance(TimeSpan.FromHours(1));
                    sinceHour.Restart();
                }

                return false;
            },
            otherwise);
    }

    /// <summary>
    /// Waits until the API has connected to the mail server this often. A retry waits for the clock of
    /// the test, so the clock moves on meanwhile.
    /// </summary>
    public static Task ForMailTriesAsync(this TestHost host, int connections) =>
        UntilAsync(
            () =>
            {
                host.Clock.Advance(TimeSpan.FromSeconds(1));
                return Task.FromResult(host.MailServer.Connections >= connections);
            },
            $"the API did not connect {connections} times to the mail server");
}
