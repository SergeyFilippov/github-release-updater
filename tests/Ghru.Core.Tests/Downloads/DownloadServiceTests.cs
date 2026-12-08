using Ghru.Core.Configuration;
using Ghru.Core.Downloads;
using Ghru.Core.GitHub;
using Xunit;

namespace Ghru.Core.Tests.Downloads;

public class DownloadServiceTests
{
    private sealed class FakeGitHubClient : IGitHubClient
    {
        private readonly IReadOnlyList<GitHubRelease> _releases;

        public FakeGitHubClient(IReadOnlyList<GitHubRelease> releases) => _releases = releases;

        public Task<IReadOnlyList<GitHubRelease>> GetReleasesAsync(
            string repo, bool stableOnly, CancellationToken cancellationToken) =>
            Task.FromResult(_releases);
    }

    private sealed class FakeDownloader : IAssetDownloader
    {
        private readonly Func<string, string> _contentForUrl;
        public List<string> DownloadedUrls { get; } = new();

        public FakeDownloader(Func<string, string> contentForUrl) => _contentForUrl = contentForUrl;

        public Task<string> DownloadAsync(
            string url, string destinationPath, IProgress<long>? progress, CancellationToken cancellationToken)
        {
            DownloadedUrls.Add(url);
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            File.WriteAllText(destinationPath, _contentForUrl(url));
            return Task.FromResult(destinationPath);
        }
    }

    private static GitHubRelease MakeRelease(string tag, string assetName, string? digest = null) => new()
    {
        TagName = tag,
        Prerelease = false,
        Draft = false,
        Assets =
        [
            new GitHubAsset { Name = assetName, BrowserDownloadUrl = $"https://example.test/{assetName}", Digest = digest },
        ],
    };

