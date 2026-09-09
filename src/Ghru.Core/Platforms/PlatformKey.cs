namespace Ghru.Core.Platforms;

/// <summary>
/// Platform key used to select per-project assets and drive installer behavior.
/// Format: "{os}-{arch}", e.g. "win-x64", "linux-arm64", "osx-arm64".
/// </summary>
public enum PlatformOs
{
    Windows,
    Linux,
    OsX,
}

public enum PlatformArch
{
    X64,
    Arm64,
}

public readonly record struct PlatformKey(PlatformOs Os, PlatformArch Arch)
{
    public override string ToString() => $"{OsSegment(Os)}-{ArchSegment(Arch)}";

    public static PlatformKey Parse(string value)
    {
        if (TryParse(value, out var key))
        {
            return key;
        }

        throw new FormatException($"Invalid platform key: '{value}'. Expected format like 'win-x64'.");
    }

    public static bool TryParse(string? value, out PlatformKey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Split('-', 2);
        if (parts.Length != 2)
        {
            return false;
        }

        PlatformOs? os = parts[0] switch
        {
            "win" => PlatformOs.Windows,
            "linux" => PlatformOs.Linux,
            "osx" => PlatformOs.OsX,
            _ => null,
        };

        PlatformArch? arch = parts[1] switch
        {
            "x64" => PlatformArch.X64,
            "arm64" => PlatformArch.Arm64,
            _ => null,
        };

        if (os is null || arch is null)
        {
            return false;
        }

        key = new PlatformKey(os.Value, arch.Value);
        return true;
    }

    private static string OsSegment(PlatformOs os) => os switch
    {
        PlatformOs.Windows => "win",
        PlatformOs.Linux => "linux",
        PlatformOs.OsX => "osx",
        _ => throw new ArgumentOutOfRangeException(nameof(os)),
    };

    private static string ArchSegment(PlatformArch arch) => arch switch
    {
        PlatformArch.X64 => "x64",
        PlatformArch.Arm64 => "arm64",
        _ => throw new ArgumentOutOfRangeException(nameof(arch)),
    };
}
