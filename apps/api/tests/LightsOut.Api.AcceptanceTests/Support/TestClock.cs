namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>
/// The real time, which a test can move forward. A timer made with this clock goes off when its time
/// has come, whether by waiting or by moving. One that is overdue several times goes off once.
/// </summary>
public sealed class TestClock : TimeProvider
{
    private readonly Lock gate = new();
    private readonly List<ClockTimer> timers = [];
    private TimeSpan moved;

    private TimeSpan Moved
    {
        get
        {
            lock (gate)
            {
                return moved;
            }
        }
    }

    public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Moved;

    public override long GetTimestamp() =>
        System.GetTimestamp() + (long)(Moved.TotalSeconds * TimestampFrequency);

    /// <summary>
    /// Moves the time forward. Timers that are now due start at once, on other threads, so a test
    /// waits for what they do.
    /// </summary>
    public void Advance(TimeSpan by)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(by, TimeSpan.Zero);
        ClockTimer[] waiting;
        lock (gate)
        {
            moved += by;
            waiting = [.. timers];
        }

        foreach (var timer in waiting)
        {
            timer.Schedule();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ClockTimer(this, callback, state);
        lock (gate)
        {
            timers.Add(timer);
        }

        timer.Change(dueTime, period);
        return timer;
    }

    private sealed class ClockTimer : ITimer
    {
        private readonly TestClock clock;
        private readonly TimerCallback callback;
        private readonly object? state;
        private readonly ITimer real;
        private readonly Lock gate = new();
        private DateTimeOffset? due;
        private TimeSpan period;

        public ClockTimer(TestClock clock, TimerCallback callback, object? state)
        {
            this.clock = clock;
            this.callback = callback;
            this.state = state;
            real = System.CreateTimer(_ => GoOff(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (gate)
            {
                this.period = period;
                due = dueTime == Timeout.InfiniteTimeSpan ? null : clock.GetUtcNow() + dueTime;
            }

            Schedule();
            return true;
        }

        public void Schedule()
        {
            lock (gate)
            {
                if (due is not { } at)
                {
                    real.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                    return;
                }

                var wait = at - clock.GetUtcNow();
                real.Change(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
            }
        }

        public void Dispose()
        {
            lock (clock.gate)
            {
                clock.timers.Remove(this);
            }

            lock (gate)
            {
                due = null;
                real.Dispose();
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        private void GoOff()
        {
            bool isDue;
            lock (gate)
            {
                if (due is not { } at)
                {
                    return;
                }

                var now = clock.GetUtcNow();
                isDue = now >= at;
                if (isDue)
                {
                    due = period > TimeSpan.Zero ? now + period : null;
                }
            }

            Schedule();
            if (isDue)
            {
                callback(state);
            }
        }
    }
}
