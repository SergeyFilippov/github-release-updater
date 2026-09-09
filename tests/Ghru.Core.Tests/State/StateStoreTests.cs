using Ghru.Core.State;
using Ghru.Core.Tests.TestSupport;
using Xunit;

namespace Ghru.Core.Tests.State;

public class StateStoreTests
{
    [Fact]
    public void Load_MissingFile_ReturnsEmptyState()
    {
        using var paths = new TempGhruPaths();
        var store = new StateStore(paths);

        var state = store.Load();

        Assert.Equal(1, state.SchemaVersion);
        Assert.Empty(state.Projects);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsHistoryEntries()
    {
        using var paths = new TempGhruPaths();
        var store = new StateStore(paths);

        var original = new RootState();
        original.Projects["helm"] = new ProjectState
        {
            InstalledVersion = "3.16.2",
            InstalledAt = DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
            LastCheckedAt = DateTimeOffset.Parse("2026-01-02T00:00:00Z"),
            LatestKnownVersion = "3.17.0",
            LatestKnownTag = "v3.17.0",
            History =
            {
                new InstallHistoryEntry
                {
                    Version = "3.16.1",
                    Tag = "v3.16.1",
                    AssetName = "helm-windows-amd64.msi",
                    CachedInstallerPath = "/cache/helm/v3.16.1/helm.msi",
                    Sha256 = "abc123",
                    InstalledAt = DateTimeOffset.Parse("2025-12-01T00:00:00Z"),
                    Result = InstallResult.Success,
                },
                new InstallHistoryEntry
                {
                    Version = "3.16.0",
                    Tag = "v3.16.0",
                    Result = InstallResult.Failed,
                    ErrorExcerpt = "exit code 1603",
                },
            },
        };

        store.Save(original);
        var loaded = store.Load();

        Assert.True(loaded.Projects.TryGetValue("helm", out var projectState));
        Assert.Equal("3.16.2", projectState!.InstalledVersion);
        Assert.Equal("3.17.0", projectState.LatestKnownVersion);
        Assert.Equal(2, projectState.History.Count);
        Assert.Equal(InstallResult.Success, projectState.History[0].Result);
        Assert.Equal("abc123", projectState.History[0].Sha256);
        Assert.Equal(InstallResult.Failed, projectState.History[1].Result);
        Assert.Equal("exit code 1603", projectState.History[1].ErrorExcerpt);
    }

    [Fact]
    public void Save_CreatesParentDirectoryWhenMissing()
    {
        using var paths = new TempGhruPaths();
        Directory.Delete(Path.GetDirectoryName(paths.StateFilePath)!, recursive: true);
        var store = new StateStore(paths);

        store.Save(new RootState());

        Assert.True(File.Exists(paths.StateFilePath));
    }
}
