using Ghru.Core.Configuration;
using Ghru.Core.Platforms;
using Ghru.Core.State;
using System.CommandLine;

namespace Ghru.Cli.Commands;

/// <summary>
/// `ghru init` — writes a fresh config.json with the detected (or specified) platform.
/// Refuses to overwrite an existing config unless --force is passed.
/// </summary>
public static class InitCommand
{
    public static Command Create(Option<string?> configOption)
    {
        var forceOption = new Option<bool>("--force")
        {
            Description = "Overwrite an existing config.json.",
        };

        var command = new Command("init", "Create a new config.json with the detected platform.")
        {
            forceOption,
        };

        command.SetAction(parseResult =>
        {
            var configPath = parseResult.GetValue(configOption);
            var force = parseResult.GetValue(forceOption);

            var paths = new GhruPaths(configPath);
            var store = new ConfigStore(paths);

            if (store.Exists() && !force)
            {
                Console.Error.WriteLine(
                    $"Config already exists at '{paths.ConfigFilePath}'. Use --force to overwrite.");
                return 1;
            }

            var detected = new PlatformDetector().Detect();
            var config = new RootConfig
            {
                Platform = new PlatformOverride
                {
                    Os = OsSegment(detected),
                    Arch = ArchSegment(detected),
                },
            };

            store.Save(config);
            Console.WriteLine($"Created config at '{paths.ConfigFilePath}' (platform: {detected}).");
            return 0;
        });

        return command;
    }

    private static string OsSegment(PlatformKey key) => key.Os switch
    {
        PlatformOs.Windows => "windows",
        PlatformOs.Linux => "linux",
        PlatformOs.OsX => "osx",
        _ => throw new ArgumentOutOfRangeException(),
    };

    private static string ArchSegment(PlatformKey key) => key.Arch switch
    {
        PlatformArch.X64 => "x64",
        PlatformArch.Arm64 => "arm64",
        _ => throw new ArgumentOutOfRangeException(),
    };
}
