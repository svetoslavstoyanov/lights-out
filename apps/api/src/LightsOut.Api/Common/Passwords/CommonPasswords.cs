namespace LightsOut.Api.Common.Passwords;

/// <summary>Knows the passwords of at least 12 characters that many people use.</summary>
public static class CommonPasswords
{
    private const string List = "common-passwords.txt";

    private static readonly HashSet<string> All = Read();

    /// <summary>Whether the password is on the list, in any mix of upper and lower case.</summary>
    public static bool Contains(string password) => All.Contains(password);

    private static HashSet<string> Read()
    {
        using var reader = new StreamReader(typeof(CommonPasswords).Assembly.GetManifestResourceStream(List)!);
        var passwords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } password)
        {
            passwords.Add(password);
        }

        return passwords;
    }
}
