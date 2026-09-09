using Ghru.Core.Configuration;

namespace Ghru.Core.Platforms;

/// <summary>
/// Resolves the effective platform for a run, in priority order:
/// explicit override (e.g. --platform) &gt; config.json "platform" section &gt; auto-detection.
/// </summary>
public sealed class PlatformResolver
{
    private readonly IPlatformDetector _detector;

    public PlatformResolver(IPlatformDetector? detector = null)
    {
        _detector = detector ?? new PlatformDetector();
    }

    public PlatformKey Resolve(PlatformOverride? configOverride, string? explicitOverride = null)
    {
        if (explicitOverride is not null)
        {
            return PlatformKey.Parse(explicitOverride);
        }

        if (configOverride is { Os: not null, Arch: not null })
        {
            var os = ParseOs(configOverride.Os);
            var arch = ParseArch(configOverride.Arch);
            return new PlatformKey(os, arch);
        }

        return _detector.Detect();
    }

    private static PlatformOs ParseOs(string value) => value.Trim().ToLowerInvariant() switch
    {
        "windows" or "win" => PlatformOs.Windows,
        "linux" => PlatformOs.Linux,
        "osx" or "macos" or "darwin" => PlatformOs.OsX,
        _ => throw new FormatException($"Unknown platform.os value: '{value}'."),
    };

    private static PlatformArch ParseArch(string value) => value.Trim().ToLowerInvariant() switch
    {
        "x64" or "amd64" => PlatformArch.X64,
        "arm64" or "aarch64" => PlatformArch.Arm64,
        _ => throw new FormatException($"Unknown platform.arch value: '{value}'."),
    };
}
