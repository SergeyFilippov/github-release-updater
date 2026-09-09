using Ghru.Core.Versioning;
using Xunit;

namespace Ghru.Core.Tests.Versioning;

public class SemanticVersionTests
{
    [Theory]
    [InlineData("1.2.3")]
    [InlineData("0.0.1")]
    [InlineData("1.2.3-alpha")]
    [InlineData("1.2.3-alpha.1")]
    [InlineData("1.2.3+build.5")]
    [InlineData("1.2.3-rc.1+build.5")]
    public void TryParse_ValidSemVer_Succeeds(string input)
    {
        var result = SemanticVersion.TryParse(input, out var version);

        Assert.True(result);
        Assert.NotNull(version);
    }

    [Theory]
    [InlineData("1.2")]
    [InlineData("v1.2.3")]
    [InlineData("1.2.3.4")]
    [InlineData("")]
    [InlineData("latest")]
    public void TryParse_InvalidSemVer_Fails(string input)
    {
        var result = SemanticVersion.TryParse(input, out var version);

        Assert.False(result);
        Assert.Null(version);
    }

    [Theory]
    [InlineData("1.0.0", "2.0.0", -1)]
    [InlineData("2.0.0", "1.0.0", 1)]
    [InlineData("1.2.3", "1.2.3", 0)]
    [InlineData("1.0.0-alpha", "1.0.0", -1)]
    [InlineData("1.0.0", "1.0.0-alpha", 1)]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1", -1)]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta", -1)]
    [InlineData("1.0.0-alpha.beta", "1.0.0-beta", -1)]
    [InlineData("1.0.0-beta", "1.0.0-beta.2", -1)]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11", -1)]
    [InlineData("1.0.0-beta.11", "1.0.0-rc.1", -1)]
    [InlineData("1.0.0-rc.1", "1.0.0", -1)]
    public void Compare_FollowsSemVerPrecedenceRules(string left, string right, int expectedSign)
    {
        SemanticVersion.TryParse(left, out var a);
        SemanticVersion.TryParse(right, out var b);

        var result = SemanticVersion.Compare(a!, b!);

        Assert.Equal(expectedSign, Math.Sign(result));
    }
}
