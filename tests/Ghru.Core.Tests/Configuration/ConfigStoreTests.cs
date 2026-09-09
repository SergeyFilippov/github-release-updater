using Ghru.Core.Configuration;
using Ghru.Core.Tests.TestSupport;
using Xunit;

namespace Ghru.Core.Tests.Configuration;

public class ConfigStoreTests
{
    [Fact]
    public void Exists_NoFileWritten_ReturnsFalse()
    {
        using var paths = new TempGhruPaths();
        var store = new ConfigStore(paths);

        Assert.False(store.Exists());
    }

    [Fact]
    public void Load_MissingFile_Throws()
    {
        using var paths = new TempGhruPaths();
        var store = new ConfigStore(paths);

        Assert.Throws<FileNotFoundException>(() => store.Load());
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllFields()
    {
        using var paths = new TempGhruPaths();
        var store = new ConfigStore(paths);

        var original = new RootConfig
        {
            Platform = new PlatformOverride { Os = "linux", Arch = "arm64" },
            GitHub = new GitHubOptions { TokenEnvVar = "MY_TOKEN", ApiBaseUrl = "https://example.test" },
            Defaults = new DefaultsOptions { Channel = ReleaseChannel.Any, VerifyChecksums = false, ConfirmBeforeInstall = false },
            Paths = new PathsOptions { CacheDir = "/tmp/cache", AppImageDir = "/opt/apps", BinDir = "/usr/local/bin" },
        };
        original.Projects.Add(new ProjectConfig
        {
            Id = "helm",
            Repo = "helm/helm",
            Channel = ReleaseChannel.Stable,
            TagPattern = "^v\\d+",
            VersionPrefix = "v",
            Assets =
            {
                ["win-x64"] = new AssetSelector { Match = "windows-amd64\\.msi$" },
                ["linux-x64"] = new AssetSelector { Match = "linux-amd64\\.deb$" },
            },
            Checksums = new AssetSelector { Match = "SHA256SUMS$" },
            Installer = InstallerKind.Msi,
            InstallerArgs = "/qn",
            Elevate = ElevationMode.Always,
        });

        store.Save(original);

        Assert.True(store.Exists());
        var loaded = store.Load();

        Assert.Equal(original.SchemaVersion, loaded.SchemaVersion);
        Assert.Equal(original.Platform!.Os, loaded.Platform!.Os);
        Assert.Equal(original.Platform!.Arch, loaded.Platform!.Arch);
        Assert.Equal(original.GitHub.TokenEnvVar, loaded.GitHub.TokenEnvVar);
        Assert.Equal(original.GitHub.ApiBaseUrl, loaded.GitHub.ApiBaseUrl);
        Assert.Equal(original.Defaults.Channel, loaded.Defaults.Channel);
        Assert.Equal(original.Defaults.VerifyChecksums, loaded.Defaults.VerifyChecksums);
        Assert.Equal(original.Paths.CacheDir, loaded.Paths.CacheDir);

        Assert.Single(loaded.Projects);
        var project = loaded.Projects[0];
        Assert.Equal("helm", project.Id);
        Assert.Equal("helm/helm", project.Repo);
        Assert.Equal(ReleaseChannel.Stable, project.Channel);
        Assert.Equal("^v\\d+", project.TagPattern);
        Assert.Equal(2, project.Assets.Count);
        Assert.Equal("windows-amd64\\.msi$", project.Assets["win-x64"].Match);
        Assert.Equal("SHA256SUMS$", project.Checksums!.Match);
        Assert.Equal(InstallerKind.Msi, project.Installer);
        Assert.Equal("/qn", project.InstallerArgs);
        Assert.Equal(ElevationMode.Always, project.Elevate);
    }

    [Fact]
    public void Save_OverwritesPreviousContent()
    {
        using var paths = new TempGhruPaths();
        var store = new ConfigStore(paths);

        store.Save(new RootConfig());
        var second = new RootConfig();
        second.Projects.Add(new ProjectConfig { Id = "gh", Repo = "cli/cli" });
        store.Save(second);

        var loaded = store.Load();
        Assert.Single(loaded.Projects);
        Assert.Equal("gh", loaded.Projects[0].Id);
    }

    [Fact]
    public void Save_LeavesNoTempFilesBehind()
    {
        using var paths = new TempGhruPaths();
        var store = new ConfigStore(paths);

        store.Save(new RootConfig());

        var dir = Path.GetDirectoryName(paths.ConfigFilePath)!;
        var leftovers = Directory.GetFiles(dir, "*.tmp");
        Assert.Empty(leftovers);
    }
}
