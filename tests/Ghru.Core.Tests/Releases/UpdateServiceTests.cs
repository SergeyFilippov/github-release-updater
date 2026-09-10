using Ghru.Core.Configuration;
using Ghru.Core.Downloads;
using Ghru.Core.GitHub;
using Ghru.Core.Installers;
using Ghru.Core.Releases;
using Ghru.Core.State;
using Ghru.Core.Tests.Installers;
using Xunit;

namespace Ghru.Core.Tests.Releases;

public class UpdateServiceTests
{
    private sealed class FakeGitHubClient : IGitHubClient
    {
        private readonly IReadOnlyList<GitHubRelease> _releases;

        public int CallCount { get; private set; }

        public FakeGitHubClient(IReadOnlyList<GitHubRelease> releases) => _releases = releases;

        public Task<IReadOnlyList<GitHubRelease>> GetReleasesAsync(
            string repo, bool stableOnly, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(_releases);
        }
    }

    private sealed class FakeDownloader : IAssetDownloader
    {
        public Task<string> DownloadAsync(
            string url, string destinationPath, IProgress<long>? progress, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            File.WriteAllText(destinationPath, "payload");
            return Task.FromResult(destinationPath);
        }
    }

    private static GitHubRelease MakeRelease(string tag, string assetName) => new()
    {
        TagName = tag,
        Assets = [new GitHubAsset { Name = assetName, BrowserDownloadUrl = $"https://example.test/{assetName}" }],
    };

