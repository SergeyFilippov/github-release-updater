using System.Runtime.InteropServices;

namespace Ghru.Core.Platforms;

public interface IPlatformDetector
{
    PlatformKey Detect();
}

public sealed class PlatformDetector : IPlatformDetector
{
    public PlatformKey Detect()
    {
        var os = DetectOs();
        var arch = DetectArch();
        return new PlatformKey(os, arch);
    }

    private static PlatformOs DetectOs()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return PlatformOs.Windows;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return PlatformOs.OsX;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            return PlatformOs.Linux;
        }

        throw new PlatformNotSupportedException(
            $"Unsupported OS platform: {RuntimeInformation.OSDescription}");
    }

    private static PlatformArch DetectArch() => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 => PlatformArch.X64,
        Architecture.Arm64 => PlatformArch.Arm64,
        var other => throw new PlatformNotSupportedException(
            $"Unsupported process architecture: {other}"),
    };
}
