using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Passwords;

public static class PasswordServices
{
    /// <summary>Replaces the hasher of Identity, whether Identity is added before or after this.</summary>
    public static void AddPasswords(this IServiceCollection services)
    {
        services.AddSingleton(new Argon2idHasher(new SemaphoreSlim(Environment.ProcessorCount)));
        services.AddSingleton(typeof(IPasswordHasher<>), typeof(IdentityPasswordHasher<>));
    }
}
