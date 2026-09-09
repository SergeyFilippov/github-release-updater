using System.Security.Cryptography;

namespace Ghru.Core.Downloads;

public enum VerificationOutcome
{
    Verified,
    Mismatch,
    NoChecksumAvailable,
}

public sealed record VerificationResult(VerificationOutcome Outcome, string? ExpectedSha256, string? ActualSha256);

/// <summary>
/// Verifies a downloaded file's SHA-256 against, in priority order: the release asset's
/// API-reported digest, or a hash parsed from a downloaded checksums file. Neither present
/// means <see cref="VerificationOutcome.NoChecksumAvailable"/> — callers decide whether that's
/// a hard failure (--require-checksum) or just a warning.
/// </summary>
public static class ChecksumVerifier
{
    public static async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(filePath);
        var hashBytes = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexStringLower(hashBytes);
    }

    /// <summary>Parses a GitHub asset "digest" field, e.g. "sha256:abcdef...". Returns null for other algorithms.</summary>
    public static string? ParseSha256Digest(string? digest)
    {
        if (string.IsNullOrEmpty(digest))
        {
            return null;
        }

        const string prefix = "sha256:";
        return digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? digest[prefix.Length..].Trim().ToLowerInvariant()
            : null;
    }

    /// <summary>
    /// Parses a checksums text file (lines of "&lt;hex-hash&gt;  &lt;filename&gt;", optionally
    /// with a leading "*" before the filename as produced by sha256sum --binary) and looks up
    /// the hash for <paramref name="assetName"/>. Matching is by exact filename, then by
    /// filename suffix to tolerate leading path segments in the checksums file.
    /// </summary>
    public static string? FindHashForAsset(string checksumsFileContent, string assetName)
    {
        string? suffixMatch = null;

        foreach (var rawLine in checksumsFileContent.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var parts = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
            {
                continue;
            }

            var hash = parts[0].Trim();
            var name = parts[1].TrimStart('*').Trim();

            if (string.Equals(name, assetName, StringComparison.Ordinal))
            {
                return hash.ToLowerInvariant();
            }

            if (suffixMatch is null && name.EndsWith("/" + assetName, StringComparison.Ordinal))
            {
                suffixMatch = hash.ToLowerInvariant();
            }
        }

        return suffixMatch;
    }

    public static async Task<VerificationResult> VerifyAsync(
        string filePath, string? expectedSha256, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(expectedSha256))
        {
            return new VerificationResult(VerificationOutcome.NoChecksumAvailable, null, null);
        }

        var actual = await ComputeSha256Async(filePath, cancellationToken).ConfigureAwait(false);
        var expected = expectedSha256.Trim().ToLowerInvariant();

        return string.Equals(actual, expected, StringComparison.Ordinal)
            ? new VerificationResult(VerificationOutcome.Verified, expected, actual)
            : new VerificationResult(VerificationOutcome.Mismatch, expected, actual);
    }
}
