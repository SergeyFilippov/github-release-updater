using Ghru.Core.GitHub;

namespace Ghru.Core.Tests.GitHub;

/// <summary>In-memory ETag cache for tests, avoiding filesystem dependencies.</summary>
public sealed class InMemoryETagCache : IETagCache
{
    private readonly Dictionary<string, ETagCacheEntry> _entries = new();

    public ETagCacheEntry? TryGet(string key) => _entries.GetValueOrDefault(key);

    public void Set(string key, ETagCacheEntry entry) => _entries[key] = entry;
}
