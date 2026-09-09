using System.Runtime.InteropServices;

namespace Ghru.Core.Configuration;

public interface IGhruPaths
{
    string ConfigFilePath { get; }

    string StateFilePath { get; }

    string CacheDir { get; }
}

/// <summary>
/// Resolves config/state/cache locations following OS conventions.
/// Config dir: %APPDATA%\ghru (Windows); $XDG_CONFIG_HOME/ghru or ~/.config/ghru (Linux/macOS).
/// Cache dir:  %LOCALAPPDATA%\ghru\cache (Windows); $XDG_CACHE_HOME/ghru or ~/.cache/ghru (Linux/macOS).
/// A caller-supplied override (e.g. --config) takes precedence over both files.
/// </summary>
public sealed class GhruPaths : IGhruPaths
{
    public string ConfigFilePath { get; }

    public string StateFilePath { get; }

    public string CacheDir { get; }

    public GhruPaths(string? configOverridePath = null, string? cacheDirOverride = null)
    {
        if (configOverridePath is not null)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(configOverridePath))
                      ?? throw new ArgumentException("Invalid --config path.", nameof(configOverridePath));
            ConfigFilePath = Path.GetFullPath(configOverridePath);
            StateFilePath = Path.Combine(dir, "state.json");
            CacheDir = cacheDirOverride is not null
                ? Path.GetFullPath(cacheDirOverride)
                : Path.Combine(dir, "cache");
            return;
        }

        var configDir = ResolveConfigDir();
        ConfigFilePath = Path.Combine(configDir, "config.json");
        StateFilePath = Path.Combine(configDir, "state.json");
        CacheDir = cacheDirOverride is not null
            ? Path.GetFullPath(cacheDirOverride)
            : ResolveCacheDir();
    }

    private static string ResolveConfigDir()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "ghru");
        }

        var xdgConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrWhiteSpace(xdgConfig))
        {
            return Path.Combine(xdgConfig, "ghru");
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".config", "ghru");
    }

    private static string ResolveCacheDir()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "ghru", "cache");
        }

        var xdgCache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        if (!string.IsNullOrWhiteSpace(xdgCache))
        {
            return Path.Combine(xdgCache, "ghru");
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".cache", "ghru");
    }
}
