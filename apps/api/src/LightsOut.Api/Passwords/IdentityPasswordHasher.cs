using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Passwords;

/// <summary>
/// Gives Identity our hasher. Its calls hold a thread while they wait for a place, so endpoints call
/// <see cref="Argon2idHasher"/> themselves.
/// </summary>
public sealed class IdentityPasswordHasher<TUser>(Argon2idHasher hasher) : IPasswordHasher<TUser>
    where TUser : class
{
    public string HashPassword(TUser user, string password) => hasher.Hash(password);

    public PasswordVerificationResult VerifyHashedPassword(TUser user, string hashedPassword, string providedPassword) =>
        hasher.Verify(hashedPassword, providedPassword);
}
