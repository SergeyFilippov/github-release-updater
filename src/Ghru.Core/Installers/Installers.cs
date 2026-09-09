using Ghru.Core.Configuration;

namespace Ghru.Core.Installers;

/// <summary>Windows MSI installer via msiexec, silent + no reboot by default.</summary>
internal sealed class MsiInstaller : ProcessInstallerBase, IInstaller
{
    public InstallerKind Kind => InstallerKind.Msi;

    public MsiInstaller(IProcessRunner processRunner) : base(processRunner)
    {
    }

    public Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken)
    {
        var args = new List<string> { "/i", request.FilePath };
        if (!string.IsNullOrWhiteSpace(request.Project.InstallerArgs))
        {
            args.AddRange(request.Project.InstallerArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
        else
        {
            args.AddRange(["/qn", "/norestart"]);
        }

        return RunInstallerAsync("msiexec", args, request.Project.Elevate, request.DryRun, cancellationToken);
    }
}

/// <summary>
/// Windows EXE installer. There's no universal silent flag across vendors, so by default this
/// runs the installer interactively; callers must set installerArgs explicitly for silent installs.
/// </summary>
internal sealed class ExeInstaller : ProcessInstallerBase, IInstaller
{
    public InstallerKind Kind => InstallerKind.Exe;

    public ExeInstaller(IProcessRunner processRunner) : base(processRunner)
    {
    }

    public Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken)
    {
        var args = string.IsNullOrWhiteSpace(request.Project.InstallerArgs)
            ? []
            : request.Project.InstallerArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

        return RunInstallerAsync(request.FilePath, args, request.Project.Elevate, request.DryRun, cancellationToken);
    }
}

/// <summary>Debian package installer: apt-get install, falling back to dpkg -i + apt-get -f install.</summary>
internal sealed class DebInstaller : ProcessInstallerBase, IInstaller
{
    public InstallerKind Kind => InstallerKind.Deb;

    public DebInstaller(IProcessRunner processRunner) : base(processRunner)
    {
    }

