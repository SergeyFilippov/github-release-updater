namespace Ghru.Core.State;

public enum InstallResult
{
    Success,
    Failed,
    DownloadOnly,
}

public sealed class InstallHistoryEntry
{
    public string Version { get; set; } = string.Empty;

    public string Tag { get; set; } = string.Empty;

    public string? AssetName { get; set; }

    public string? CachedInstallerPath { get; set; }

    public string? Sha256 { get; set; }

    public DateTimeOffset InstalledAt { get; set; }

    public InstallResult Result { get; set; }

    public string? ErrorExcerpt { get; set; }
}

public sealed class ProjectState
{
    public string? InstalledVersion { get; set; }

    public DateTimeOffset? InstalledAt { get; set; }

    public DateTimeOffset? LastCheckedAt { get; set; }

    public string? LatestKnownVersion { get; set; }

    public string? LatestKnownTag { get; set; }

    public List<InstallHistoryEntry> History { get; set; } = new();
}

public sealed class RootState
{
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Project id -> state.</summary>
    public Dictionary<string, ProjectState> Projects { get; set; } = new();
}
