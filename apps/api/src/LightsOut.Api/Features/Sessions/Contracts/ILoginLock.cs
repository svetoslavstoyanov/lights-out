using System.Net;

namespace LightsOut.Api.Features.Sessions.Contracts;

/// <summary>
/// Locks an email address after 5 wrong passwords, with or without an account. Whoever checks a
/// password calls <see cref="TryStartAsync"/> before it, and one of the others after it. Every address
/// here is a normalised one. Whoever needs the row of an account too locks that one first, so that
/// nobody waits in a circle.
/// </summary>
public interface ILoginLock
{
    /// <summary>
    /// Counts an attempt before its password is checked, so that many at the same moment cannot pass
    /// together. The result is null if the password may be checked. Otherwise it is the time to wait,
    /// and nothing has changed. It is saved at once, in a transaction of its own.
    /// </summary>
    Task<TimeSpan?> TryStartAsync(string email);

    /// <summary>
    /// Records a wrong password. After the last attempt that was left, the lock starts. It is saved at once,
    /// in a transaction of its own, which waits for the account. So the caller must not have locked that.
    /// </summary>
    Task FailAsync(string email, IPAddress visitor);

    /// <summary>After the right password, in the transaction of the caller.</summary>
    Task ForgetAsync(string email);
}
