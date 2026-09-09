using Ghru.Core.Configuration;
using Ghru.Core.Downloads;
using Ghru.Core.State;
using System.CommandLine;

namespace Ghru.Cli.Commands;

/// <summary>
/// `ghru cache prune [--keep N] [--dry-run]` — deletes cached release directories that aren't
/// needed to keep the currently-installed version of each tracked project reinstallable/
/// rollback-able. See <see cref="CacheService"/> for the exact retention rule.
/// </summary>
public static class CacheCommand
{
    public static Command Create(Option<string?> configOption)
    {
        var cacheCommand = new Command("cache", "Manage the local download cache.");
        cacheCommand.Add(CreatePruneCommand(configOption));
        return cacheCommand;
    }

    private static Command CreatePruneCommand(Option<string?> configOption)
    {
        var keepOption = new Option<int>("--keep")
        {
            Description = "Number of most-recently-installed versions to retain per project, in addition to the currently installed one.",
            DefaultValueFactory = _ => 0,
        };

        var dryRunOption = new Option<bool>("--dry-run")
        {
            Description = "List what would be deleted without actually deleting it.",
        };

        var command = new Command("prune", "Delete cached installer files no longer needed for the installed version or rollback.")
        {
            keepOption,
            dryRunOption,
        };

        command.SetAction((parseResult, _) =>
        {
            var keep = parseResult.GetValue(keepOption);
            var dryRun = parseResult.GetValue(dryRunOption);
            var configPath = parseResult.GetValue(configOption);

            var paths = new GhruPaths(configPath);
            var state = new StateStore(paths).Load();
            var cacheService = new CacheService(paths.CacheDir);

            var pruned = cacheService.Prune(state.Projects, keep, dryRun);

            if (pruned.Count == 0)
            {
                Console.WriteLine("Nothing to prune.");
                return Task.FromResult(0);
            }

            long totalBytes = 0;
            foreach (var entry in pruned)
            {
                totalBytes += entry.BytesFreed;
                Console.WriteLine(dryRun
                    ? $"[dry-run] would delete '{entry.ProjectId}/{entry.Tag}' ({FormatBytes(entry.BytesFreed)}): {entry.Path}"
                    : $"Deleted '{entry.ProjectId}/{entry.Tag}' ({FormatBytes(entry.BytesFreed)}): {entry.Path}");
            }

            Console.WriteLine(dryRun
                ? $"Would free {FormatBytes(totalBytes)} across {pruned.Count} release(s)."
                : $"Freed {FormatBytes(totalBytes)} across {pruned.Count} release(s).");

            return Task.FromResult(0);
        });

        return command;
    }

    private static string FormatBytes(long bytes)
    {
        double value = bytes;
        string[] units = ["B", "KB", "MB", "GB"];
        var unitIndex = 0;
        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return $"{value:0.##} {units[unitIndex]}";
    }
}
