using Ghru.Core.Configuration;
using Ghru.Core.GitHub;
using Ghru.Core.Releases;
using Ghru.Core.State;
using Ghru.Core.Versioning;

namespace Ghru.Core.Downloads;

public enum DownloadStatus
{
    Downloaded,
    AlreadyCached,
    NoMatchingRelease,
    NoAssetForPlatform,
    ChecksumMismatch,
    ChecksumUnavailable,
    Error,
    Skipped,
}

public sealed record DownloadOutcome(
    DownloadStatus Status,
    string? Version,
    string? Tag,
    string? AssetName,
    string? FilePath,
    string? Sha256,
    string? ErrorMessage);

/// <summary>
/// Orchestrates: pick the release/asset for the project's channel + platform, download it into
/// the cache (skipping if already cached), and verify its checksum. Verification failure deletes
/// the file so a corrupted/tampered download is never left in a state where an installer could
/// pick it up. Does not touch state — callers persist history/installedVersion as needed.
/// </summary>
public sealed class DownloadService
{
    private readonly IGitHubClient _gitHubClient;
    private readonly IAssetDownloader _downloader;
    private readonly string _cacheDir;
    private readonly bool _requireChecksum;

    public DownloadService(
        IGitHubClient gitHubClient, IAssetDownloader downloader, string cacheDir, bool requireChecksum)
    {
        _gitHubClient = gitHubClient;
        _downloader = downloader;
        _cacheDir = cacheDir;
        _requireChecksum = requireChecksum;
    }

    /// <param name="shouldDownload">
    /// Optional gate called with (version, tag) once the release and asset are resolved, before
    /// anything is downloaded. Returning false yields <see cref="DownloadStatus.Skipped"/>.
    /// </param>
    public async Task<DownloadOutcome> DownloadAsync(
        ProjectConfig project,
        string platformKey,
        string? explicitTag,
        CancellationToken cancellationToken,
        Func<string, string, bool>? shouldDownload = null)
    {
        try
        {
            var stableOnly = explicitTag is null && project.Channel == ReleaseChannel.Stable;
            var releases = await _gitHubClient
                .GetReleasesAsync(project.Repo, stableOnly, cancellationToken)
                .ConfigureAwait(false);

            var release = explicitTag is not null
                ? releases.FirstOrDefault(r => string.Equals(r.TagName, explicitTag, StringComparison.Ordinal))
                : ReleaseSelector.SelectRelease(releases, project, platformKey);

            if (release is null)
            {
                return new DownloadOutcome(
                    DownloadStatus.NoMatchingRelease, null, explicitTag, null, null, null, null);
            }

            var version = VersionComparer.StripPrefix(release.TagName, project.VersionPrefix);

            var asset = ReleaseSelector.SelectAsset(release, project, platformKey);
            if (asset is null)
            {
                return new DownloadOutcome(
                    DownloadStatus.NoAssetForPlatform, version, release.TagName, null, null, null, null);
            }

            if (shouldDownload is not null && !shouldDownload(version, release.TagName))
            {
                return new DownloadOutcome(
                    DownloadStatus.Skipped, version, release.TagName, asset.Name, null, null, null);
            }

            var destinationPath = DownloadCacheLayout.AssetPath(
                _cacheDir, project.Id, release.TagName, asset.Name);
            var alreadyCached = File.Exists(destinationPath);

            await _downloader
                .DownloadAsync(asset.BrowserDownloadUrl, destinationPath, progress: null, cancellationToken)
                .ConfigureAwait(false);

            var expectedSha256 = await ResolveExpectedSha256Async(
                project, release, asset, cancellationToken).ConfigureAwait(false);

            var verification = await ChecksumVerifier
                .VerifyAsync(destinationPath, expectedSha256, cancellationToken)
                .ConfigureAwait(false);

            if (verification.Outcome == VerificationOutcome.Mismatch)
            {
                TryDelete(destinationPath);
                return new DownloadOutcome(
                    DownloadStatus.ChecksumMismatch, version, release.TagName, asset.Name, null,
                    verification.ActualSha256,
                    $"Checksum mismatch for '{asset.Name}': expected {verification.ExpectedSha256}, got {verification.ActualSha256}.");
            }

            if (verification.Outcome == VerificationOutcome.NoChecksumAvailable && _requireChecksum)
            {
                TryDelete(destinationPath);
                return new DownloadOutcome(
                    DownloadStatus.ChecksumUnavailable, version, release.TagName, asset.Name, null, null,
                    $"No checksum available for '{asset.Name}' and --require-checksum was set.");
            }

            var status = alreadyCached ? DownloadStatus.AlreadyCached : DownloadStatus.Downloaded;
            var sha256 = verification.ActualSha256
                         ?? await ChecksumVerifier.ComputeSha256Async(destinationPath, cancellationToken).ConfigureAwait(false);

            return new DownloadOutcome(status, version, release.TagName, asset.Name, destinationPath, sha256, null);
        }
        catch (GitHubRateLimitException ex)
        {
            return new DownloadOutcome(DownloadStatus.Error, null, explicitTag, null, null, null, ex.Message);
        }
        catch (GitHubApiException ex)
        {
            return new DownloadOutcome(DownloadStatus.Error, null, explicitTag, null, null, null, ex.Message);
        }
        catch (HttpRequestException ex)
        {
            return new DownloadOutcome(DownloadStatus.Error, null, explicitTag, null, null, null, ex.Message);
        }
        catch (IOException ex)
        {
            return new DownloadOutcome(DownloadStatus.Error, null, explicitTag, null, null, null, ex.Message);
        }
    }

    private async Task<string?> ResolveExpectedSha256Async(
        ProjectConfig project, GitHubRelease release, GitHubAsset asset, CancellationToken cancellationToken)
    {
        var fromDigest = ChecksumVerifier.ParseSha256Digest(asset.Digest);
        if (fromDigest is not null)
        {
            return fromDigest;
        }

        if (project.Checksums is null)
        {
            return null;
        }

        var checksumsAsset = ReleaseSelector.SelectChecksumsAsset(release, project);
        if (checksumsAsset is null)
        {
            return null;
        }

        var checksumsPath = DownloadCacheLayout.AssetPath(
            _cacheDir, project.Id, release.TagName, checksumsAsset.Name);

        await _downloader
            .DownloadAsync(checksumsAsset.BrowserDownloadUrl, checksumsPath, progress: null, cancellationToken)
            .ConfigureAwait(false);

        var content = await File.ReadAllTextAsync(checksumsPath, cancellationToken).ConfigureAwait(false);
        return ChecksumVerifier.FindHashForAsset(content, asset.Name);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }
}
