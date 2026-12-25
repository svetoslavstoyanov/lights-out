using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using NSec.Cryptography;

namespace LightsOut.Api.Passwords;

/// <summary>
/// Hashes passwords with Argon2id. Each hash needs a place in <paramref name="places"/>, because it
/// uses 19 MiB and a whole processor. See docs/decisions/0005-password-hashing.md.
/// </summary>
public sealed partial class Argon2idHasher(SemaphoreSlim places)
{
    private const int MemoryInKibibytes = 19 * 1024;
    private const int Passes = 2;
    // The only sizes that Stored accepts.
    private const int SaltSize = 16;
    private const int HashSize = 32;

    /// <summary>Waits for its place without holding a thread.</summary>
    public async Task<string> HashAsync(string password)
    {
        await places.WaitAsync();
        return HashAndLeave(password);
    }

    /// <summary>
    /// Waits for its place without holding a thread. A damaged hash fails, and one with other
    /// settings than today's asks for a new hash.
    /// </summary>
    public async Task<PasswordVerificationResult> VerifyAsync(string hash, string password)
    {
        await places.WaitAsync();
        return VerifyAndLeave(hash, password);
    }

    /// <summary>For Identity only, whose interface cannot wait without holding a thread.</summary>
    internal string Hash(string password)
    {
        places.Wait();
        return HashAndLeave(password);
    }

    /// <inheritdoc cref="Hash"/>
    internal PasswordVerificationResult Verify(string hash, string password)
    {
        places.Wait();
        return VerifyAndLeave(hash, password);
    }

    private string HashAndLeave(string password)
    {
        try
        {
            var salt = RandomNumberGenerator.GetBytes(SaltSize);
            var hash = Derive(password, salt, MemoryInKibibytes, Passes);
            return $"$argon2id$v=19$m={MemoryInKibibytes},t={Passes},p=1${ToText(salt)}${ToText(hash)}";
        }
        finally
        {
            places.Release();
        }
    }

    private PasswordVerificationResult VerifyAndLeave(string hash, string password)
    {
        try
        {
            var stored = Stored().Match(hash);
            if (!stored.Success)
            {
                return PasswordVerificationResult.Failed;
            }

            var memory = int.Parse(stored.Groups["memory"].ValueSpan, CultureInfo.InvariantCulture);
            var passes = int.Parse(stored.Groups["passes"].ValueSpan, CultureInfo.InvariantCulture);
            var salt = Convert.FromBase64String(stored.Groups["salt"].Value + "==");
            var expected = Convert.FromBase64String(stored.Groups["hash"].Value + "=");
            if (!CryptographicOperations.FixedTimeEquals(Derive(password, salt, memory, passes), expected))
            {
                return PasswordVerificationResult.Failed;
            }

            return memory == MemoryInKibibytes && passes == Passes
                ? PasswordVerificationResult.Success
                : PasswordVerificationResult.SuccessRehashNeeded;
        }
        finally
        {
            places.Release();
        }
    }

    private static byte[] Derive(string password, byte[] salt, int memory, int passes)
    {
        var settings = new Argon2Parameters
        {
            DegreeOfParallelism = 1,
            MemorySize = memory,
            NumberOfPasses = passes,
        };
        return PasswordBasedKeyDerivationAlgorithm.Argon2id(settings)
            .DeriveBytes(Encoding.UTF8.GetBytes(password), salt, HashSize);
    }

    private static string ToText(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=');

    // The usual text form of Argon2 hashes, which other libraries read too. Version 19 is the only
    // one that libsodium makes. The number of digits keeps damaged settings from using up the
    // memory: less than 1 GiB and 100 passes.
    [GeneratedRegex(
        @"^\$argon2id\$v=19\$m=(?<memory>[1-9][0-9]{1,5}),t=(?<passes>[1-9][0-9]?),p=1"
        + @"\$(?<salt>[A-Za-z0-9+/]{22})\$(?<hash>[A-Za-z0-9+/]{43})\z")]
    private static partial Regex Stored();
}
