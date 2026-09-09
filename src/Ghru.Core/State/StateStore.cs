using System.Text.Json;
using Ghru.Core.Configuration;
using Ghru.Core.Json;

namespace Ghru.Core.State;

/// <summary>
/// Loads/saves <see cref="RootState"/> from/to disk. Save is atomic (temp file + rename)
/// and creates the parent directory if needed. Missing state file loads as an empty state.
/// </summary>
public sealed class StateStore
{
    private readonly IGhruPaths _paths;

    public StateStore(IGhruPaths paths)
    {
        _paths = paths;
    }

    public RootState Load()
    {
        if (!File.Exists(_paths.StateFilePath))
        {
            return new RootState();
        }

        using var stream = File.OpenRead(_paths.StateFilePath);
        return JsonSerializer.Deserialize(stream, GhruJsonContext.Default.RootState)
               ?? new RootState();
    }

    public void Save(RootState state)
    {
        var dir = Path.GetDirectoryName(_paths.StateFilePath)!;
        Directory.CreateDirectory(dir);

        var tempPath = Path.Combine(dir, $".{Path.GetFileName(_paths.StateFilePath)}.{Guid.NewGuid():N}.tmp");
        using (var stream = File.Create(tempPath))
        {
            JsonSerializer.Serialize(stream, state, GhruJsonContext.Default.RootState);
        }

        File.Move(tempPath, _paths.StateFilePath, overwrite: true);
    }
}
