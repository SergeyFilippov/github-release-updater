using Ghru.Core.Downloads;
using Xunit;

namespace Ghru.Core.Tests.Downloads;

public class DownloadCacheLayoutTests
{
    [Fact]
    public void AssetPath_BuildsExpectedNestedPath()
    {
        var path = DownloadCacheLayout.AssetPath("/cache", "helm", "v3.16.2", "helm-windows-amd64.msi");

        Assert.Equal(Path.Combine("/cache", "downloads", "helm", "v3.16.2", "helm-windows-amd64.msi"), path);
    }

    [Theory]
    [InlineData("../etc/passwd")]
    [InlineData("weird:name?.exe")]
    public void AssetPath_SanitizesTraversalAndInvalidChars(string unsafeAssetName)
    {
        var path = DownloadCacheLayout.AssetPath("/cache", "id", "v1.0.0", unsafeAssetName);

        Assert.DoesNotContain("..", Path.GetFileName(path));
        Assert.DoesNotContain("?", path);
        Assert.StartsWith(Path.Combine("/cache", "downloads", "id", "v1.0.0"), path);
    }

    [Fact]
    public void ReleaseDir_MatchesParentOfAssetPath()
    {
        var assetPath = DownloadCacheLayout.AssetPath("cache-root", "id", "v1.0.0", "file.zip");
        var releaseDir = DownloadCacheLayout.ReleaseDir("cache-root", "id", "v1.0.0");

        Assert.Equal(releaseDir, Path.GetDirectoryName(assetPath));
    }
}
