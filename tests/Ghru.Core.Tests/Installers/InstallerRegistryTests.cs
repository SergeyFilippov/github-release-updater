using Ghru.Core.Configuration;
using Ghru.Core.Installers;
using Xunit;

namespace Ghru.Core.Tests.Installers;

public class InstallerRegistryTests
{
    private static InstallRequest Request(string filePath, ElevationMode elevate = ElevationMode.Never, bool dryRun = false) =>
        new(filePath, new ProjectConfig { Elevate = elevate }, BinDir: "bin", AppImageDir: "apps", dryRun);

    [Fact]
    public async Task MsiInstaller_NoElevationNeeded_RunsMsiexecWithSilentFlags()
    {
        var runner = new FakeProcessRunner(new ProcessRunResult(0, "", "", false));
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.Msi);

        var outcome = await installer.InstallAsync(Request("tool.msi"), CancellationToken.None);

        Assert.Equal(InstallOutcomeStatus.Success, outcome.Status);
        Assert.Equal("msiexec", runner.Requests[0].FileName);
        Assert.Contains("/qn", runner.Requests[0].Arguments);
        Assert.Contains("/norestart", runner.Requests[0].Arguments);
        Assert.Contains("tool.msi", runner.Requests[0].Arguments);
    }

    [Fact]
    public async Task MsiInstaller_CustomInstallerArgs_OverridesDefaultFlags()
    {
        var runner = new FakeProcessRunner(new ProcessRunResult(0, "", "", false));
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.Msi);
        var project = new ProjectConfig { Elevate = ElevationMode.Never, InstallerArgs = "/quiet" };

        await installer.InstallAsync(new InstallRequest("tool.msi", project, "bin", "apps", false), CancellationToken.None);

        Assert.Contains("/quiet", runner.Requests[0].Arguments);
        Assert.DoesNotContain("/qn", runner.Requests[0].Arguments);
    }

    [Fact]
    public async Task MsiInstaller_FailedExit_ReturnsFailedStatus()
    {
        var runner = new FakeProcessRunner(new ProcessRunResult(1603, "", "fatal error", false));
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.Msi);

        var outcome = await installer.InstallAsync(Request("tool.msi"), CancellationToken.None);

        Assert.Equal(InstallOutcomeStatus.Failed, outcome.Status);
        Assert.Equal(1603, outcome.ExitCode);
    }

    [Fact]
    public async Task MsiInstaller_TimedOut_ReturnsTimedOutStatus()
    {
        var runner = new FakeProcessRunner(new ProcessRunResult(-1, "", "", TimedOut: true));
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.Msi);

        var outcome = await installer.InstallAsync(Request("tool.msi"), CancellationToken.None);

        Assert.Equal(InstallOutcomeStatus.TimedOut, outcome.Status);
    }

    [Fact]
    public async Task MsiInstaller_DryRun_DoesNotInvokeProcessRunner()
    {
        var runner = new FakeProcessRunner();
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.Msi);

        var outcome = await installer.InstallAsync(Request("tool.msi", dryRun: true), CancellationToken.None);

        Assert.Equal(InstallOutcomeStatus.DryRun, outcome.Status);
        Assert.Contains("msiexec", outcome.CommandLine);
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task DebInstaller_AptGetSucceeds_DoesNotFallBackToDpkg()
    {
        var runner = new FakeProcessRunner(new ProcessRunResult(0, "", "", false));
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.Deb);

        var outcome = await installer.InstallAsync(Request("tool.deb"), CancellationToken.None);

        Assert.Equal(InstallOutcomeStatus.Success, outcome.Status);
        Assert.Single(runner.Requests);
        Assert.Equal("apt-get", runner.Requests[0].FileName);
    }

    [Fact]
    public async Task DebInstaller_AptGetFails_FallsBackToDpkgThenAptFixInstall()
    {
        var runner = new FakeProcessRunner(
            new ProcessRunResult(100, "", "apt-get failed", false),
            new ProcessRunResult(0, "", "", false),
            new ProcessRunResult(0, "", "", false));
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.Deb);

        var outcome = await installer.InstallAsync(Request("tool.deb"), CancellationToken.None);

        Assert.Equal(InstallOutcomeStatus.Success, outcome.Status);
        Assert.Equal(3, runner.Requests.Count);
        Assert.Equal("apt-get", runner.Requests[0].FileName);
        Assert.Equal("dpkg", runner.Requests[1].FileName);
        Assert.Equal("apt-get", runner.Requests[2].FileName);
    }

    [Fact]
    public async Task DebInstaller_AptGetAndDpkgBothFail_ReturnsDpkgFailure()
    {
        var runner = new FakeProcessRunner(
            new ProcessRunResult(100, "", "apt-get failed", false),
            new ProcessRunResult(1, "", "dpkg failed", false));
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.Deb);

        var outcome = await installer.InstallAsync(Request("tool.deb"), CancellationToken.None);

        Assert.Equal(InstallOutcomeStatus.Failed, outcome.Status);
        Assert.Equal(2, runner.Requests.Count);
    }

    [Fact]
    public async Task RpmInstaller_DnfFails_FallsBackToRpm()
    {
        var runner = new FakeProcessRunner(
            new ProcessRunResult(1, "", "dnf failed", false),
            new ProcessRunResult(0, "", "", false));
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.Rpm);

        var outcome = await installer.InstallAsync(Request("tool.rpm"), CancellationToken.None);

        Assert.Equal(InstallOutcomeStatus.Success, outcome.Status);
        Assert.Equal("dnf", runner.Requests[0].FileName);
        Assert.Equal("rpm", runner.Requests[1].FileName);
    }

    [Fact]
    public async Task NoneInstaller_AlwaysSucceedsWithoutRunningAnything()
    {
        var runner = new FakeProcessRunner();
        var registry = new InstallerRegistry(runner);
        var installer = registry.Get(InstallerKind.None);

        var outcome = await installer.InstallAsync(Request("tool.bin"), CancellationToken.None);

        Assert.Equal(InstallOutcomeStatus.Success, outcome.Status);
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task BinaryInstaller_CopiesFileToBinDir()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var sourceFile = Path.Combine(tempDir, "tool");
            await File.WriteAllTextAsync(sourceFile, "binary-content");
            var binDir = Path.Combine(tempDir, "bin");

            var runner = new FakeProcessRunner();
            var registry = new InstallerRegistry(runner);
            var installer = registry.Get(InstallerKind.Binary);
            var project = new ProjectConfig { Elevate = ElevationMode.Never };

            var outcome = await installer.InstallAsync(
                new InstallRequest(sourceFile, project, binDir, "apps", false), CancellationToken.None);

            Assert.Equal(InstallOutcomeStatus.Success, outcome.Status);
            Assert.True(File.Exists(Path.Combine(binDir, "tool")));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task AppImageInstaller_CopiesFileToAppImageDir()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var sourceFile = Path.Combine(tempDir, "tool.AppImage");
            await File.WriteAllTextAsync(sourceFile, "appimage-content");
            var appImageDir = Path.Combine(tempDir, "apps");

            var runner = new FakeProcessRunner();
            var registry = new InstallerRegistry(runner);
            var installer = registry.Get(InstallerKind.AppImage);
            var project = new ProjectConfig { Elevate = ElevationMode.Never };

            var outcome = await installer.InstallAsync(
                new InstallRequest(sourceFile, project, "bin", appImageDir, false), CancellationToken.None);

            Assert.Equal(InstallOutcomeStatus.Success, outcome.Status);
            Assert.True(File.Exists(Path.Combine(appImageDir, "tool.AppImage")));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
