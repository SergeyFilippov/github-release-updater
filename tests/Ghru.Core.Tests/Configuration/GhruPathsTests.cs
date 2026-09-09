using Ghru.Core.Configuration;
using Xunit;

namespace Ghru.Core.Tests.Configuration;

public class GhruPathsTests
{
    [Fact]
    public void ConfigOverride_PlacesStateAndCacheAlongsideConfigFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var configPath = Path.Combine(tempDir, "custom-config.json");

            var paths = new GhruPaths(configPath);

            Assert.Equal(Path.GetFullPath(configPath), paths.ConfigFilePath);
            Assert.Equal(Path.Combine(tempDir, "state.json"), paths.StateFilePath);
            Assert.Equal(Path.Combine(tempDir, "cache"), paths.CacheDir);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void CacheDirOverride_IsRespectedEvenWithConfigOverride()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var configPath = Path.Combine(tempDir, "custom-config.json");
            var cachePath = Path.Combine(tempDir, "my-cache");

            var paths = new GhruPaths(configPath, cachePath);

            Assert.Equal(Path.GetFullPath(cachePath), paths.CacheDir);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void NoOverride_ResolvesToOsConventionDirectory()
    {
        var paths = new GhruPaths();

        Assert.EndsWith("config.json", paths.ConfigFilePath);
        Assert.EndsWith("state.json", paths.StateFilePath);
        Assert.Contains("ghru", paths.ConfigFilePath, StringComparison.OrdinalIgnoreCase);
    }
}
