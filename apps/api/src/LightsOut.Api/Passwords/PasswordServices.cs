using LightsOut.Api.Accounts;
using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Passwords;

public static class PasswordServices
{
    /// <summary>
    /// Replaces the hasher of Identity, whether Identity is added before or after this. That needs the
    /// type <see cref="Account"/>: Identity's own hasher for it would win over one for every type.
    /// </summary>
    public static void AddPasswords(this IServiceCollection services)
    {
        services.AddSingleton(new Argon2idHasher(new SemaphoreSlim(Environment.ProcessorCount)));
        services.AddSingleton<IPasswordHasher<Account>, IdentityPasswordHasher<Account>>();
    }
}
