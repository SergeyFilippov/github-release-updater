using Ghru.Core.Configuration;

namespace Ghru.Core.Installers;

/// <summary>
/// Resolves the effective <see cref="InstallerKind"/> for a downloaded file: an explicit
/// project setting wins; "Auto" is inferred from the file extension.
/// </summary>
public static class InstallerSelector
{
    public static InstallerKind Resolve(InstallerKind configured, string filePath)
    {
        if (configured != InstallerKind.Auto)
        {
            return configured;
        }

        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        return extension switch
        {
            ".msi" => InstallerKind.Msi,
            ".exe" => InstallerKind.Exe,
            ".deb" => InstallerKind.Deb,
            ".rpm" => InstallerKind.Rpm,
            ".appimage" => InstallerKind.AppImage,
            ".dmg" => InstallerKind.Dmg,
            ".pkg" => InstallerKind.Pkg,
            _ => InstallerKind.Binary,
        };
    }
}

/// <summary>Looks up the <see cref="IInstaller"/> implementation for a resolved installer kind.</summary>
public sealed class InstallerRegistry
{
    private readonly Dictionary<InstallerKind, IInstaller> _installers;

    public InstallerRegistry(IProcessRunner processRunner)
    {
        var list = new List<IInstaller>
        {
            new MsiInstaller(processRunner),
            new ExeInstaller(processRunner),
            new DebInstaller(processRunner),
            new RpmInstaller(processRunner),
            new PkgInstaller(processRunner),
            new DmgInstaller(processRunner),
            new AppImageInstaller(),
            new BinaryInstaller(processRunner),
            new NoneInstaller(),
        };

        _installers = list.ToDictionary(i => i.Kind);
    }

    public IInstaller Get(InstallerKind kind) => _installers[kind];
}
