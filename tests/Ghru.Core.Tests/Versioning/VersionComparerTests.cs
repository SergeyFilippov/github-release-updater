using Ghru.Core.Versioning;
using Xunit;

namespace Ghru.Core.Tests.Versioning;

public class VersionComparerTests
{
    [Theory]
    [InlineData("v1.0.0", "v", "1.0.0")]
    [InlineData("1.0.0", "v", "1.0.0")]
    [InlineData("release-1.0.0", "release-", "1.0.0")]
    public void StripPrefix_RemovesPrefixOnlyWhenFollowedByDigit(string input, string prefix, string expected)
    {
        var result = VersionComparer.StripPrefix(input, prefix);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void StripPrefix_DoesNotStripWhenRemainderIsNotDigitLed()
    {
        // "version" starts with "v" but the remainder "ersion" isn't a digit — must not strip.
        var result = VersionComparer.StripPrefix("version", "v");

        Assert.Equal("version", result);
    }

    [Theory]
    [InlineData("1.0.0", "2.0.0", VersionRelation.Older)]
    [InlineData("2.0.0", "1.0.0", VersionRelation.Newer)]
    [InlineData("1.0.0", "1.0.0", VersionRelation.Equal)]
    [InlineData("1.0.0-rc.1", "1.0.0", VersionRelation.Older)]
    public void Compare_SemVerInputs_UsesSemVerPrecedence(string left, string right, VersionRelation expected)
    {
        var result = VersionComparer.Compare(left, right);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("2026.01.5", "2026.01.6", VersionRelation.Older)]
    [InlineData("2026.1.10", "2026.1.2", VersionRelation.Newer)]
    [InlineData("2026.01.5", "2026.01.5", VersionRelation.Equal)]
    public void Compare_NonSemVerNumericTags_FallsBackToNaturalComparison(string left, string right, VersionRelation expected)
    {
        var result = VersionComparer.Compare(left, right);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("123abc", "abc123")]
    [InlineData("v1.2", "1.2.3")]
    public void Compare_IncompatibleShapes_ReturnsUnknown(string left, string right)
    {
        var result = VersionComparer.Compare(left, right);

        Assert.Equal(VersionRelation.Unknown, result);
    }

    [Fact]
    public void Compare_IdenticalStrings_ReturnsEqualWithoutParsing()
    {
        var result = VersionComparer.Compare("whatever-tag", "whatever-tag");

        Assert.Equal(VersionRelation.Equal, result);
    }
}
