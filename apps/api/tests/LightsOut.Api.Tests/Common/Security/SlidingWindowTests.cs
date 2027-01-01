using System.Runtime.CompilerServices;
using LightsOut.Api.Common.Security;

namespace LightsOut.Api.Tests.Common.Security;

public class SlidingWindowTests
{
    private readonly StoppedClock _clock = new();

    /// <summary>Null when the key got a place, otherwise the minutes until the next one.</summary>
    private static double? Try(SlidingWindow window, string key = "a") =>
        window.TryEnter(key, out var wait) ? null : wait.TotalMinutes;

    [Fact]
    public void TheWaitEndsWhenTheOldestPlaceLeavesTheWindow()
    {
        var window = new SlidingWindow(2, TimeSpan.FromMinutes(60), _clock);
        Assert.Null(Try(window));
        _clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Null(Try(window));

        // Refused ones take no place, so the wait does not get longer.
        Assert.Equal(40, Try(window));
        Assert.Equal(40, Try(window));
        _clock.Advance(TimeSpan.FromMinutes(40) - TimeSpan.FromTicks(1));
        Assert.NotNull(Try(window));

        _clock.Advance(TimeSpan.FromTicks(1));
        Assert.Null(Try(window));
        // The second place is 40 minutes old, so a window that starts again would let this pass.
        Assert.Equal(20, Try(window));
    }

    [Fact]
    public void KeysDoNotShareTheirPlaces()
    {
        var window = new SlidingWindow(1, TimeSpan.FromMinutes(60), _clock);

        Assert.Null(Try(window, "a"));
        Assert.Null(Try(window, "b"));
        Assert.NotNull(Try(window, "a"));
    }

    [Fact]
    public async Task ManyAtTheSameMomentGetOnlyTheAllowedPlaces()
    {
        var window = new SlidingWindow(10, TimeSpan.FromMinutes(60), _clock);
        using var start = new Barrier(8);

        var places = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                return Enumerable.Range(0, 1000).Count(_ => Try(window) is null);
            },
            TestContext.Current.CancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)));

        Assert.Equal(10, places.Sum());
    }

    [Fact]
    public void AKeyIsForgottenWhenItsPlacesHaveLeftTheWindow()
    {
        var window = new SlidingWindow(1, TimeSpan.FromMinutes(60), _clock);
        var key = EnterWithANewKey(window);
        GC.Collect();
        Assert.True(key.IsAlive);

        _clock.Advance(TimeSpan.FromMinutes(60));
        Try(window, "another");
        GC.Collect();

        Assert.False(key.IsAlive);
        GC.KeepAlive(window);
    }

    [Fact]
    public void RemovingOldPlacesForgetsThemAndKeepsThoseInTheWindow()
    {
        var window = new SlidingWindow(1, TimeSpan.FromMinutes(60), _clock);
        var old = EnterWithANewKey(window);
        _clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Null(Try(window, "young"));
        _clock.Advance(TimeSpan.FromMinutes(40) - TimeSpan.FromTicks(1));

        window.RemoveOld();
        GC.Collect();
        Assert.True(old.IsAlive);

        _clock.Advance(TimeSpan.FromTicks(1));
        window.RemoveOld();
        GC.Collect();
        Assert.False(old.IsAlive);
        Assert.Equal(20, Try(window, "young"));
    }

    // A method of its own, so that no variable of the test holds the key.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference EnterWithANewKey(SlidingWindow window)
    {
        var key = Guid.NewGuid().ToString();
        window.TryEnter(key, out _);
        return new WeakReference(key);
    }
}
