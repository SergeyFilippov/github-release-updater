using Ghru.Core.Configuration;
using System.CommandLine;
using System.Text.RegularExpressions;

namespace Ghru.Cli.Commands;

/// <summary>
/// `ghru add &lt;owner/repo&gt;` — appends a new project entry to config.json.
/// Per-platform asset regexes are supplied as repeated --asset key=value pairs, e.g.
///   --asset win-x64=helm-windows-amd64\.zip$
/// </summary>
public static class AddCommand
{
    public static Command Create(Option<string?> configOption)
    {
        var repoArgument = new Argument<string>("repo")
        {
            Description = "GitHub repo in 'owner/name' form.",
        };

        var idOption = new Option<string?>("--id")
        {
            Description = "Unique project id (defaults to the repo name).",
        };

        var channelOption = new Option<ReleaseChannel>("--channel")
        {
            Description = "Which releases to consider: stable, prerelease, or any.",
            DefaultValueFactory = _ => ReleaseChannel.Stable,
        };

        var assetOption = new Option<string[]>("--asset")
        {
            Description = "Per-platform asset match regex as key=value, e.g. win-x64=foo-windows\\.exe$. Repeatable.",
            AllowMultipleArgumentsPerToken = false,
        };

        var installerOption = new Option<InstallerKind>("--installer")
        {
            Description = "Installer mechanism to use for downloaded assets.",
            DefaultValueFactory = _ => InstallerKind.Auto,
        };

        var command = new Command("add", "Track a new GitHub project.")
        {
            repoArgument,
            idOption,
            channelOption,
            assetOption,
            installerOption,
        };

        command.SetAction(parseResult =>
        {
            var repo = parseResult.GetValue(repoArgument)!;
            var id = parseResult.GetValue(idOption);
            var channel = parseResult.GetValue(channelOption);
            var assetPairs = parseResult.GetValue(assetOption) ?? [];
            var installer = parseResult.GetValue(installerOption);
            var configPath = parseResult.GetValue(configOption);

            if (!Regex.IsMatch(repo, @"^[^/\s]+/[^/\s]+$"))
            {
                Console.Error.WriteLine($"Invalid repo '{repo}'. Expected 'owner/name'.");
                return 2;
            }

            var resolvedId = id ?? repo.Split('/')[1];

            var paths = new GhruPaths(configPath);
            var store = new ConfigStore(paths);
            var config = store.Exists()
                ? store.Load()
                : new RootConfig();

            if (config.Projects.Any(p => string.Equals(p.Id, resolvedId, StringComparison.OrdinalIgnoreCase)))
            {
                Console.Error.WriteLine($"Project id '{resolvedId}' already exists. Use --id to pick a different one.");
                return 1;
            }

            var project = new ProjectConfig
            {
                Id = resolvedId,
                Repo = repo,
                Channel = channel,
                Installer = installer,
            };

            foreach (var pair in assetPairs)
            {
                var separatorIndex = pair.IndexOf('=');
                if (separatorIndex <= 0 || separatorIndex == pair.Length - 1)
                {
                    Console.Error.WriteLine($"Invalid --asset value '{pair}'. Expected 'platform-key=regex'.");
                    return 2;
                }

                var platformKey = pair[..separatorIndex];
                var regex = pair[(separatorIndex + 1)..];
                project.Assets[platformKey] = new AssetSelector { Match = regex };
            }

            config.Projects.Add(project);
            store.Save(config);

            Console.WriteLine($"Added project '{resolvedId}' ({repo}).");
            Console.WriteLine($"Run 'ghru install {resolvedId}' to install it.");
            return 0;
        });

        return command;
    }
}
