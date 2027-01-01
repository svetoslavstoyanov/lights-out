namespace LightsOut.Api.Features.Sessions.Entities;

/// <summary>One logged-in browser. Its cookie has the key, and the database only the hash of the key.</summary>
public class Session
{
    /// <summary>SHA-256 of the key.</summary>
    public required byte[] KeyHash { get; set; }

    public Guid AccountId { get; set; }

    public bool StayLoggedIn { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    /// <summary>The latest request that needed the session. It can be up to one minute behind.</summary>
    public DateTimeOffset LastActivityAt { get; set; }
}
