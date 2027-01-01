namespace LightsOut.Api.Features.Sessions.Entities;

/// <summary>The recent login attempts for one email address, with or without an account.</summary>
public class LoginAttempts
{
    /// <summary>SHA-256 of the normalised address.</summary>
    public required byte[] EmailHash { get; set; }

    public List<DateTimeOffset> Attempts { get; set; } = [];

    public DateTimeOffset? LockedUntil { get; set; }
}