    private static (UpdateService Service, string TempDir, FakeGitHubClient GitHubClient) BuildService(
        GitHubRelease release, FakeProcessRunner processRunner)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        var gitHubClient = new FakeGitHubClient([release]);
        var downloadService = new DownloadService(gitHubClient, new FakeDownloader(), tempDir, requireChecksum: false);
        var installerRegistry = new InstallerRegistry(processRunner);
        var service = new UpdateService(
            downloadService, installerRegistry,
            binDir: Path.Combine(tempDir, "bin"), appImageDir: Path.Combine(tempDir, "apps"));
        return (service, tempDir, gitHubClient);
    }

    [Fact]
    public async Task UpdateAsync_SuccessfulInstall_RecordsInstalledVersionAndHistory()
    {
        var release = MakeRelease("v1.0.0", "tool.msi");
        var processRunner = new FakeProcessRunner(new ProcessRunResult(0, "", "", false));
        var (service, tempDir, _) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Installer = InstallerKind.Msi,
                Elevate = ElevationMode.Never,
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState();

            var outcome = await service.UpdateAsync(project, state, "win-x64", InstallMode.Install, force: false, downloadOnly: false, dryRun: false, CancellationToken.None);

            Assert.Equal(UpdateStatus.Installed, outcome.Status);
            Assert.Equal("1.0.0", state.InstalledVersion);
            Assert.NotNull(state.InstalledAt);
            Assert.Single(state.History);
            Assert.Equal(InstallResult.Success, state.History[0].Result);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateAsync_FailedInstall_DoesNotOverwriteInstalledVersionButRecordsFailure()
    {
        var release = MakeRelease("v2.0.0", "tool.msi");
        var processRunner = new FakeProcessRunner(new ProcessRunResult(1603, "", "boom", false));
        var (service, tempDir, _) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Installer = InstallerKind.Msi,
                Elevate = ElevationMode.Never,
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState { InstalledVersion = "1.0.0" };

            var outcome = await service.UpdateAsync(project, state, "win-x64", InstallMode.Update, force: false, downloadOnly: false, dryRun: false, CancellationToken.None);

            Assert.Equal(UpdateStatus.InstallFailed, outcome.Status);
            Assert.Equal("1.0.0", state.InstalledVersion);
            Assert.Single(state.History);
            Assert.Equal(InstallResult.Failed, state.History[0].Result);
            Assert.Contains("1603", state.History[0].ErrorExcerpt);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateAsync_DownloadOnly_DoesNotInvokeInstallerOrTouchInstalledVersion()
    {
        var release = MakeRelease("v1.0.0", "tool.msi");
        var processRunner = new FakeProcessRunner();
        var (service, tempDir, _) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Installer = InstallerKind.Msi,
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState();

            var outcome = await service.UpdateAsync(project, state, "win-x64", InstallMode.Install, force: false, downloadOnly: true, dryRun: false, CancellationToken.None);

            Assert.Equal(UpdateStatus.DownloadOnly, outcome.Status);
            Assert.Null(state.InstalledVersion);
            Assert.Empty(processRunner.Requests);
            Assert.Single(state.History);
            Assert.Equal(InstallResult.DownloadOnly, state.History[0].Result);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateAsync_DryRun_DoesNotInvokeInstallerOrTouchInstalledVersion()
    {
        var release = MakeRelease("v1.0.0", "tool.msi");
        var processRunner = new FakeProcessRunner();
        var (service, tempDir, _) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Installer = InstallerKind.Msi,
                Elevate = ElevationMode.Never,
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState();

            var outcome = await service.UpdateAsync(project, state, "win-x64", InstallMode.Install, force: false, downloadOnly: false, dryRun: true, CancellationToken.None);

            Assert.Equal(UpdateStatus.DryRun, outcome.Status);
            Assert.Contains("msiexec", outcome.CommandLine);
            Assert.Null(state.InstalledVersion);
            Assert.Empty(processRunner.Requests);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateAsync_RequiresElevationOnWindows_ReportsCommandWithoutRunning()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // Elevation reporting is Windows-specific; Unix takes the sudo-prefix path instead.
        }

        var release = MakeRelease("v1.0.0", "tool.msi");
        var processRunner = new FakeProcessRunner();
        var (service, tempDir, _) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Installer = InstallerKind.Msi,
                Elevate = ElevationMode.Always,
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState();

            var outcome = await service.UpdateAsync(project, state, "win-x64", InstallMode.Install, force: false, downloadOnly: false, dryRun: false, CancellationToken.None);

            Assert.Equal(UpdateStatus.RequiresElevationOnWindows, outcome.Status);
            Assert.Contains("msiexec", outcome.CommandLine);
            Assert.Empty(processRunner.Requests);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateAsync_NoMatchingRelease_ReturnsNoMatchingReleaseWithoutTouchingState()
    {
        var release = MakeRelease("v1.0.0", "tool-linux.tar.gz"); // no win-x64 asset -> no eligible release
        var processRunner = new FakeProcessRunner();
        var (service, tempDir, _) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState { InstalledVersion = "1.0.0" };

            var outcome = await service.UpdateAsync(project, state, "win-x64", InstallMode.Update, force: false, downloadOnly: false, dryRun: false, CancellationToken.None);

            Assert.Equal(UpdateStatus.NoMatchingRelease, outcome.Status);
            Assert.Equal("1.0.0", state.InstalledVersion);
            Assert.Empty(state.History);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateAsync_InstallModeWithExistingVersion_ReturnsAlreadyInstalledWithoutTouchingStateOrNetwork()
    {
        var release = MakeRelease("v2.0.0", "tool.msi");
        var processRunner = new FakeProcessRunner();
        var (service, tempDir, gitHubClient) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Installer = InstallerKind.Msi,
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState { InstalledVersion = "1.0.0" };

            var outcome = await service.UpdateAsync(
                project, state, "win-x64", InstallMode.Install, force: false, downloadOnly: false, dryRun: false, CancellationToken.None);

            Assert.Equal(UpdateStatus.AlreadyInstalled, outcome.Status);
            Assert.Equal("1.0.0", outcome.Version);
            Assert.Equal("1.0.0", state.InstalledVersion);
            Assert.Empty(state.History);
            Assert.Equal(0, gitHubClient.CallCount);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateAsync_InstallModeForceWithExistingVersion_ReinstallsAndOverwritesVersion()
    {
        var release = MakeRelease("v2.0.0", "tool.msi");
        var processRunner = new FakeProcessRunner(new ProcessRunResult(0, "", "", false));
        var (service, tempDir, _) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Installer = InstallerKind.Msi,
                Elevate = ElevationMode.Never,
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState { InstalledVersion = "1.0.0" };

            var outcome = await service.UpdateAsync(
                project, state, "win-x64", InstallMode.Install, force: true, downloadOnly: false, dryRun: false, CancellationToken.None);

            Assert.Equal(UpdateStatus.Installed, outcome.Status);
            Assert.Equal("2.0.0", state.InstalledVersion);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateAsync_UpdateModeWithNoExistingVersion_ReturnsNotInstalledWithoutTouchingStateOrNetwork()
    {
        var release = MakeRelease("v1.0.0", "tool.msi");
        var processRunner = new FakeProcessRunner();
        var (service, tempDir, gitHubClient) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Installer = InstallerKind.Msi,
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState();

            var outcome = await service.UpdateAsync(
                project, state, "win-x64", InstallMode.Update, force: false, downloadOnly: false, dryRun: false, CancellationToken.None);

            Assert.Equal(UpdateStatus.NotInstalled, outcome.Status);
            Assert.Null(state.InstalledVersion);
            Assert.Empty(state.History);
            Assert.Equal(0, gitHubClient.CallCount);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateAsync_UpdateModeForceWithNoExistingVersion_InstallsAnyway()
    {
        var release = MakeRelease("v1.0.0", "tool.msi");
        var processRunner = new FakeProcessRunner(new ProcessRunResult(0, "", "", false));
        var (service, tempDir, _) = BuildService(release, processRunner);
        try
        {
            var project = new ProjectConfig
            {
                Id = "tool",
                Repo = "owner/tool",
                Installer = InstallerKind.Msi,
                Elevate = ElevationMode.Never,
                Assets = { ["win-x64"] = new AssetSelector { Match = @"tool\.msi$" } },
            };
            var state = new ProjectState();

            var outcome = await service.UpdateAsync(
                project, state, "win-x64", InstallMode.Update, force: true, downloadOnly: false, dryRun: false, CancellationToken.None);

            Assert.Equal(UpdateStatus.Installed, outcome.Status);
            Assert.Equal("1.0.0", state.InstalledVersion);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
