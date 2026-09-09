using Ghru.Core.Configuration;

namespace Ghru.Core.Installers;

/// <summary>
/// Shared plumbing for installers that shell out to an external tool: builds the command,
/// branches on elevation (Windows reports back rather than silently failing behind a UAC
/// prompt it can't drive with redirected output; Unix prefixes "sudo"), and honors --dry-run.
/// </summary>
internal abstract class ProcessInstallerBase
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(10);

    protected readonly IProcessRunner ProcessRunner;

    protected ProcessInstallerBase(IProcessRunner processRunner)
    {
        ProcessRunner = processRunner;
    }

    protected async Task<InstallOutcome> RunInstallerAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        ElevationMode elevationMode,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        var needsElevation = ElevationResolver.IsElevationNeeded(elevationMode);

        if (OperatingSystem.IsWindows())
        {
            var request = new ProcessRunRequest(fileName, arguments, DefaultTimeout);
            var commandLine = ProcessRunner.DescribeCommandLine(request);

            if (needsElevation)
            {
                // msiexec/exe installers running per-machine need an elevated token; relaunching with
                // the "runas" verb is incompatible with redirected stdout/stderr, so we report the
                // exact command instead of silently failing behind a UAC prompt we can't drive.
                return new InstallOutcome(InstallOutcomeStatus.RequiresElevationOnWindows, commandLine, null, null, null);
            }

            return await RunAsync(request, dryRun, cancellationToken).ConfigureAwait(false);
        }

        var (effectiveFileName, effectiveArgs) = ElevationResolver.ApplyUnixSudo(fileName, arguments, needsElevation);
        var unixRequest = new ProcessRunRequest(effectiveFileName, effectiveArgs, DefaultTimeout);
        return await RunAsync(unixRequest, dryRun, cancellationToken).ConfigureAwait(false);
    }

    private async Task<InstallOutcome> RunAsync(
        ProcessRunRequest request, bool dryRun, CancellationToken cancellationToken)
    {
        var commandLine = ProcessRunner.DescribeCommandLine(request);

        if (dryRun)
        {
            return new InstallOutcome(InstallOutcomeStatus.DryRun, commandLine, null, null, null);
        }

        var result = await ProcessRunner.RunAsync(request, cancellationToken).ConfigureAwait(false);

        if (result.TimedOut)
        {
            return new InstallOutcome(InstallOutcomeStatus.TimedOut, commandLine, null, result.StandardOutput, result.StandardError);
        }

        var status = result.ExitCode == 0 ? InstallOutcomeStatus.Success : InstallOutcomeStatus.Failed;
        return new InstallOutcome(status, commandLine, result.ExitCode, result.StandardOutput, result.StandardError);
    }
}
