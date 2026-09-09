using Ghru.Core.Configuration;
using Ghru.Core.Platforms;
using Xunit;

namespace Ghru.Core.Tests.Platforms;

public class PlatformResolverTests
{
    private sealed class FakeDetector : IPlatformDetector
    {
        public PlatformKey Result { get; set; } = new(PlatformOs.Linux, PlatformArch.X64);

        public PlatformKey Detect() => Result;
    }

    [Fact]
    public void Resolve_ExplicitOverride_TakesPriorityOverConfigAndDetection()
    {
        var detector = new FakeDetector { Result = new PlatformKey(PlatformOs.Linux, PlatformArch.X64) };
        var resolver = new PlatformResolver(detector);
        var configOverride = new PlatformOverride { Os = "windows", Arch = "x64" };

        var result = resolver.Resolve(configOverride, explicitOverride: "osx-arm64");

        Assert.Equal(new PlatformKey(PlatformOs.OsX, PlatformArch.Arm64), result);
    }

    [Fact]
    public void Resolve_ConfigOverride_TakesPriorityOverDetection()
    {
        var detector = new FakeDetector { Result = new PlatformKey(PlatformOs.Linux, PlatformArch.X64) };
        var resolver = new PlatformResolver(detector);
        var configOverride = new PlatformOverride { Os = "macos", Arch = "aarch64" };

        var result = resolver.Resolve(configOverride);

        Assert.Equal(new PlatformKey(PlatformOs.OsX, PlatformArch.Arm64), result);
    }

    [Fact]
    public void Resolve_NoOverrides_FallsBackToDetection()
    {
        var detector = new FakeDetector { Result = new PlatformKey(PlatformOs.Windows, PlatformArch.Arm64) };
        var resolver = new PlatformResolver(detector);

        var result = resolver.Resolve(configOverride: null);

        Assert.Equal(new PlatformKey(PlatformOs.Windows, PlatformArch.Arm64), result);
    }

    [Fact]
    public void Resolve_PartialConfigOverride_FallsBackToDetection()
    {
        var detector = new FakeDetector { Result = new PlatformKey(PlatformOs.Windows, PlatformArch.Arm64) };
        var resolver = new PlatformResolver(detector);
        var configOverride = new PlatformOverride { Os = "windows", Arch = null };

        var result = resolver.Resolve(configOverride);

        Assert.Equal(new PlatformKey(PlatformOs.Windows, PlatformArch.Arm64), result);
    }
}
