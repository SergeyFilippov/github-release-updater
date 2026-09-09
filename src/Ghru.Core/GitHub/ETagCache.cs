namespace Ghru.Core.GitHub;

/// <summary>Cached HTTP response body keyed by request, used to make conditional GETs with ETag.</summary>
public sealed record ETagCacheEntry(string ETag, string Body);

public interface IETagCache
{
    ETagCacheEntry? TryGet(string key);

    void Set(string key, ETagCacheEntry entry);
}

/// <summary>
/// File-backed ETag cache. Each key maps to a small JSON file under the cache directory.
/// Corrupt or unreadable entries are treated as a cache miss rather than failing the request.
/// </summary>
public sealed class FileETagCache : IETagCache
{
    private readonly string _cacheDir;

    public FileETagCache(string cacheDir)
    {
        _cacheDir = cacheDir;
    }

    public ETagCacheEntry? TryGet(string key)
    {
        var path = PathFor(key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var lines = File.ReadAllLines(path);
            if (lines.Length < 2)
            {
                return null;
            }

            var etag = lines[0];
            var body = string.Join('\n', lines.Skip(1));
            return new ETagCacheEntry(etag, body);
        }
        catch (IOException)
        {
            return null;
        }
    }

    public void Set(string key, ETagCacheEntry entry)
    {
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(tempPath, entry.ETag + "\n" + entry.Body);
        File.Move(tempPath, path, overwrite: true);
    }

    private string PathFor(string key)
    {
        var safeKey = string.Concat(key.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_'));
        return Path.Combine(_cacheDir, "etag", $"{safeKey}.cache");
    }
}
