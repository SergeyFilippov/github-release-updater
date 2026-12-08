using Ghru.Core.Configuration;
using Ghru.Core.Downloads;
using Ghru.Core.Installers;
using Ghru.Core.State;
using Ghru.Core.Versioning;

namespace Ghru.Core.Releases;

public enum UpdateStatus
{
    Installed,
    DryRun,
    DownloadOnly,
    NoMatchingRelease,
    NoAssetForPlatform,
    ChecksumMismatch,
    ChecksumUnavailable,
    RequiresElevationOnWindows,
    InstallFailed,
    InstallTimedOut,
    Error,
    AlreadyInstalled,
    NotInstalled,
    UpToDate,
    Skipped,
}

/// <summary>
/// Which precondition <see cref="UpdateService.UpdateAsync"/> should enforce on
/// <see cref="ProjectState.InstalledVersion"/> before proceeding (unless <c>force</c> is set).
/// </summary>
public enum InstallMode
{
    /// <summary>Refuse if a version is already recorded as installed.</summary>
    Install,

    /// <summary>Refuse if no version is recorded as installed.</summary>
    Update,
}

public sealed record UpdateOutcome(
    string ProjectId,
    UpdateStatus Status,
    string? Version,
    string? Tag,
    string? CommandLine,
    string? ErrorMessage);

/// <summary>
/// Orchestrates a full update for one project: download (via <see cref="DownloadService"/>),
/// then either stop (download-only / dry-run) or hand the cached file to the resolved
/// <see cref="IInstaller"/>. On successful install, updates <see cref="ProjectState.InstalledVersion"/>
/// and appends a history entry; on failure, appends a "Failed" history entry without touching
/// InstalledVersion so a bad update never silently overwrites a known-good recorded version.
/// In <see cref="InstallMode.Update"/> (without force) nothing is downloaded or installed when the
/// recorded version is already equal to or newer than the latest release.
/// </summary>
public sealed class UpdateService
{
    private readonly DownloadService _downloadService;
    private readonly InstallerRegistry _installerRegistry;
    private readonly string _binDir;
    private readonly string _appImageDir;

    public UpdateService(
        DownloadService downloadService, InstallerRegistry installerRegistry, string binDir, string appImageDir)
    {
        _downloadService = downloadService;
        _installerRegistry = installerRegistry;
        _binDir = binDir;
        _appImageDir = appImageDir;
    }

