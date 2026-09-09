using Ghru.Core.Configuration;

namespace Ghru.Core.Installers;

public enum InstallOutcomeStatus
{
    Success,
    Failed,
    TimedOut,
    RequiresElevationOnWindows,
    DryRun,
}

public sealed record InstallOutcome(
    InstallOutcomeStatus Status,
    string CommandLine,
    int? ExitCode,
    string? StandardOutput,
    string? StandardError);

public sealed record InstallRequest(
    string FilePath,
    ProjectConfig Project,
    string BinDir,
    string AppImageDir,
    bool DryRun);

public interface IInstaller
{
    /// <summary>Which <see cref="InstallerKind"/> this implementation handles.</summary>
    InstallerKind Kind { get; }

    Task<InstallOutcome> InstallAsync(InstallRequest request, CancellationToken cancellationToken);
}
