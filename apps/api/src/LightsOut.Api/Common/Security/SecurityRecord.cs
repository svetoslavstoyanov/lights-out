using System.Net;

namespace LightsOut.Api.Common.Security;

public enum SecurityRecordType
{
    SignedUp,
    EmailConfirmed,
    LoggedIn,
    LoginFailed,
    LoggedOut,
    LoginLocked,
    PasswordReset,
    PasswordChanged,
    DisplayNameChanged,
    LimitReached,
    AccountDeleted,
}

/// <summary>One event around the security of accounts. It never holds a password, link or typed address.</summary>
public class SecurityRecord
{
    public long Id { get; set; }

    public SecurityRecordType Type { get; set; }

    public DateTimeOffset At { get; set; }

    public required IPAddress IpAddress { get; set; }

    /// <summary>Empty without a known account, and after the account is deleted.</summary>
    public Guid? AccountId { get; set; }
}