    /// <param name="confirm">
    /// Optional confirmation called with (installedVersion, latestVersion) once an install is
    /// actually pending; returning false yields <see cref="UpdateStatus.Skipped"/>.
    /// </param>
    public async Task<UpdateOutcome> UpdateAsync(
        ProjectConfig project,
        ProjectState state,
        string platformKey,
        InstallMode mode,
        bool force,
        bool downloadOnly,
        bool dryRun,
        CancellationToken cancellationToken,
        Func<string?, string, bool>? confirm = null)
    {
        if (!force)
        {
            if (mode == InstallMode.Install && !string.IsNullOrEmpty(state.InstalledVersion))
            {
                return new UpdateOutcome(
                    project.Id, UpdateStatus.AlreadyInstalled, state.InstalledVersion, null, null, null);
            }

            if (mode == InstallMode.Update && string.IsNullOrEmpty(state.InstalledVersion))
            {
                return new UpdateOutcome(project.Id, UpdateStatus.NotInstalled, null, null, null, null);
            }
        }

        var upToDate = false;

        bool ShouldDownload(string version, string tag)
        {
            if (mode == InstallMode.Update && !force && !string.IsNullOrEmpty(state.InstalledVersion))
            {
                var relation = VersionComparer.Compare(state.InstalledVersion, version);
                if (relation is VersionRelation.Equal or VersionRelation.Newer)
                {
                    upToDate = true;
                    return false;
                }
            }

            return confirm?.Invoke(state.InstalledVersion, version) ?? true;
        }

        var downloadOutcome = await _downloadService
            .DownloadAsync(project, platformKey, explicitTag: null, cancellationToken, ShouldDownload)
            .ConfigureAwait(false);

        switch (downloadOutcome.Status)
        {
            case DownloadStatus.Skipped:
                return new UpdateOutcome(
                    project.Id,
                    upToDate ? UpdateStatus.UpToDate : UpdateStatus.Skipped,
                    upToDate ? state.InstalledVersion : downloadOutcome.Version,
                    downloadOutcome.Tag, null, null);
            case DownloadStatus.NoMatchingRelease:
                return new UpdateOutcome(project.Id, UpdateStatus.NoMatchingRelease, null, null, null, null);
            case DownloadStatus.NoAssetForPlatform:
                return new UpdateOutcome(
                    project.Id, UpdateStatus.NoAssetForPlatform, downloadOutcome.Version, downloadOutcome.Tag, null, null);
            case DownloadStatus.ChecksumMismatch:
                return new UpdateOutcome(
                    project.Id, UpdateStatus.ChecksumMismatch, downloadOutcome.Version, downloadOutcome.Tag, null,
                    downloadOutcome.ErrorMessage);
            case DownloadStatus.ChecksumUnavailable:
                return new UpdateOutcome(
                    project.Id, UpdateStatus.ChecksumUnavailable, downloadOutcome.Version, downloadOutcome.Tag, null,
                    downloadOutcome.ErrorMessage);
            case DownloadStatus.Error:
                return new UpdateOutcome(
                    project.Id, UpdateStatus.Error, null, null, null, downloadOutcome.ErrorMessage);
        }

        RecordHistory(state, downloadOutcome, InstallResult.DownloadOnly, errorExcerpt: null);

        if (downloadOnly)
        {
            return new UpdateOutcome(
                project.Id, UpdateStatus.DownloadOnly, downloadOutcome.Version, downloadOutcome.Tag,
                downloadOutcome.FilePath, null);
        }

        var installerKind = InstallerSelector.Resolve(project.Installer, downloadOutcome.FilePath!);
        var installer = _installerRegistry.Get(installerKind);

        var installRequest = new InstallRequest(
            downloadOutcome.FilePath!, project, _binDir, _appImageDir, dryRun);

        var installOutcome = await installer.InstallAsync(installRequest, cancellationToken).ConfigureAwait(false);

        return installOutcome.Status switch
        {
            InstallOutcomeStatus.DryRun => new UpdateOutcome(
                project.Id, UpdateStatus.DryRun, downloadOutcome.Version, downloadOutcome.Tag,
                installOutcome.CommandLine, null),

            InstallOutcomeStatus.RequiresElevationOnWindows => new UpdateOutcome(
                project.Id, UpdateStatus.RequiresElevationOnWindows, downloadOutcome.Version, downloadOutcome.Tag,
                installOutcome.CommandLine,
                $"Run this command from an elevated (Administrator) prompt: {installOutcome.CommandLine}"),

            InstallOutcomeStatus.TimedOut => FailAndRecord(
                project.Id, state, downloadOutcome, UpdateStatus.InstallTimedOut,
                $"Installer timed out: {installOutcome.CommandLine}"),

            InstallOutcomeStatus.Failed => FailAndRecord(
                project.Id, state, downloadOutcome, UpdateStatus.InstallFailed,
                $"Installer exited with code {installOutcome.ExitCode}: {installOutcome.StandardError}"),

            InstallOutcomeStatus.Success => SucceedAndRecord(project.Id, state, downloadOutcome),

            _ => new UpdateOutcome(project.Id, UpdateStatus.Error, downloadOutcome.Version, downloadOutcome.Tag, null, "Unknown install outcome."),
        };
    }

    private static UpdateOutcome SucceedAndRecord(string projectId, ProjectState state, DownloadOutcome downloadOutcome)
    {
        state.InstalledVersion = downloadOutcome.Version;
        state.InstalledAt = DateTimeOffset.UtcNow;

        UpdateLatestHistoryResult(state, InstallResult.Success, errorExcerpt: null);

        return new UpdateOutcome(projectId, UpdateStatus.Installed, downloadOutcome.Version, downloadOutcome.Tag, null, null);
    }

    private static UpdateOutcome FailAndRecord(
        string projectId, ProjectState state, DownloadOutcome downloadOutcome, UpdateStatus status, string errorMessage)
    {
        UpdateLatestHistoryResult(state, InstallResult.Failed, errorMessage);

        return new UpdateOutcome(projectId, status, downloadOutcome.Version, downloadOutcome.Tag, null, errorMessage);
    }

    private static void RecordHistory(
        ProjectState state, DownloadOutcome downloadOutcome, InstallResult result, string? errorExcerpt)
    {
        state.History.Insert(0, new InstallHistoryEntry
        {
            Version = downloadOutcome.Version!,
            Tag = downloadOutcome.Tag!,
            AssetName = downloadOutcome.AssetName,
            CachedInstallerPath = downloadOutcome.FilePath,
            Sha256 = downloadOutcome.Sha256,
            InstalledAt = DateTimeOffset.UtcNow,
            Result = result,
            ErrorExcerpt = errorExcerpt,
        });
    }

    private static void UpdateLatestHistoryResult(ProjectState state, InstallResult result, string? errorExcerpt)
    {
        if (state.History.Count == 0)
        {
            return;
        }

        state.History[0].Result = result;
        state.History[0].ErrorExcerpt = errorExcerpt;
    }
}
