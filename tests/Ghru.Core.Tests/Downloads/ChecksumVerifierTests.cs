using Ghru.Core.Downloads;
using Xunit;

namespace Ghru.Core.Tests.Downloads;

public class ChecksumVerifierTests
{
    [Fact]
    public void ParseSha256Digest_ValidPrefix_ReturnsHash()
    {
        var result = ChecksumVerifier.ParseSha256Digest("sha256:ABCDEF0123");

        Assert.Equal("abcdef0123", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sha512:abcdef")]
    [InlineData("abcdef")]
    public void ParseSha256Digest_InvalidOrOtherAlgorithm_ReturnsNull(string? digest)
    {
        var result = ChecksumVerifier.ParseSha256Digest(digest);

        Assert.Null(result);
    }

    [Fact]
    public void FindHashForAsset_ExactFilenameMatch_ReturnsHash()
    {
        const string content = """
            abc123  tool-linux-amd64.tar.gz
            def456  tool-windows-amd64.msi
            """;

        var hash = ChecksumVerifier.FindHashForAsset(content, "tool-windows-amd64.msi");

        Assert.Equal("def456", hash);
    }

    [Fact]
    public void FindHashForAsset_LeadingAsteriskFromBinaryMode_IsStripped()
    {
        const string content = "abc123 *tool.zip";

        var hash = ChecksumVerifier.FindHashForAsset(content, "tool.zip");

        Assert.Equal("abc123", hash);
    }

    [Fact]
    public void FindHashForAsset_PathPrefixedFilename_MatchesBySuffix()
    {
        const string content = "abc123  dist/tool.zip";

        var hash = ChecksumVerifier.FindHashForAsset(content, "tool.zip");

        Assert.Equal("abc123", hash);
    }

    [Fact]
    public void FindHashForAsset_NoMatch_ReturnsNull()
    {
        const string content = "abc123  other-file.zip";

        var hash = ChecksumVerifier.FindHashForAsset(content, "tool.zip");

        Assert.Null(hash);
    }

    [Fact]
    public async Task VerifyAsync_NoExpectedHash_ReturnsNoChecksumAvailable()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            var result = await ChecksumVerifier.VerifyAsync(tempFile, null, CancellationToken.None);

            Assert.Equal(VerificationOutcome.NoChecksumAvailable, result.Outcome);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task VerifyAsync_MatchingHash_ReturnsVerified()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(tempFile, "hello world");
            var actual = await ChecksumVerifier.ComputeSha256Async(tempFile, CancellationToken.None);

            var result = await ChecksumVerifier.VerifyAsync(tempFile, actual, CancellationToken.None);

            Assert.Equal(VerificationOutcome.Verified, result.Outcome);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task VerifyAsync_MismatchedHash_ReturnsMismatch()
    {
        var tempFile = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(tempFile, "hello world");

            var result = await ChecksumVerifier.VerifyAsync(
                tempFile, "0000000000000000000000000000000000000000000000000000000000000000", CancellationToken.None);

            Assert.Equal(VerificationOutcome.Mismatch, result.Outcome);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }
}
