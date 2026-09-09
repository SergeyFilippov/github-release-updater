using Ghru.Core.Configuration;
using Ghru.Core.Installers;
using Ghru.Core.Releases;
using Ghru.Core.State;
using Ghru.Core.Tests.Installers;
using Xunit;

namespace Ghru.Core.Tests.Releases;

public class RollbackServiceTests
{
    private static string CreateTempFile(string tempDir, string name)
    {
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(tempDir, name);
        File.WriteAllText(path, "cached-installer");
        return path;
    }

    private static ProjectConfig MakeProject(string id = "tool") => new()
    {
        Id = id,
        Repo = "owner/tool",
        Installer = InstallerKind.Msi,
        Elevate = ElevationMode.Never,
    };

    [Fact]
    public async Task RollbackAsync_DefaultTarget_ReinstallsMostRecentOtherSuccessfulVersion()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var oldInstaller = CreateTempFile(tempDir, "tool-1.0.0.msi");
            var runner = new FakeProcessRunner(new ProcessRunResult(0, "", "", false));
            var registry = new InstallerRegistry(runner);
            var service = new RollbackService(registry, Path.Combine(tempDir, "bin"), Path.Combine(tempDir, "apps"));
            var project = MakeProject();
            var state = new ProjectState
            {
                InstalledVersion = "2.0.0",
                History =
                {
                    new InstallHistoryEntry { Version = "2.0.0", Tag = "v2.0.0", Result = InstallResult.Success, CachedInstallerPath = "gone.msi" },
                    new InstallHistoryEntry { Version = "1.0.0", Tag = "v1.0.0", Result = InstallResult.Success, CachedInstallerPath = oldInstaller },
                },
            };

            var outcome = await service.RollbackAsync(project, state, targetVersion: null, dryRun: false, CancellationToken.None);

            Assert.Equal(RollbackStatus.Installed, outcome.Status);
            Assert.Equal("1.0.0", outcome.Version);
            Assert.Equal("1.0.0", state.InstalledVersion);
            Assert.Equal(3, state.History.Count);
            Assert.Equal(InstallResult.Success, state.History[0].Result);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task RollbackAsync_ExplicitTargetVersion_ReinstallsThatVersion()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var v1Installer = CreateTempFile(tempDir, "tool-1.0.0.msi");
            var runner = new FakeProcessRunner(new ProcessRunResult(0, "", "", false));
            var registry = new InstallerRegistry(runner);
            var service = new RollbackService(registry, Path.Combine(tempDir, "bin"), Path.Combine(tempDir, "apps"));
            var project = MakeProject();
            var state = new ProjectState
            {
                InstalledVersion = "3.0.0",
                History =
                {
                    new InstallHistoryEntry { Version = "3.0.0", Tag = "v3.0.0", Result = InstallResult.Success, CachedInstallerPath = "gone3.msi" },
                    new InstallHistoryEntry { Version = "2.0.0", Tag = "v2.0.0", Result = InstallResult.Success, CachedInstallerPath = "gone2.msi" },
                    new InstallHistoryEntry { Version = "1.0.0", Tag = "v1.0.0", Result = InstallResult.Success, CachedInstallerPath = v1Installer },
                },
            };

            var outcome = await service.RollbackAsync(project, state, targetVersion: "1.0.0", dryRun: false, CancellationToken.None);

