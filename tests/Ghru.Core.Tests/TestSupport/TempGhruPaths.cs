using Ghru.Core.Configuration;

namespace Ghru.Core.Tests.TestSupport;

/// <summary>Points config/state/cache at a fresh temp directory for the lifetime of a test.</summary>
public sealed class TempGhruPaths : IGhruPaths, IDisposable
{
    private readonly string _root;

    public string ConfigFilePath { get; }

    public string StateFilePath { get; }

    public string CacheDir { get; }

    public TempGhruPaths()
    {
        _root = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);

        ConfigFilePath = Path.Combine(_root, "config.json");
        StateFilePath = Path.Combine(_root, "state.json");
        CacheDir = Path.Combine(_root, "cache");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; leftover temp dirs don't fail the test run.
        }
    }
}
