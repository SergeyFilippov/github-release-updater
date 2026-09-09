using Ghru.Core.Configuration;
using Ghru.Core.Installers;
using Ghru.Core.State;

namespace Ghru.Core.Releases;

public enum RollbackStatus
{
    Installed,
    DryRun,
    RequiresElevationOnWindows,
    NoPreviousSuccessfulInstall,
    TargetVersionNotFound,
    CachedInstallerMissing,
    InstallFailed,
    InstallTimedOut,
}

public sealed record RollbackOutcome(
    string ProjectId,
    RollbackStatus Status,
    string? Version,
    string? Tag,
    string? CommandLine,
    string? ErrorMessage);

/// <summary>
/// Reinstalls a previously cached, successfully-installed version of a project.
/// The target is either the most recent *other* successful history entry (default) or an
/// explicit version passed by the caller. Never re-downloads: if the cached installer file
/// for the target entry no longer exists (pruned, or the entry was never actually installed
/// with a cached file), the rollback fails with <see cref="RollbackStatus.CachedInstallerMissing"/>
/// rather than silently fetching a possibly-different build from GitHub.
/// </summary>
public sealed class RollbackService
{
    private readonly InstallerRegistry _installerRegistry;
    private readonly string _binDir;
    private readonly string _appImageDir;

    public RollbackService(InstallerRegistry installerRegistry, string binDir, string appImageDir)
    {
        _installerRegistry = installerRegistry;
        _binDir = binDir;
        _appImageDir = appImageDir;
    }

    public async Task<RollbackOutcome> RollbackAsync(
        ProjectConfig project,
        ProjectState state,
        string? targetVersion,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        InstallHistoryEntry? target;

        if (targetVersion is not null)
        {
            target = state.History.FirstOrDefault(h =>
                h.Result == InstallResult.Success &&
                string.Equals(h.Version, targetVersion, StringComparison.OrdinalIgnoreCase));

            if (target is null)
            {
                return new RollbackOutcome(
                    project.Id, RollbackStatus.TargetVersionNotFound, targetVersion, null, null,
                    $"No successful install of version '{targetVersion}' found in history for '{project.Id}'.");
            }
        }
        else
        {
            target = state.History.FirstOrDefault(h =>
                h.Result == InstallResult.Success &&
                !string.Equals(h.Version, state.InstalledVersion, StringComparison.OrdinalIgnoreCase));

            if (target is null)
            {
                return new RollbackOutcome(
                    project.Id, RollbackStatus.NoPreviousSuccessfulInstall, null, null, null,
                    $"No previous successful install found in history for '{project.Id}'.");
            }
        }

        if (string.IsNullOrEmpty(target.CachedInstallerPath) || !File.Exists(target.CachedInstallerPath))
        {
            return new RollbackOutcome(
                project.Id, RollbackStatus.CachedInstallerMissing, target.Version, target.Tag, null,
                $"Cached installer for '{target.Version}' ({target.Tag}) is no longer on disk: " +
                $"{target.CachedInstallerPath ?? "(no path recorded)"}. Run 'ghru download {project.Id} --version {target.Tag}' first.");
        }

        var installerKind = InstallerSelector.Resolve(project.Installer, target.CachedInstallerPath);
        var installer = _installerRegistry.Get(installerKind);
        var installRequest = new InstallRequest(target.CachedInstallerPath, project, _binDir, _appImageDir, dryRun);
        var installOutcome = await installer.InstallAsync(installRequest, cancellationToken).ConfigureAwait(false);

        switch (installOutcome.Status)
        {
            case InstallOutcomeStatus.DryRun:
                return new RollbackOutcome(
                    project.Id, RollbackStatus.DryRun, target.Version, target.Tag, installOutcome.CommandLine, null);

            case InstallOutcomeStatus.RequiresElevationOnWindows:
                return new RollbackOutcome(
                    project.Id, RollbackStatus.RequiresElevationOnWindows, target.Version, target.Tag,
                    installOutcome.CommandLine,
                    $"Run this command from an elevated (Administrator) prompt: {installOutcome.CommandLine}");

            case InstallOutcomeStatus.TimedOut:
                AppendHistory(state, target, InstallResult.Failed, $"Rollback installer timed out: {installOutcome.CommandLine}");
                return new RollbackOutcome(
                    project.Id, RollbackStatus.InstallTimedOut, target.Version, target.Tag, null,
                    $"Installer timed out: {installOutcome.CommandLine}");

            case InstallOutcomeStatus.Failed:
                AppendHistory(state, target, InstallResult.Failed,
                    $"Rollback installer exited with code {installOutcome.ExitCode}: {installOutcome.StandardError}");
                return new RollbackOutcome(
                    project.Id, RollbackStatus.InstallFailed, target.Version, target.Tag, null,
                    $"Installer exited with code {installOutcome.ExitCode}: {installOutcome.StandardError}");

            case InstallOutcomeStatus.Success:
            default:
                state.InstalledVersion = target.Version;
                state.InstalledAt = DateTimeOffset.UtcNow;
                AppendHistory(state, target, InstallResult.Success, errorExcerpt: null);
                return new RollbackOutcome(project.Id, RollbackStatus.Installed, target.Version, target.Tag, null, null);
        }
    }

    private static void AppendHistory(
        ProjectState state, InstallHistoryEntry target, InstallResult result, string? errorExcerpt)
    {
        state.History.Insert(0, new InstallHistoryEntry
        {
            Version = target.Version,
            Tag = target.Tag,
            AssetName = target.AssetName,
            CachedInstallerPath = target.CachedInstallerPath,
            Sha256 = target.Sha256,
            InstalledAt = DateTimeOffset.UtcNow,
            Result = result,
            ErrorExcerpt = errorExcerpt,
        });
    }
}