    public async Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken)
    {
        var outcome = await RunInstallerAsync(
            "apt-get", ["install", "-y", request.FilePath], request.Project.Elevate, request.DryRun, cancellationToken)
            .ConfigureAwait(false);

        if (outcome.Status != InstallOutcomeStatus.Failed || request.DryRun)
        {
            return outcome;
        }

        var dpkgOutcome = await RunInstallerAsync(
            "dpkg", ["-i", request.FilePath], request.Project.Elevate, request.DryRun, cancellationToken)
            .ConfigureAwait(false);

        if (dpkgOutcome.Status != InstallOutcomeStatus.Success)
        {
            return dpkgOutcome;
        }

        return await RunInstallerAsync(
            "apt-get", ["-f", "install", "-y"], request.Project.Elevate, request.DryRun, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>RPM package installer: dnf install, falling back to rpm -Uvh.</summary>
internal sealed class RpmInstaller : ProcessInstallerBase, IInstaller
{
    public InstallerKind Kind => InstallerKind.Rpm;

    public RpmInstaller(IProcessRunner processRunner) : base(processRunner)
    {
    }

    public async Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken)
    {
        var outcome = await RunInstallerAsync(
            "dnf", ["install", "-y", request.FilePath], request.Project.Elevate, request.DryRun, cancellationToken)
            .ConfigureAwait(false);

        if (outcome.Status != InstallOutcomeStatus.Failed || request.DryRun)
        {
            return outcome;
        }

        return await RunInstallerAsync(
            "rpm", ["-Uvh", request.FilePath], request.Project.Elevate, request.DryRun, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>macOS .pkg installer via the "installer" command-line tool.</summary>
internal sealed class PkgInstaller : ProcessInstallerBase, IInstaller
{
    public InstallerKind Kind => InstallerKind.Pkg;

    public PkgInstaller(IProcessRunner processRunner) : base(processRunner)
    {
    }

    public Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken) =>
        RunInstallerAsync(
            "installer", ["-pkg", request.FilePath, "-target", "/"], request.Project.Elevate, request.DryRun, cancellationToken);
}

/// <summary>
/// macOS .dmg: mounts the image, copies the first "*.app" bundle to /Applications, then detaches.
/// Runs as a sequence of hdiutil/cp/hdiutil commands rather than a single installer invocation.
/// </summary>
internal sealed class DmgInstaller : ProcessInstallerBase, IInstaller
{
    public InstallerKind Kind => InstallerKind.Dmg;

    public DmgInstaller(IProcessRunner processRunner) : base(processRunner)
    {
    }

    public async Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken)
    {
        var mountPoint = $"/Volumes/ghru-{Guid.NewGuid():N}";

        var attachOutcome = await RunInstallerAsync(
            "hdiutil", ["attach", request.FilePath, "-mountpoint", mountPoint, "-nobrowse", "-quiet"],
            ElevationMode.Never, request.DryRun, cancellationToken).ConfigureAwait(false);

        if (attachOutcome.Status != InstallOutcomeStatus.Success && !request.DryRun)
        {
            return attachOutcome;
        }

        try
        {
            if (request.DryRun)
            {
                return attachOutcome;
            }

            var appBundle = Directory.EnumerateDirectories(mountPoint, "*.app").FirstOrDefault();
            if (appBundle is null)
            {
                return new InstallOutcome(
                    InstallOutcomeStatus.Failed, attachOutcome.CommandLine, null, null,
                    $"No .app bundle found in mounted image at '{mountPoint}'.");
            }

            var copyOutcome = await RunInstallerAsync(
                "cp", ["-R", appBundle, "/Applications/"], request.Project.Elevate, request.DryRun, cancellationToken)
                .ConfigureAwait(false);

            return copyOutcome;
        }
        finally
        {
            if (!request.DryRun)
            {
                await RunInstallerAsync(
                    "hdiutil", ["detach", mountPoint, "-quiet"], ElevationMode.Never, dryRun: false, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }
}

/// <summary>
/// AppImage: not "installed" by the OS — copied to the configured AppImage directory and marked
/// executable. No elevation is ever needed since it's a user-directory file copy.
/// </summary>
internal sealed class AppImageInstaller : IInstaller
{
    public InstallerKind Kind => InstallerKind.AppImage;

    public Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken)
    {
        var destination = Path.Combine(request.AppImageDir, Path.GetFileName(request.FilePath));
        var commandLine = $"copy \"{request.FilePath}\" \"{destination}\" && chmod 755 \"{destination}\"";

        if (request.DryRun)
        {
            return Task.FromResult(new InstallOutcome(InstallOutcomeStatus.DryRun, commandLine, null, null, null));
        }

        Directory.CreateDirectory(request.AppImageDir);
        File.Copy(request.FilePath, destination, overwrite: true);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(destination,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }

        return Task.FromResult(new InstallOutcome(InstallOutcomeStatus.Success, commandLine, 0, null, null));
    }
}

/// <summary>
/// Bare executable: copied to the configured bin directory and marked executable (and, on
/// macOS, has the quarantine attribute cleared so Gatekeeper doesn't block first run).
/// </summary>
internal sealed class BinaryInstaller : IInstaller
{
    private readonly IProcessRunner _processRunner;

    public InstallerKind Kind => InstallerKind.Binary;

    public BinaryInstaller(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public async Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken)
    {
        var destination = Path.Combine(request.BinDir, Path.GetFileName(request.FilePath));
        var commandLine = $"copy \"{request.FilePath}\" \"{destination}\"";

        if (request.DryRun)
        {
            return new InstallOutcome(InstallOutcomeStatus.DryRun, commandLine, null, null, null);
        }

        Directory.CreateDirectory(request.BinDir);
        File.Copy(request.FilePath, destination, overwrite: true);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(destination,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }

        if (OperatingSystem.IsMacOS())
        {
            await _processRunner.RunAsync(
                new ProcessRunRequest("xattr", ["-d", "com.apple.quarantine", destination]), cancellationToken)
                .ConfigureAwait(false);
        }

        return new InstallOutcome(InstallOutcomeStatus.Success, commandLine, 0, null, null);
    }
}

/// <summary>Download-only: no installation action is performed.</summary>
internal sealed class NoneInstaller : IInstaller
{
    public InstallerKind Kind => InstallerKind.None;

    public Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new InstallOutcome(InstallOutcomeStatus.Success, "(none)", 0, null, null));
}
