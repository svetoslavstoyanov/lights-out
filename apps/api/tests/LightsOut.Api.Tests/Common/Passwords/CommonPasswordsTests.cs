using LightsOut.Api.Common.Passwords;

namespace LightsOut.Api.Tests.Common.Passwords;

public class CommonPasswordsTests
{
    [Theory]
    [InlineData("123qweasdzxc")] // The first line of the list.
    [InlineData("vaazyGQMGuBAY")] // The last one.
    [InlineData("1Q2W3E4R5T6Y")]
    [InlineData("webuivalidat")] // "WebUIValidat" in the list.
    public void ACommonPasswordIsFoundInUpperAndLowerCase(string password) =>
        Assert.True(CommonPasswords.Contains(password));

    [Theory]
    [InlineData("correct horse battery staple")]
    [InlineData("123qweasdzxc ")]
    [InlineData("")]
    public void AnotherPasswordIsNotFound(string password) => Assert.False(CommonPasswords.Contains(password));
}
