using System.Net;

namespace LightsOut.Api.Common.Security;

/// <summary>
/// Allows each key, such as a connection or an email address, <paramref name="number"/> requests in
/// any time as long as <paramref name="window"/>.
/// </summary>
public sealed class Limit(int number, TimeSpan window, TimeProvider time, SecurityRecorder recorder)
{
    private readonly SlidingWindow _requests = new(number, window, time);
    private readonly SlidingWindow _records = new(1, window, time);

    /// <inheritdoc cref="SlidingWindow.TryEnter"/>
    public bool TryEnter(string key, out TimeSpan wait) => _requests.TryEnter(key, out wait);

    /// <summary>
    /// Call it after each refusal. It saves a <c>limitReached</c> record, unless this key got one
    /// within the length of the window, so that a flood does not fill the table. It never fails: a record
    /// that cannot be saved is logged and not tried again in that time.
    /// </summary>
    public Task RecordRefusalAsync(string key, IPAddress ipAddress, Guid? accountId = null) =>
        _records.TryEnter(key, out _) ? recorder.SaveLimitReachedAsync(ipAddress, accountId) : Task.CompletedTask;

    /// <inheritdoc cref="SlidingWindow.RemoveOld()"/>
    public void RemoveOld()
    {
        _requests.RemoveOld();
        _records.RemoveOld();
    }
}