    [Fact]
    public async Task DownloadAsync_NoAssetDigestOrChecksums_ReturnsDownloadedWithoutVerification()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var release = MakeRelease("v1.0.0", "tool-windows-amd64.msi");
            var gitHubClient = new FakeGitHubClient([release]);
            var downloader = new FakeDownloader(_ => "payload");
            var service = new DownloadService(gitHubClient, downloader, tempDir, requireChecksum: false);

            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Assets = { ["win-x64"] = new AssetSelector { Match = @"windows-amd64\.msi$" } },
            };

            var outcome = await service.DownloadAsync(project, "win-x64", explicitTag: null, CancellationToken.None);

            Assert.Equal(DownloadStatus.Downloaded, outcome.Status);
            Assert.Equal("1.0.0", outcome.Version);
            Assert.NotNull(outcome.Sha256);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_MismatchedApiDigest_DeletesFileAndReturnsChecksumMismatch()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var release = MakeRelease("v1.0.0", "tool-windows-amd64.msi", digest: "sha256:0000000000000000000000000000000000000000000000000000000000000000");
            var gitHubClient = new FakeGitHubClient([release]);
            var downloader = new FakeDownloader(_ => "payload");
            var service = new DownloadService(gitHubClient, downloader, tempDir, requireChecksum: false);

            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Assets = { ["win-x64"] = new AssetSelector { Match = @"windows-amd64\.msi$" } },
            };

            var outcome = await service.DownloadAsync(project, "win-x64", explicitTag: null, CancellationToken.None);

            Assert.Equal(DownloadStatus.ChecksumMismatch, outcome.Status);
            Assert.Null(outcome.FilePath);
            var expectedPath = DownloadCacheLayout.AssetPath(tempDir, "tool", "v1.0.0", "tool-windows-amd64.msi");
            Assert.False(File.Exists(expectedPath));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_RequireChecksumWithNoneAvailable_FailsAndDeletesFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var release = MakeRelease("v1.0.0", "tool-windows-amd64.msi");
            var gitHubClient = new FakeGitHubClient([release]);
            var downloader = new FakeDownloader(_ => "payload");
            var service = new DownloadService(gitHubClient, downloader, tempDir, requireChecksum: true);

            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Assets = { ["win-x64"] = new AssetSelector { Match = @"windows-amd64\.msi$" } },
            };

            var outcome = await service.DownloadAsync(project, "win-x64", explicitTag: null, CancellationToken.None);

            Assert.Equal(DownloadStatus.ChecksumUnavailable, outcome.Status);
            Assert.Null(outcome.FilePath);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_NoReleaseHasMatchingAssetForPlatform_ReturnsNoMatchingRelease()
    {
        // ReleaseSelector filters out releases lacking a matching asset before DownloadService
        // ever sees them, so this surfaces as NoMatchingRelease rather than NoAssetForPlatform.
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var release = MakeRelease("v1.0.0", "tool-linux-amd64.tar.gz");
            var gitHubClient = new FakeGitHubClient([release]);
            var downloader = new FakeDownloader(_ => "payload");
            var service = new DownloadService(gitHubClient, downloader, tempDir, requireChecksum: false);

            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Assets = { ["win-x64"] = new AssetSelector { Match = @"windows-amd64\.msi$" } },
            };

            var outcome = await service.DownloadAsync(project, "win-x64", explicitTag: null, CancellationToken.None);

            Assert.Equal(DownloadStatus.NoMatchingRelease, outcome.Status);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_ExplicitTagWithoutMatchingAsset_ReturnsNoAssetForPlatform()
    {
        // Explicit --version bypasses ReleaseSelector's asset pre-filter, so this path is reachable
        // when the user pins a tag that predates the platform's asset naming convention.
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var release = MakeRelease("v1.0.0", "tool-linux-amd64.tar.gz");
            var gitHubClient = new FakeGitHubClient([release]);
            var downloader = new FakeDownloader(_ => "payload");
            var service = new DownloadService(gitHubClient, downloader, tempDir, requireChecksum: false);

            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Assets = { ["win-x64"] = new AssetSelector { Match = @"windows-amd64\.msi$" } },
            };

            var outcome = await service.DownloadAsync(project, "win-x64", explicitTag: "v1.0.0", CancellationToken.None);

            Assert.Equal(DownloadStatus.NoAssetForPlatform, outcome.Status);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_NoMatchingRelease_ReturnsNoMatchingRelease()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var gitHubClient = new FakeGitHubClient([]);
            var downloader = new FakeDownloader(_ => "payload");
            var service = new DownloadService(gitHubClient, downloader, tempDir, requireChecksum: false);

            var project = new ProjectConfig { Id = "tool", Repo = "owner/tool" };

            var outcome = await service.DownloadAsync(project, "win-x64", explicitTag: null, CancellationToken.None);

            Assert.Equal(DownloadStatus.NoMatchingRelease, outcome.Status);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_ChecksumsFileConfigured_UsedWhenNoApiDigest()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var release = new GitHubRelease
            {
                TagName = "v1.0.0",
                Assets =
                [
                    new GitHubAsset { Name = "tool.zip", BrowserDownloadUrl = "https://example.test/tool.zip" },
                    new GitHubAsset { Name = "checksums.txt", BrowserDownloadUrl = "https://example.test/checksums.txt" },
                ],
            };
            var gitHubClient = new FakeGitHubClient([release]);

            var downloader = new FakeDownloader(url => url.EndsWith("checksums.txt")
                ? "deadbeef  tool.zip"
                : "payload");
            var service = new DownloadService(gitHubClient, downloader, tempDir, requireChecksum: false);

            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.zip$" } },
                Checksums = new AssetSelector { Match = @"checksums\.txt$" },
            };

            var outcome = await service.DownloadAsync(project, "win-x64", explicitTag: null, CancellationToken.None);

            // "payload"'s real sha256 won't equal "deadbeef", so this exercises the checksums-file path and mismatch.
            Assert.Equal(DownloadStatus.ChecksumMismatch, outcome.Status);
            Assert.Contains(downloader.DownloadedUrls, u => u.EndsWith("checksums.txt"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_ShouldDownloadReturnsFalse_ReturnsSkippedWithoutDownloading()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var release = MakeRelease("v1.0.0", "tool-windows-amd64.msi");
            var downloader = new FakeDownloader(_ => "payload");
            var service = new DownloadService(new FakeGitHubClient([release]), downloader, tempDir, requireChecksum: false);
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Assets = { ["win-x64"] = new AssetSelector { Match = @"windows-amd64\.msi$" } },
            };
            (string Version, string Tag)? gateArgs = null;

            var outcome = await service.DownloadAsync(
                project, "win-x64", explicitTag: null, CancellationToken.None,
                shouldDownload: (version, tag) => { gateArgs = (version, tag); return false; });

            Assert.Equal(DownloadStatus.Skipped, outcome.Status);
            Assert.Equal("1.0.0", outcome.Version);
            Assert.Equal("v1.0.0", outcome.Tag);
            Assert.Null(outcome.FilePath);
            Assert.Equal(("1.0.0", "v1.0.0"), gateArgs);
            Assert.Empty(downloader.DownloadedUrls);
            Assert.False(Directory.Exists(tempDir));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_ShouldDownloadReturnsTrue_Downloads()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var release = MakeRelease("v1.0.0", "tool-windows-amd64.msi");
            var downloader = new FakeDownloader(_ => "payload");
            var service = new DownloadService(new FakeGitHubClient([release]), downloader, tempDir, requireChecksum: false);
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Assets = { ["win-x64"] = new AssetSelector { Match = @"windows-amd64\.msi$" } },
            };

            var outcome = await service.DownloadAsync(
                project, "win-x64", explicitTag: null, CancellationToken.None,
                shouldDownload: (_, _) => true);

            Assert.Equal(DownloadStatus.Downloaded, outcome.Status);
            Assert.Single(downloader.DownloadedUrls);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
