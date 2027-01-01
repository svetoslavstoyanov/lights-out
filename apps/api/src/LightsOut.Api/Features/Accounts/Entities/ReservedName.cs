namespace LightsOut.Api.Features.Accounts.Entities;

/// <summary>
/// The display name that a sign-up with the address of a confirmed account holds, as an unconfirmed
/// account would. Without it, the name would stay free and show that the address has an account.
/// </summary>
public class ReservedName
{
    /// <summary>A confirmed account. It has at most one reserved name.</summary>
    public Guid AccountId { get; set; }

    public required string NormalizedName { get; set; }

    /// <summary>The latest sign-up with the address of this account.</summary>
    public DateTimeOffset ReservedAt { get; set; }
}
