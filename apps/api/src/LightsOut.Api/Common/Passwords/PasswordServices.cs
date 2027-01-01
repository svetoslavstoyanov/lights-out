namespace LightsOut.Api.Common.Passwords;

public static class PasswordServices
{
    public static void AddPasswords(this IServiceCollection services) =>
        services.AddSingleton(new Argon2idHasher(new SemaphoreSlim(Environment.ProcessorCount)));
}
