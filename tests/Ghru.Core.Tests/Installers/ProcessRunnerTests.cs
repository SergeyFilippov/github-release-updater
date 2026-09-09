using Ghru.Core.Installers;
using Xunit;

namespace Ghru.Core.Tests.Installers;

public class ProcessRunnerTests
{
    private static (string FileName, string[] Args) EchoCommand(string text) =>
        OperatingSystem.IsWindows()
            ? ("cmd.exe", ["/c", "echo", text])
            : ("/bin/sh", ["-c", $"echo {text}"]);

    [Fact]
    public async Task RunAsync_SuccessfulProcess_CapturesOutputAndExitCode()
    {
        var (fileName, args) = EchoCommand("hello-ghru");
        var runner = new ProcessRunner();

        var result = await runner.RunAsync(new ProcessRunRequest(fileName, args), CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        Assert.False(result.TimedOut);
        Assert.Contains("hello-ghru", result.StandardOutput);
    }

    [Fact]
    public async Task RunAsync_NonZeroExitCode_IsReportedWithoutThrowing()
    {
        var (fileName, args) = OperatingSystem.IsWindows()
            ? ("cmd.exe", new[] { "/c", "exit", "3" })
            : ("/bin/sh", new[] { "-c", "exit 3" });
        var runner = new ProcessRunner();

        var result = await runner.RunAsync(new ProcessRunRequest(fileName, args), CancellationToken.None);

        Assert.Equal(3, result.ExitCode);
        Assert.False(result.TimedOut);
    }

    [Fact]
    public async Task RunAsync_ExceedsTimeout_ReportsTimedOutRatherThanThrowing()
    {
        var (fileName, args) = OperatingSystem.IsWindows()
            ? ("powershell.exe", new[] { "-NoProfile", "-Command", "Start-Sleep -Seconds 5" })
            : ("/bin/sh", new[] { "-c", "sleep 5" });
        var runner = new ProcessRunner();

        var result = await runner.RunAsync(
            new ProcessRunRequest(fileName, args, TimeSpan.FromMilliseconds(200)), CancellationToken.None);

        Assert.True(result.TimedOut);
    }

    [Fact]
    public void DescribeCommandLine_QuotesArgumentsContainingSpaces()
    {
        var runner = new ProcessRunner();

        var description = runner.DescribeCommandLine(new ProcessRunRequest("tool", ["/i", "path with spaces.msi"]));

        Assert.Equal("tool /i \"path with spaces.msi\"", description);
    }
}
