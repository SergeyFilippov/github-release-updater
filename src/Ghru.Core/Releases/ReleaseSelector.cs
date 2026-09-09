using System.Text.RegularExpressions;
using Ghru.Core.Configuration;
using Ghru.Core.GitHub;

namespace Ghru.Core.Releases;

/// <summary>
/// Selects the best-matching release for a project's configured channel, optional tag pattern,
/// and current platform, out of a set of releases already fetched from GitHub.
/// </summary>
public static class ReleaseSelector
{
    /// <summary>
    /// Picks the newest eligible release: filtered by channel (stable excludes prereleases;
    /// prerelease/any include them), then by the optional tag pattern, then by having at least
    /// one asset matching the given platform key (when the project declares assets for it).
    /// Releases are assumed to be ordered newest-first, matching GitHub's API ordering.
    /// </summary>
    public static GitHubRelease? SelectRelease(
        IReadOnlyList<GitHubRelease> releases, ProjectConfig project, string platformKey)
    {
        var tagRegex = string.IsNullOrEmpty(project.TagPattern) ? null : new Regex(project.TagPattern);
        var assetSelector = project.Assets.GetValueOrDefault(platformKey);
        var assetRegex = assetSelector is null ? null : new Regex(assetSelector.Match);

        foreach (var release in releases)
        {
            if (project.Channel == ReleaseChannel.Stable && release.Prerelease)
            {
                continue;
            }

            if (tagRegex is not null && !tagRegex.IsMatch(release.TagName))
            {
                continue;
            }

            if (assetRegex is not null && !release.Assets.Any(a => assetRegex.IsMatch(a.Name)))
            {
                continue;
            }

            return release;
        }

        return null;
    }

    /// <summary>Finds the asset within a release matching the project's regex for the given platform.</summary>
    public static GitHubAsset? SelectAsset(GitHubRelease release, ProjectConfig project, string platformKey)
    {
        var assetSelector = project.Assets.GetValueOrDefault(platformKey);
        if (assetSelector is null)
        {
            return null;
        }

        var assetRegex = new Regex(assetSelector.Match);
        return release.Assets.FirstOrDefault(a => assetRegex.IsMatch(a.Name));
    }

    /// <summary>Finds the checksums-file asset within a release matching the project's regex, if configured.</summary>
    public static GitHubAsset? SelectChecksumsAsset(GitHubRelease release, ProjectConfig project)
    {
        if (project.Checksums is null)
        {
            return null;
        }

        var checksumsRegex = new Regex(project.Checksums.Match);
        return release.Assets.FirstOrDefault(a => checksumsRegex.IsMatch(a.Name));
    }
}
