namespace LightsOut.Api.Common.Security;

/// <summary>
/// Gives each key at most <paramref name="places"/> places in any time as long as
/// <paramref name="length"/>. It is in memory, so a restart empties it.
/// </summary>
public sealed class SlidingWindow(int places, TimeSpan length, TimeProvider time)
{
    private readonly Lock _gate = new();
    // Every place that is still in the window, the oldest first. The same times, by key, below.
    private readonly Queue<(DateTimeOffset At, string Key)> _all = new();
    private readonly Dictionary<string, Queue<DateTimeOffset>> _byKey = [];

    /// <summary>
    /// Checks and takes a place in one step. A refused try takes none, and <paramref name="wait"/>
    /// is then the time until the next place is free.
    /// </summary>
    public bool TryEnter(string key, out TimeSpan wait)
    {
        lock (_gate)
        {
            var now = time.GetUtcNow();
            RemoveOld(now);
            if (!_byKey.TryGetValue(key, out var taken))
            {
                _byKey[key] = taken = new();
            }

            if (taken.Count >= places)
            {
                wait = taken.Peek() + length - now;
                return false;
            }

            taken.Enqueue(now);
            _all.Enqueue((now, key));
            wait = TimeSpan.Zero;
            return true;
        }
    }

    /// <summary>
    /// Forgets what has left the window. Every try does this too, for all keys, but on a quiet server
    /// the next one may come days later. It changes the result of no try.
    /// </summary>
    public void RemoveOld()
    {
        lock (_gate)
        {
            RemoveOld(time.GetUtcNow());
        }
    }

    private void RemoveOld(DateTimeOffset now)
    {
        while (_all.TryPeek(out var oldest) && oldest.At + length <= now)
        {
            _all.Dequeue();
            var taken = _byKey[oldest.Key];
            taken.Dequeue();
            if (taken.Count == 0)
            {
                _byKey.Remove(oldest.Key);
            }
        }
    }
}
