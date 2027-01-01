using LightsOut.Api.Data;
using LightsOut.Api.Common.Settings;
using LightsOut.Api.Features.Status.Repositories;
using LightsOut.Api.Features.Status.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Tests.Features.Status.Services;

public class StatusServiceTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static StatusService ServiceWith(BlockingDatabases databases, StoppedClock clock) =>
        new(new StatusRepository(databases), Options.Create(new ApiSettings()), clock, NullLogger<StatusService>.Instance);

    [Fact]
    public async Task TheLimitCoversWorkThatBlocksBeforeTheFirstAwait()
    {
        var clock = new StoppedClock();
        using var databases = new BlockingDatabases();
        var service = ServiceWith(databases, clock);

        // On a thread of its own, because a check that blocks its caller must not block the test.
        var running = Task.Run(service.GetReportAsync, Cancel);
        try
        {
            // The token of the query and the wait for it each have a timer.
            Assert.True(
                SpinWait.SpinUntil(() => databases.Entered && clock.Waits.Length == 2, Patience),
                "The limit of the wait did not start while the first use of the database blocked.");

            clock.Advance(TimeSpan.FromSeconds(2));

            var report = await running.WaitAsync(Patience, Cancel);
            Assert.Equal(ComponentState.Unavailable, report.Database);
        }
        finally
        {
            databases.Release();
        }
    }

    [Fact]
    public async Task AFailureAfterTheLimitIsNotLeftUnobserved()
    {
        var clock = new StoppedClock();
        using var databases = new BlockingDatabases();
        var service = ServiceWith(databases, clock);
        var unobserved = false;

        // Other tests run at the same time, so only the failure of this one counts.
        void Note(object? sender, UnobservedTaskExceptionEventArgs failure) =>
            unobserved |= failure.Exception.InnerExceptions.Any(one => one.Message == databases.Failure);

        TaskScheduler.UnobservedTaskException += Note;
        try
        {
            var running = Task.Run(service.GetReportAsync, Cancel);
            Assert.True(SpinWait.SpinUntil(() => databases.Entered && clock.Waits.Length == 2, Patience));
            clock.Advance(TimeSpan.FromSeconds(2));
            await running.WaitAsync(Patience, Cancel);

            databases.Release();

            // An unobserved failure shows only once the failed task is collected, a little later.
            var found = SpinWait.SpinUntil(
                () =>
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    return unobserved;
                },
                TimeSpan.FromSeconds(1));
            Assert.False(found, "The failure of the abandoned query was not observed.");
        }
        finally
        {
            databases.Release();
            TaskScheduler.UnobservedTaskException -= Note;
        }
    }

    /// <summary>Blocks the thread that asks for a context, as the first use of EF Core does for a while.</summary>
    private sealed class BlockingDatabases : IDbContextFactory<AppDbContext>, IDisposable
    {
        private readonly ManualResetEventSlim _released = new();

        public volatile bool Entered;

        public string Failure { get; } = $"No database {Guid.NewGuid()}";

        public AppDbContext CreateDbContext()
        {
            Entered = true;
            _released.Wait(Patience);
            throw new InvalidOperationException(Failure);
        }

        public void Release() => _released.Set();

        // Not disposed of, because the abandoned query may still be waiting on it.
        public void Dispose() => _released.Set();
    }
}
