namespace LightsOut.Api.AcceptanceTests.Support;

public static class TestData
{
    /// <summary>An address that no other test uses, so that it finds only its own emails.</summary>
    public static string NewEmail() => $"player-{Guid.NewGuid():N}@test.example";
}
