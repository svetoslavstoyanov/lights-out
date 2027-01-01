using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using LightsOut.Api.Common.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Common.Security;

/// <summary>What the limits still hold in memory when no further request comes.</summary>
public sealed class LimitCleanupTests : IAsyncDisposable
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly StoppedClock _clock = new();
    private readonly TestApi _api = new();
    private readonly WebApplicationFactory<Program> _app;

    public LimitCleanupTests() => _app = _api.WithEndpoints(_ => { }, _clock);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Every limit of the API, also of a class that is added later.</summary>
    public static TheoryData<Type, string> AllLimits =>
        [.. typeof(Limit).Assembly.GetTypes()
            .SelectMany(type => type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(property => property.PropertyType == typeof(Limit))
            .Select(property => (property.DeclaringType!, property.Name))];

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "It did not happen");
            await Task.Delay(20, Cancel);
        }
    }

    private static bool IsForgotten(WeakReference key)
    {
        GC.Collect();
        return !key.IsAlive;
    }

    // Methods of their own, so that no variable of a test holds the key.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Enter(Limit limit)
    {
        var key = Guid.NewGuid().ToString();
        Assert.True(limit.TryEnter(key, out _));
        return new WeakReference(key);
    }

    // No database answers, so the record itself is only a line in the log.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Key, Task Saving) Refuse(Limit limit)
    {
        var key = Guid.NewGuid().ToString();
        return (new WeakReference(key), limit.RecordRefusalAsync(key, IPAddress.Loopback));
    }

    [Theory]
    [MemberData(nameof(AllLimits))]
    public async Task EveryLimitForgetsAKeyAfterItsWindowWithoutAnotherRequest(Type group, string name)
    {
        var limit = (Limit)group.GetProperty(name)!.GetValue(_app.Services.GetRequiredService(group))!;
        // The first run is a minute after the start.
        await UntilAsync(() => _clock.Waits.Contains(Minute));
        var window = name == nameof(ConnectionLimits.Logins) ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(1);
        var counted = Enter(limit);
        var (refused, saving) = Refuse(limit);
        await saving;
        _clock.Advance(Minute);
        var young = Enter(limit);

        _clock.Advance(window - Minute);

        await UntilAsync(() => IsForgotten(counted) && IsForgotten(refused));
        Assert.False(IsForgotten(young));
        _clock.Advance(Minute);
        await UntilAsync(() => IsForgotten(young));
    }

    [Fact]
    public async Task ARunThatFailsIsLoggedAndTheNextOneStillForgets()
    {
        var clock = new FailingClock(_clock);
        await using var app = _api.WithEndpoints(_ => { }, clock);
        var limit = app.Services.GetRequiredService<ConnectionLimits>().Logins;
        await UntilAsync(() => _clock.Waits.Contains(Minute));
        var key = Enter(limit);

        clock.Fails = true;
        _clock.Advance(TimeSpan.FromMinutes(15));
        await UntilAsync(() => Failures().Length == 1);
        Assert.False(IsForgotten(key));
        clock.Fails = false;
        _clock.Advance(Minute);

        await UntilAsync(() => IsForgotten(key));
        Assert.StartsWith("Error ", Assert.Single(Failures()), StringComparison.Ordinal);
        Assert.DoesNotContain("hidden-", Failures()[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStopEndsItsTimer()
    {
        using var client = _app.CreateClient();
        await UntilAsync(() => _clock.Waits.Contains(Minute));

        await _app.DisposeAsync();

        Assert.Empty(_clock.Waits);
    }

    private string[] Failures() =>
        [.. _api.Logs.Lines.Where(line => line.Contains(nameof(LimitCleanup), StringComparison.Ordinal))];

    /// <summary>Its timers work, but it does not tell the time while it fails.</summary>
    private sealed class FailingClock(StoppedClock clock) : TimeProvider
    {
        public volatile bool Fails;

        public override DateTimeOffset GetUtcNow() =>
            Fails ? throw new InvalidOperationException("hidden-message") : clock.GetUtcNow();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            clock.CreateTimer(callback, state, dueTime, period);
    }
}
