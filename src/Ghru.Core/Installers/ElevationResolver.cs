using System.Runtime.InteropServices;
using System.Security.Principal;
using Ghru.Core.Configuration;

namespace Ghru.Core.Installers;

/// <summary>
/// Decides whether a command needs elevation and how to express that for the current OS.
/// On Windows, elevation means relaunching the installer with UAC (ProcessStartInfo.Verb = "runas"),
/// which this class does not perform directly — it only reports whether it's needed, since "runas"
/// is incompatible with output redirection; the installer implementations branch on this.
/// On Unix, elevation means prefixing the command with "sudo".
/// </summary>
public static class ElevationResolver
{
    public static bool IsElevationNeeded(ElevationMode mode)
    {
        if (mode == ElevationMode.Never)
        {
            return false;
        }

        if (mode == ElevationMode.Always)
        {
            return true;
        }

        // Auto: only elevate if we're not already running with sufficient privileges.
        return !IsCurrentProcessElevated();
    }

    public static bool IsCurrentProcessElevated()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }

        // Unix: uid 0 is root. geteuid isn't exposed directly; Environment.UserName is unreliable,
        // so shell out is avoided here — callers on Unix rely on "sudo" prefixing instead of this check.
        return Environment.GetEnvironmentVariable("USER") == "root";
    }

    /// <summary>Prefixes a Unix command with "sudo" when elevation is needed and not already root.</summary>
    public static (string FileName, List<string> Arguments) ApplyUnixSudo(
        string fileName, IReadOnlyList<string> arguments, bool needsElevation)
    {
        if (!needsElevation)
        {
            return (fileName, arguments.ToList());
        }

        var sudoArgs = new List<string> { fileName };
        sudoArgs.AddRange(arguments);
        return ("sudo", sudoArgs);
    }
}
