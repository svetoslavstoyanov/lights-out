using System.Collections.Concurrent;

namespace LightsOut.Api.Common.Security;

/// <summary>Makes the limits and knows them all, so that the <see cref="LimitCleanup"/> cannot miss one.</summary>
public sealed class Limits(TimeProvider time, SecurityRecorder recorder)
{
    // The groups of limits are made with the first request that needs them, perhaps several at once.
    private readonly ConcurrentQueue<Limit> _all = new();

    public Limit Create(int number, TimeSpan window)
    {
        var limit = new Limit(number, window, time, recorder);
        _all.Enqueue(limit);
        return limit;
    }

    /// <inheritdoc cref="SlidingWindow.RemoveOld()"/>
    public void RemoveOld()
    {
        foreach (var limit in _all)
        {
            limit.RemoveOld();
        }
    }
}
