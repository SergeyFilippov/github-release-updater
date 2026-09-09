namespace Ghru.Core.Installers;

public sealed record ProcessRunResult(int ExitCode, string StandardOutput, string StandardError, bool TimedOut);

public sealed record ProcessRunRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    TimeSpan? Timeout = null);

public interface IProcessRunner
{
    /// <summary>Builds the command line that would be executed, for --dry-run display, without running it.</summary>
    string DescribeCommandLine(ProcessRunRequest request);

    Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken);
}
