namespace Ghru.Core.Downloads;

/// <summary>
/// Resolves the on-disk cache location for a downloaded release asset:
/// "{cacheDir}/downloads/{projectId}/{tag}/{assetName}". Sanitizes path segments so
/// tag/asset names from GitHub can't escape the cache directory or contain illegal characters.
/// </summary>
public static class DownloadCacheLayout
{
    public static string AssetPath(string cacheDir, string projectId, string tag, string assetName)
    {
        var safeProjectId = Sanitize(projectId);
        var safeTag = Sanitize(tag);
        var safeAssetName = Sanitize(assetName);

        return Path.Combine(cacheDir, "downloads", safeProjectId, safeTag, safeAssetName);
    }

    public static string ReleaseDir(string cacheDir, string projectId, string tag) =>
        Path.Combine(cacheDir, "downloads", Sanitize(projectId), Sanitize(tag));

    // Explicit, OS-independent set of characters disallowed in file/directory names.
    // Path.GetInvalidFileNameChars() is platform-dependent (e.g. Linux/macOS allow ':' and
    // '?'), which would let unsafe segments through when running on those platforms.
    private static readonly char[] InvalidChars =
        Path.GetInvalidFileNameChars()
            .Concat(new[] { ':', '*', '?', '"', '<', '>', '|' })
            .Distinct()
            .ToArray();

    private static string Sanitize(string value)
    {
        var chars = value.Select(c => InvalidChars.Contains(c) ? '_' : c).ToArray();
        var result = new string(chars);

        // Guard against ".." segments and empty results after sanitization.
        return result.Replace("..", "__") is { Length: > 0 } safe ? safe : "_";
    }
}
