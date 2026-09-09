using Ghru.Core.Configuration;
using Ghru.Core.State;
using System.CommandLine;
using System.Text.Json;

namespace Ghru.Cli.Commands;

/// <summary>
/// `ghru history &lt;id&gt; [--limit N] [--json]` — prints recorded install/download attempts for a
/// tracked project, newest first.
/// </summary>
public static class HistoryCommand
{
    public static Command Create(Option<string?> configOption)
    {
        var idArgument = new Argument<string>("id")
        {
            Description = "Project id to show history for.",
        };

        var limitOption = new Option<int>("--limit")
        {
            Description = "Maximum number of entries to show (defaults to all).",
            DefaultValueFactory = _ => int.MaxValue,
        };

        var jsonOption = new Option<bool>("--json")
        {
            Description = "Emit machine-readable JSON instead of a table.",
        };

        var command = new Command("history", "Show recorded install/download history for a tracked project.")
        {
            idArgument,
            limitOption,
            jsonOption,
        };

        command.SetAction((parseResult, _) =>
        {
            var id = parseResult.GetValue(idArgument)!;
            var limit = parseResult.GetValue(limitOption);
            var asJson = parseResult.GetValue(jsonOption);
            var configPath = parseResult.GetValue(configOption);

            var paths = new GhruPaths(configPath);
            var config = new ConfigStore(paths).Load();
            var project = config.Projects.FirstOrDefault(p =>
                string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
            if (project is null)
            {
                Console.Error.WriteLine($"No project with id '{id}' found.");
                return Task.FromResult(1);
            }

            var state = new StateStore(paths).Load();
            if (!state.Projects.TryGetValue(project.Id, out var projectState))
            {
                projectState = new ProjectState();
            }

            var entries = projectState.History.Take(limit).ToList();

            if (asJson)
            {
                PrintJson(project.Id, entries);
            }
            else
            {
                PrintTable(project.Id, entries);
            }

            return Task.FromResult(0);
        });

        return command;
    }

    private static void PrintJson(string projectId, List<InstallHistoryEntry> entries)
    {
        var payload = entries.Select(e => new
        {
            version = e.Version,
            tag = e.Tag,
            assetName = e.AssetName,
            cachedInstallerPath = e.CachedInstallerPath,
            sha256 = e.Sha256,
            installedAt = e.InstalledAt,
            result = e.Result.ToString(),
            errorExcerpt = e.ErrorExcerpt,
        });

        Console.WriteLine(JsonSerializer.Serialize(
            new { schemaVersion = 1, projectId, entries = payload },
            new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void PrintTable(string projectId, List<InstallHistoryEntry> entries)
    {
        if (entries.Count == 0)
        {
            Console.WriteLine($"No history recorded for '{projectId}'.");
            return;
        }

        Console.WriteLine($"{"VERSION",-15} {"TAG",-15} {"RESULT",-14} {"INSTALLED AT",-25} ASSET");
        foreach (var entry in entries)
        {
            Console.WriteLine(
                $"{entry.Version,-15} {entry.Tag,-15} {entry.Result,-14} {entry.InstalledAt,-25:O} {entry.AssetName ?? "-"}");

            if (entry.ErrorExcerpt is not null)
            {
                Console.WriteLine($"  {entry.ErrorExcerpt}");
            }
        }
    }
}