            Assert.Equal(RollbackStatus.Installed, outcome.Status);
            Assert.Equal("1.0.0", state.InstalledVersion);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task RollbackAsync_NoOtherSuccessfulInstall_ReturnsNoPreviousSuccessfulInstall()
    {
        var runner = new FakeProcessRunner();
        var registry = new InstallerRegistry(runner);
        var service = new RollbackService(registry, "bin", "apps");
        var project = MakeProject();
        var state = new ProjectState
        {
            InstalledVersion = "1.0.0",
            History = { new InstallHistoryEntry { Version = "1.0.0", Tag = "v1.0.0", Result = InstallResult.Success, CachedInstallerPath = "x.msi" } },
        };

        var outcome = await service.RollbackAsync(project, state, targetVersion: null, dryRun: false, CancellationToken.None);

        Assert.Equal(RollbackStatus.NoPreviousSuccessfulInstall, outcome.Status);
        Assert.Equal("1.0.0", state.InstalledVersion);
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task RollbackAsync_TargetVersionNotInHistory_ReturnsTargetVersionNotFound()
    {
        var runner = new FakeProcessRunner();
        var registry = new InstallerRegistry(runner);
        var service = new RollbackService(registry, "bin", "apps");
        var project = MakeProject();
        var state = new ProjectState { InstalledVersion = "1.0.0" };

        var outcome = await service.RollbackAsync(project, state, targetVersion: "9.9.9", dryRun: false, CancellationToken.None);

        Assert.Equal(RollbackStatus.TargetVersionNotFound, outcome.Status);
    }

    [Fact]
    public async Task RollbackAsync_CachedInstallerFileMissing_FailsWithoutRedownloading()
    {
        var runner = new FakeProcessRunner();
        var registry = new InstallerRegistry(runner);
        var service = new RollbackService(registry, "bin", "apps");
        var project = MakeProject();
        var state = new ProjectState
        {
            InstalledVersion = "2.0.0",
            History =
            {
                new InstallHistoryEntry { Version = "2.0.0", Tag = "v2.0.0", Result = InstallResult.Success, CachedInstallerPath = "gone2.msi" },
                new InstallHistoryEntry { Version = "1.0.0", Tag = "v1.0.0", Result = InstallResult.Success, CachedInstallerPath = "gone1.msi" },
            },
        };

        var outcome = await service.RollbackAsync(project, state, targetVersion: null, dryRun: false, CancellationToken.None);

        Assert.Equal(RollbackStatus.CachedInstallerMissing, outcome.Status);
        Assert.Equal("2.0.0", state.InstalledVersion);
        Assert.Empty(runner.Requests);
        Assert.Equal(2, state.History.Count); // no new entry appended on this failure path
    }

    [Fact]
    public async Task RollbackAsync_DryRun_DoesNotInvokeInstallerOrChangeInstalledVersion()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var oldInstaller = CreateTempFile(tempDir, "tool-1.0.0.msi");
            var runner = new FakeProcessRunner();
            var registry = new InstallerRegistry(runner);
            var service = new RollbackService(registry, Path.Combine(tempDir, "bin"), Path.Combine(tempDir, "apps"));
            var project = MakeProject();
            var state = new ProjectState
            {
                InstalledVersion = "2.0.0",
                History =
                {
                    new InstallHistoryEntry { Version = "2.0.0", Tag = "v2.0.0", Result = InstallResult.Success, CachedInstallerPath = "gone.msi" },
                    new InstallHistoryEntry { Version = "1.0.0", Tag = "v1.0.0", Result = InstallResult.Success, CachedInstallerPath = oldInstaller },
                },
            };

            var outcome = await service.RollbackAsync(project, state, targetVersion: null, dryRun: true, CancellationToken.None);

            Assert.Equal(RollbackStatus.DryRun, outcome.Status);
            Assert.Contains("msiexec", outcome.CommandLine);
            Assert.Equal("2.0.0", state.InstalledVersion);
            Assert.Empty(runner.Requests);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task RollbackAsync_InstallerFails_DoesNotOverwriteInstalledVersion()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var oldInstaller = CreateTempFile(tempDir, "tool-1.0.0.msi");
            var runner = new FakeProcessRunner(new ProcessRunResult(1603, "", "boom", false));
            var registry = new InstallerRegistry(runner);
            var service = new RollbackService(registry, Path.Combine(tempDir, "bin"), Path.Combine(tempDir, "apps"));
            var project = MakeProject();
            var state = new ProjectState
            {
                InstalledVersion = "2.0.0",
                History =
                {
                    new InstallHistoryEntry { Version = "2.0.0", Tag = "v2.0.0", Result = InstallResult.Success, CachedInstallerPath = "gone.msi" },
                    new InstallHistoryEntry { Version = "1.0.0", Tag = "v1.0.0", Result = InstallResult.Success, CachedInstallerPath = oldInstaller },
                },
            };

            var outcome = await service.RollbackAsync(project, state, targetVersion: null, dryRun: false, CancellationToken.None);

            Assert.Equal(RollbackStatus.InstallFailed, outcome.Status);
            Assert.Equal("2.0.0", state.InstalledVersion);
            Assert.Equal(3, state.History.Count);
            Assert.Equal(InstallResult.Failed, state.History[0].Result);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
