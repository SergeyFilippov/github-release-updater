using Ghru.Core.State;

namespace Ghru.Core.Downloads;

public sealed record PrunedRelease(string ProjectId, string Tag, string Path, long BytesFreed);

/// <summary>
/// Deletes cached release directories ("{cacheDir}/downloads/{projectId}/{tag}") that are not
/// needed to keep the currently-installed version reinstallable/rollback-able. For each tracked
/// project, keeps the release dir matching the currently installed version's tag (so a bad
/// "update" that hasn't been superseded doesn't get its own installer swept away) plus, if
/// requested, the N most recently-installed tags from history; everything else is removed.
/// </summary>
public sealed class CacheService
{
    private readonly string _cacheDir;

    public CacheService(string cacheDir)
    {
        _cacheDir = cacheDir;
    }

    public List<PrunedRelease> Prune(
        IReadOnlyDictionary<string, ProjectState> projects, int keepCount, bool dryRun)
    {
        var pruned = new List<PrunedRelease>();
        var downloadsRoot = Path.Combine(_cacheDir, "downloads");
        if (!Directory.Exists(downloadsRoot))
        {
            return pruned;
        }

        foreach (var projectDir in Directory.EnumerateDirectories(downloadsRoot))
        {
            var projectId = Path.GetFileName(projectDir);
            var keepTags = ResolveTagsToKeep(projects, projectId, keepCount);

            foreach (var tagDir in Directory.EnumerateDirectories(projectDir))
            {
                var tag = Path.GetFileName(tagDir);
                if (keepTags.Contains(tag))
                {
                    continue;
                }

                var bytesFreed = DirectorySize(tagDir);
                pruned.Add(new PrunedRelease(projectId, tag, tagDir, bytesFreed));

                if (!dryRun)
                {
                    Directory.Delete(tagDir, recursive: true);
                }
            }
        }

        return pruned;
    }

    private static HashSet<string> ResolveTagsToKeep(
        IReadOnlyDictionary<string, ProjectState> projects, string projectId, int keepCount)
    {
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var state = projects.FirstOrDefault(kv =>
            string.Equals(kv.Key, projectId, StringComparison.OrdinalIgnoreCase)).Value;
        if (state is null)
        {
            return keep;
        }

        var installedTag = state.History
            .FirstOrDefault(h => h.Result == InstallResult.Success &&
                                  string.Equals(h.Version, state.InstalledVersion, StringComparison.OrdinalIgnoreCase))
            ?.Tag;
        if (installedTag is not null)
        {
            keep.Add(installedTag);
        }

        foreach (var entry in state.History
                     .Where(h => h.Result == InstallResult.Success)
                     .Select(h => h.Tag)
                     .Where(tag => !keep.Contains(tag))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .Take(Math.Max(keepCount, 0)))
        {
            keep.Add(entry);
        }

        return keep;
    }

    private static long DirectorySize(string path) =>
        Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
            .Sum(f => new FileInfo(f).Length);
}
