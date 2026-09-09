using Ghru.Core.Configuration;
using Ghru.Core.State;
using System.CommandLine;
using System.Text.Json;

namespace Ghru.Cli.Commands;

/// <summary>`ghru list` — shows tracked projects and their recorded installed version.</summary>
public static class ListCommand
{
    public static Command Create(Option<string?> configOption)
    {
        var jsonOption = new Option<bool>("--json")
        {
            Description = "Emit machine-readable JSON instead of a table.",
        };

        var command = new Command("list", "Show tracked projects.")
        {
            jsonOption,
        };

        command.SetAction(parseResult =>
        {
            var configPath = parseResult.GetValue(configOption);
            var asJson = parseResult.GetValue(jsonOption);

            var paths = new GhruPaths(configPath);
            var config = new ConfigStore(paths).Load();
            var state = new StateStore(paths).Load();

            if (asJson)
            {
                var payload = config.Projects.Select(p =>
                {
                    state.Projects.TryGetValue(p.Id, out var projectState);
                    return new
                    {
                        id = p.Id,
                        repo = p.Repo,
                        enabled = p.Enabled,
                        channel = p.Channel.ToString(),
                        installedVersion = projectState?.InstalledVersion,
                        latestKnownVersion = projectState?.LatestKnownVersion,
                        lastCheckedAt = projectState?.LastCheckedAt,
                    };
                });

                Console.WriteLine(JsonSerializer.Serialize(
                    new { schemaVersion = 1, generatedAt = DateTimeOffset.UtcNow, projects = payload },
                    new JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }

            if (config.Projects.Count == 0)
            {
                Console.WriteLine("No projects tracked yet. Use 'ghru add <owner/repo>'.");
                return 0;
            }

            Console.WriteLine($"{"ID",-20} {"REPO",-30} {"CHANNEL",-12} {"INSTALLED",-15} {"LATEST",-15} {"ENABLED"}");
            foreach (var project in config.Projects)
            {
                state.Projects.TryGetValue(project.Id, out var projectState);
                Console.WriteLine(
                    $"{project.Id,-20} {project.Repo,-30} {project.Channel,-12} " +
                    $"{projectState?.InstalledVersion ?? "-",-15} {projectState?.LatestKnownVersion ?? "-",-15} " +
                    $"{project.Enabled}");
            }

            return 0;
        });

        return command;
    }
}
