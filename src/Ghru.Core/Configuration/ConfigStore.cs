using System.Text.Json;
using Ghru.Core.Json;

namespace Ghru.Core.Configuration;

/// <summary>
/// Loads/saves <see cref="RootConfig"/> from/to disk. Save is atomic (temp file + rename)
/// and creates the parent directory if needed.
/// </summary>
public sealed class ConfigStore
{
    private readonly IGhruPaths _paths;

    public ConfigStore(IGhruPaths paths)
    {
        _paths = paths;
    }

    public bool Exists() => File.Exists(_paths.ConfigFilePath);

    public RootConfig Load()
    {
        if (!Exists())
        {
            throw new FileNotFoundException(
                $"Config file not found at '{_paths.ConfigFilePath}'. Run 'ghru init' first.",
                _paths.ConfigFilePath);
        }

        using var stream = File.OpenRead(_paths.ConfigFilePath);
        return JsonSerializer.Deserialize(stream, GhruJsonContext.Default.RootConfig)
               ?? throw new InvalidDataException($"Config file at '{_paths.ConfigFilePath}' is empty or invalid.");
    }

    public void Save(RootConfig config)
    {
        var dir = Path.GetDirectoryName(_paths.ConfigFilePath)!;
        Directory.CreateDirectory(dir);

        var tempPath = Path.Combine(dir, $".{Path.GetFileName(_paths.ConfigFilePath)}.{Guid.NewGuid():N}.tmp");
        using (var stream = File.Create(tempPath))
        {
            JsonSerializer.Serialize(stream, config, GhruJsonContext.Default.RootConfig);
        }

        File.Move(tempPath, _paths.ConfigFilePath, overwrite: true);
    }
}
