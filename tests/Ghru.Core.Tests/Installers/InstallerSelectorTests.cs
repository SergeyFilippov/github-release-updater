using Ghru.Core.Configuration;
using Ghru.Core.Installers;
using Xunit;

namespace Ghru.Core.Tests.Installers;

public class InstallerSelectorTests
{
    [Theory]
    [InlineData("tool.msi", InstallerKind.Msi)]
    [InlineData("tool.exe", InstallerKind.Exe)]
    [InlineData("tool.deb", InstallerKind.Deb)]
    [InlineData("tool.rpm", InstallerKind.Rpm)]
    [InlineData("tool.AppImage", InstallerKind.AppImage)]
    [InlineData("tool.dmg", InstallerKind.Dmg)]
    [InlineData("tool.pkg", InstallerKind.Pkg)]
    [InlineData("tool", InstallerKind.Binary)]
    [InlineData("tool.tar.gz", InstallerKind.Binary)]
    public void Resolve_Auto_InfersFromExtension(string fileName, InstallerKind expected)
    {
        var result = InstallerSelector.Resolve(InstallerKind.Auto, fileName);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void Resolve_ExplicitConfiguration_OverridesExtensionInference()
    {
        var result = InstallerSelector.Resolve(InstallerKind.None, "tool.msi");

        Assert.Equal(InstallerKind.None, result);
    }
}
