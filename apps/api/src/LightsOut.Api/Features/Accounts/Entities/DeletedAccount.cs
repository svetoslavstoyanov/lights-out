namespace LightsOut.Api.Features.Accounts.Entities;

/// <summary>
/// Says for 30 days that an account was deleted, so that it can be deleted again after a restore of an
/// older backup. Only the cleanup and a restore use it.
/// </summary>
public class DeletedAccount
{
    public required Guid AccountId { get; set; }

    public required DateTimeOffset DeletedAt { get; set; }
}
