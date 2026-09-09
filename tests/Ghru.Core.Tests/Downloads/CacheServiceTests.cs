using Ghru.Core.Downloads;
using Ghru.Core.State;
using Xunit;

namespace Ghru.Core.Tests.Downloads;

public class CacheServiceTests
{
    private static string CreateReleaseDir(string cacheDir, string projectId, string tag, string content = "payload")
    {
        var dir = Path.Combine(cacheDir, "downloads", projectId, tag);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "asset.bin"), content);
        return dir;
    }

    [Fact]
    public void Prune_KeepsInstalledVersionTag_DeletesOthers()
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var v1Dir = CreateReleaseDir(cacheDir, "tool", "v1.0.0");
            var v2Dir = CreateReleaseDir(cacheDir, "tool", "v2.0.0");

            var projects = new Dictionary<string, ProjectState>
            {
                ["tool"] = new ProjectState
                {
                    InstalledVersion = "2.0.0",
                    History = { new InstallHistoryEntry { Version = "2.0.0", Tag = "v2.0.0", Result = InstallResult.Success } },
                },
            };

            var service = new CacheService(cacheDir);
            var pruned = service.Prune(projects, keepCount: 0, dryRun: false);

            Assert.Single(pruned);
            Assert.Equal("v1.0.0", pruned[0].Tag);
            Assert.False(Directory.Exists(v1Dir));
            Assert.True(Directory.Exists(v2Dir));
        }
        finally
        {
            if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, recursive: true);
        }
    }

    [Fact]
    public void Prune_DryRun_ReportsWithoutDeleting()
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var v1Dir = CreateReleaseDir(cacheDir, "tool", "v1.0.0");

            var projects = new Dictionary<string, ProjectState>
            {
                ["tool"] = new ProjectState { InstalledVersion = "2.0.0" },
            };

            var service = new CacheService(cacheDir);
            var pruned = service.Prune(projects, keepCount: 0, dryRun: true);

            Assert.Single(pruned);
            Assert.True(Directory.Exists(v1Dir));
        }
        finally
        {
            if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, recursive: true);
        }
    }

    [Fact]
    public void Prune_KeepCountGreaterThanZero_RetainsThatManyRecentSuccessfulTagsInAdditionToInstalled()
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var v1Dir = CreateReleaseDir(cacheDir, "tool", "v1.0.0");
            var v2Dir = CreateReleaseDir(cacheDir, "tool", "v2.0.0");
            var v3Dir = CreateReleaseDir(cacheDir, "tool", "v3.0.0");

            var projects = new Dictionary<string, ProjectState>
            {
                ["tool"] = new ProjectState
                {
                    InstalledVersion = "3.0.0",
                    History =
                    {
                        new InstallHistoryEntry { Version = "3.0.0", Tag = "v3.0.0", Result = InstallResult.Success },
                        new InstallHistoryEntry { Version = "2.0.0", Tag = "v2.0.0", Result = InstallResult.Success },
                        new InstallHistoryEntry { Version = "1.0.0", Tag = "v1.0.0", Result = InstallResult.Success },
                    },
                },
            };

            var service = new CacheService(cacheDir);
            var pruned = service.Prune(projects, keepCount: 1, dryRun: false);

            // installed (v3) always kept, plus 1 additional most-recent successful tag from history -> v2 kept, v1 pruned.
            Assert.True(Directory.Exists(v3Dir));
            Assert.True(Directory.Exists(v2Dir));
            Assert.False(Directory.Exists(v1Dir));
            Assert.Single(pruned);
            Assert.Equal("v1.0.0", pruned[0].Tag);
        }
        finally
        {
            if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, recursive: true);
        }
    }

    [Fact]
    public void Prune_UnknownProjectInCache_TreatsAsNothingToKeep()
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var orphanDir = CreateReleaseDir(cacheDir, "removed-project", "v1.0.0");

            var projects = new Dictionary<string, ProjectState>();

            var service = new CacheService(cacheDir);
            var pruned = service.Prune(projects, keepCount: 0, dryRun: false);

            Assert.Single(pruned);
            Assert.False(Directory.Exists(orphanDir));
        }
        finally
        {
            if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, recursive: true);
        }
    }

    [Fact]
    public void Prune_NoDownloadsDirectory_ReturnsEmptyWithoutThrowing()
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        var service = new CacheService(cacheDir);

        var pruned = service.Prune(new Dictionary<string, ProjectState>(), keepCount: 0, dryRun: false);

        Assert.Empty(pruned);
    }
}
