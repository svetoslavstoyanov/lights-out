using System.Runtime.CompilerServices;

namespace LightsOut.Api.TestSupport;

/// <summary>
/// Settings that the API needs to start and that most tests do not use. A test host that needs
/// others sets its own, which win over these.
/// </summary>
internal static class HostSettings
{
    [ModuleInitializer]
    internal static void Set()
    {
        // Nothing answers there.
        Environment.SetEnvironmentVariable("SMTP_URL", "smtp://127.0.0.1:1");
        Environment.SetEnvironmentVariable("WEB_URL", "http://localhost");
    }
}
