namespace Ghru.Core.Configuration;

public enum ReleaseChannel
{
    Stable,
    Prerelease,
    Any,
}

public enum InstallerKind
{
    Auto,
    Msi,
    Exe,
    Deb,
    Rpm,
    AppImage,
    Dmg,
    Pkg,
    Binary,
    None,
}

public enum ElevationMode
{
    Auto,
    Always,
    Never,
}

public sealed class AssetSelector
{
    /// <summary>Regex pattern matched against release asset names for a given platform.</summary>
    public string Match { get; set; } = string.Empty;
}

public sealed class ProjectConfig
{
    /// <summary>Unique identifier used on the command line and as the state key.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>GitHub repo in "owner/name" form.</summary>
    public string Repo { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public ReleaseChannel Channel { get; set; } = ReleaseChannel.Stable;

    /// <summary>Optional extra regex the release tag must match.</summary>
    public string? TagPattern { get; set; }

    /// <summary>Prefix stripped from the tag before version comparison (e.g. "v").</summary>
    public string? VersionPrefix { get; set; } = "v";

    /// <summary>Platform key (e.g. "win-x64") to asset selector.</summary>
    public Dictionary<string, AssetSelector> Assets { get; set; } = new();

    public AssetSelector? Checksums { get; set; }

    public InstallerKind Installer { get; set; } = InstallerKind.Auto;

    public string? InstallerArgs { get; set; }

    public ElevationMode Elevate { get; set; } = ElevationMode.Auto;
}

public sealed class GitHubOptions
{
    public string TokenEnvVar { get; set; } = "GITHUB_TOKEN";

    public string? ApiBaseUrl { get; set; }
}

public sealed class DefaultsOptions
{
    public ReleaseChannel Channel { get; set; } = ReleaseChannel.Stable;

    public bool VerifyChecksums { get; set; } = true;

    public bool ConfirmBeforeInstall { get; set; } = true;
}

public sealed class PathsOptions
{
    public string? CacheDir { get; set; }

    public string? AppImageDir { get; set; }

    public string? BinDir { get; set; }
}

public sealed class PlatformOverride
{
    /// <summary>"windows" | "linux" | "osx"; null => auto-detect.</summary>
    public string? Os { get; set; }

    /// <summary>"x64" | "arm64"; null => auto-detect.</summary>
    public string? Arch { get; set; }
}

public sealed class RootConfig
{
    public int SchemaVersion { get; set; } = 1;

    public PlatformOverride? Platform { get; set; }

    public GitHubOptions GitHub { get; set; } = new();

    public DefaultsOptions Defaults { get; set; } = new();

    public PathsOptions Paths { get; set; } = new();

    public List<ProjectConfig> Projects { get; set; } = new();
}
