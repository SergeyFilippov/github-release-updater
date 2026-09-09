using Ghru.Core.Installers;

namespace Ghru.Core.Tests.Installers;

/// <summary>Records requests and returns a scripted result per call, without spawning any process.</summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Queue<ProcessRunResult> _results;

    public List<ProcessRunRequest> Requests { get; } = new();

    public FakeProcessRunner(params ProcessRunResult[] results)
    {
        _results = new Queue<ProcessRunResult>(results);
    }

    public string DescribeCommandLine(ProcessRunRequest request) =>
        $"{request.FileName} {string.Join(' ', request.Arguments)}".TrimEnd();

    public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        var result = _results.Count > 0
            ? _results.Dequeue()
            : new ProcessRunResult(0, string.Empty, string.Empty, TimedOut: false);
        return Task.FromResult(result);
    }
}
