using Ghru.Core.Configuration;
using Ghru.Core.GitHub;
using Ghru.Core.State;
using Ghru.Core.Versioning;

namespace Ghru.Core.Releases;

public enum CheckStatus
{
    UpToDate,
    Outdated,
    Unknown,
    NoInstalledVersion,
    NoMatchingRelease,
    Error,
}

public sealed record ProjectCheckResult(
    string Id,
    string Repo,
    CheckStatus Status,
    string? InstalledVersion,
    string? LatestVersion,
    string? LatestTag,
    string? ReleaseUrl,
    string? ErrorMessage);

/// <summary>
/// Orchestrates fetching releases, selecting the best match for the project's channel/platform,
/// comparing against the recorded installed version, and persisting latestKnown*/lastCheckedAt
/// into state. Does not mutate installedVersion — that stays under set-version/install control.
/// </summary>
public sealed class CheckService
{
    private readonly IGitHubClient _gitHubClient;

    public CheckService(IGitHubClient gitHubClient)
    {
        _gitHubClient = gitHubClient;
    }

    public async Task<ProjectCheckResult> CheckProjectAsync(
        ProjectConfig project,
        ProjectState state,
        string platformKey,
        CancellationToken cancellationToken)
    {
        try
        {
            var stableOnly = project.Channel == ReleaseChannel.Stable;
            var releases = await _gitHubClient
                .GetReleasesAsync(project.Repo, stableOnly, cancellationToken)
                .ConfigureAwait(false);

            var release = ReleaseSelector.SelectRelease(releases, project, platformKey);

            state.LastCheckedAt = DateTimeOffset.UtcNow;

            if (release is null)
            {
                return new ProjectCheckResult(
                    project.Id, project.Repo, CheckStatus.NoMatchingRelease,
                    state.InstalledVersion, null, null, null, null);
            }

            var latestVersion = VersionComparer.StripPrefix(release.TagName, project.VersionPrefix);
            state.LatestKnownVersion = latestVersion;
            state.LatestKnownTag = release.TagName;

            if (string.IsNullOrEmpty(state.InstalledVersion))
            {
                return new ProjectCheckResult(
                    project.Id, project.Repo, CheckStatus.NoInstalledVersion,
                    null, latestVersion, release.TagName, release.HtmlUrl, null);
            }

            var relation = VersionComparer.Compare(state.InstalledVersion, latestVersion);
            var status = relation switch
            {
                VersionRelation.Older => CheckStatus.Outdated,
                VersionRelation.Equal => CheckStatus.UpToDate,
                VersionRelation.Newer => CheckStatus.UpToDate,
                VersionRelation.Unknown => CheckStatus.Unknown,
                _ => CheckStatus.Unknown,
            };

            return new ProjectCheckResult(
                project.Id, project.Repo, status,
                state.InstalledVersion, latestVersion, release.TagName, release.HtmlUrl, null);
        }
        catch (GitHubRateLimitException ex)
        {
            return new ProjectCheckResult(
                project.Id, project.Repo, CheckStatus.Error,
                state.InstalledVersion, null, null, null, ex.Message);
        }
        catch (GitHubApiException ex)
        {
            return new ProjectCheckResult(
                project.Id, project.Repo, CheckStatus.Error,
                state.InstalledVersion, null, null, null, ex.Message);
        }
        catch (HttpRequestException ex)
        {
            return new ProjectCheckResult(
                project.Id, project.Repo, CheckStatus.Error,
                state.InstalledVersion, null, null, null, ex.Message);
        }
        catch (IOException ex)
        {
            return new ProjectCheckResult(
                project.Id, project.Repo, CheckStatus.Error,
                state.InstalledVersion, null, null, null, ex.Message);
        }
    }
}
