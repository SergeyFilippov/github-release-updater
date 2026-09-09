using Ghru.Core.Configuration;
using Ghru.Core.GitHub;
using Ghru.Core.Releases;
using Xunit;

namespace Ghru.Core.Tests.Releases;

public class ReleaseSelectorTests
{
    private static GitHubRelease Release(string tag, bool prerelease = false, params string[] assetNames) => new()
    {
        TagName = tag,
        Prerelease = prerelease,
        Assets = assetNames.Select(n => new GitHubAsset { Name = n }).ToList(),
    };

    [Fact]
    public void SelectRelease_StableChannel_SkipsPrereleases()
    {
        var releases = new List<GitHubRelease>
        {
            Release("v2.0.0-rc.1", prerelease: true),
            Release("v1.9.0"),
        };
        var project = new ProjectConfig { Channel = ReleaseChannel.Stable };

        var selected = ReleaseSelector.SelectRelease(releases, project, "win-x64");

        Assert.Equal("v1.9.0", selected!.TagName);
    }

    [Fact]
    public void SelectRelease_AnyChannel_IncludesPrereleases()
    {
        var releases = new List<GitHubRelease> { Release("v2.0.0-rc.1", prerelease: true) };
        var project = new ProjectConfig { Channel = ReleaseChannel.Any };

        var selected = ReleaseSelector.SelectRelease(releases, project, "win-x64");

        Assert.NotNull(selected);
    }

    [Fact]
    public void SelectRelease_TagPattern_FiltersNonMatchingTags()
    {
        var releases = new List<GitHubRelease>
        {
            Release("nightly-build-42"),
            Release("v1.0.0"),
        };
        var project = new ProjectConfig { Channel = ReleaseChannel.Any, TagPattern = @"^v\d+\.\d+\.\d+$" };

        var selected = ReleaseSelector.SelectRelease(releases, project, "win-x64");

        Assert.Equal("v1.0.0", selected!.TagName);
    }

    [Fact]
    public void SelectRelease_RequiresMatchingAssetForPlatform_WhenConfigured()
    {
        var releases = new List<GitHubRelease>
        {
            Release("v2.0.0", assetNames: ["tool-linux-amd64.tar.gz"]),
            Release("v1.0.0", assetNames: ["tool-windows-amd64.msi"]),
        };
        var project = new ProjectConfig
        {
            Channel = ReleaseChannel.Any,
            Assets = { ["win-x64"] = new AssetSelector { Match = @"windows-amd64\.msi$" } },
        };

        var selected = ReleaseSelector.SelectRelease(releases, project, "win-x64");

        Assert.Equal("v1.0.0", selected!.TagName);
    }

    [Fact]
    public void SelectRelease_NoAssetConfiguredForPlatform_DoesNotFilterByAsset()
    {
        var releases = new List<GitHubRelease> { Release("v1.0.0", assetNames: ["anything.zip"]) };
        var project = new ProjectConfig { Channel = ReleaseChannel.Any };

        var selected = ReleaseSelector.SelectRelease(releases, project, "win-x64");

        Assert.NotNull(selected);
    }

    [Fact]
    public void SelectRelease_NoEligibleRelease_ReturnsNull()
    {
        var releases = new List<GitHubRelease> { Release("v2.0.0-rc.1", prerelease: true) };
        var project = new ProjectConfig { Channel = ReleaseChannel.Stable };

        var selected = ReleaseSelector.SelectRelease(releases, project, "win-x64");

        Assert.Null(selected);
    }

    [Fact]
    public void SelectAsset_ReturnsFirstMatchingAssetName()
    {
        var release = Release("v1.0.0", assetNames: ["tool-linux.tar.gz", "tool-windows-amd64.msi"]);
        var project = new ProjectConfig
        {
            Assets = { ["win-x64"] = new AssetSelector { Match = @"windows-amd64\.msi$" } },
        };

        var asset = ReleaseSelector.SelectAsset(release, project, "win-x64");

        Assert.Equal("tool-windows-amd64.msi", asset!.Name);
    }

    [Fact]
    public void SelectAsset_NoSelectorForPlatform_ReturnsNull()
    {
        var release = Release("v1.0.0", assetNames: ["tool.zip"]);
        var project = new ProjectConfig();

        var asset = ReleaseSelector.SelectAsset(release, project, "win-x64");

        Assert.Null(asset);
    }
}
