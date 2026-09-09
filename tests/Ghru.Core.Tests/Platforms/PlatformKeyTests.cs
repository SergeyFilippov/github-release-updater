using Ghru.Core.Platforms;
using Xunit;

namespace Ghru.Core.Tests.Platforms;

public class PlatformKeyTests
{
    [Theory]
    [InlineData("win-x64", PlatformOs.Windows, PlatformArch.X64)]
    [InlineData("linux-x64", PlatformOs.Linux, PlatformArch.X64)]
    [InlineData("linux-arm64", PlatformOs.Linux, PlatformArch.Arm64)]
    [InlineData("osx-arm64", PlatformOs.OsX, PlatformArch.Arm64)]
    public void Parse_ValidKey_ReturnsExpectedOsAndArch(string input, PlatformOs expectedOs, PlatformArch expectedArch)
    {
        var key = PlatformKey.Parse(input);

        Assert.Equal(expectedOs, key.Os);
        Assert.Equal(expectedArch, key.Arch);
    }

    [Theory]
    [InlineData("win-x64")]
    [InlineData("linux-arm64")]
    [InlineData("osx-x64")]
    public void ToString_RoundTripsThroughParse(string input)
    {
        var key = PlatformKey.Parse(input);

        Assert.Equal(input, key.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("windows-x64")]
    [InlineData("win-amd64")]
    [InlineData("win")]
    [InlineData(null)]
    public void TryParse_InvalidKey_ReturnsFalse(string? input)
    {
        var result = PlatformKey.TryParse(input, out var key);

        Assert.False(result);
        Assert.Equal(default, key);
    }

    [Fact]
    public void Parse_InvalidKey_Throws()
    {
        Assert.Throws<FormatException>(() => PlatformKey.Parse("bogus"));
    }
}
