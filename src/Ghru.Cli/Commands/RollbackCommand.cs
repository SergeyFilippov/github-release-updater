using Ghru.Core.Configuration;
using Ghru.Core.Installers;
using Ghru.Core.Releases;
using Ghru.Core.State;
using System.CommandLine;

namespace Ghru.Cli.Commands;

/// <summary>
/// `ghru rollback &lt;id&gt; [--to &lt;version&gt;] [--yes] [--dry-run]` — reinstalls a previously cached,
/// successfully-installed version. Defaults to the most recent successful install other than the
/// currently recorded one; never re-downloads a missing cached installer (see RollbackService).
/// </summary>
public static class RollbackCommand
{
    private const int ExitInstallerMissing = 4;

    public static Command Create(Option<string?> configOption)
    {
        var idArgument = new Argument<string>("id")
        {
            Description = "Project id to roll back.",
        };

        var toOption = new Option<string?>("--to")
        {
            Description = "Specific previously-installed version to roll back to (defaults to the most recent other successful install).",
        };

        var yesOption = new Option<bool>("--yes")
        {
            Description = "Skip the confirmation prompt before reinstalling.",
        };

        var dryRunOption = new Option<bool>("--dry-run")
        {
            Description = "Print the installer command that would run, without executing it.",
        };

        var command = new Command("rollback", "Reinstall a previously cached, successfully-installed version.")
        {
            idArgument,
            toOption,
            yesOption,
            dryRunOption,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var id = parseResult.GetValue(idArgument)!;
            var targetVersion = parseResult.GetValue(toOption);
            var yes = parseResult.GetValue(yesOption);
            var dryRun = parseResult.GetValue(dryRunOption);
            var configPath = parseResult.GetValue(configOption);

            var paths = new GhruPaths(configPath);
            var config = new ConfigStore(paths).Load();
            var project = config.Projects.FirstOrDefault(p =>
                string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
            if (project is null)
            {
                Console.Error.WriteLine($"No project with id '{id}' found.");
                return 1;
            }

            var stateStore = new StateStore(paths);
            var state = stateStore.Load();
            if (!state.Projects.TryGetValue(project.Id, out var projectState))
            {
                projectState = new ProjectState();
                state.Projects[project.Id] = projectState;
            }

            if (!yes && !dryRun && config.Defaults.ConfirmBeforeInstall)
            {
                Console.Write($"Roll back '{project.Id}' to {(targetVersion is null ? "the previous version" : targetVersion)}? [y/N] ");
                var response = Console.ReadLine();
                if (!string.Equals(response?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Rollback cancelled.");
                    return 0;
                }
            }

            var processRunner = new ProcessRunner();
            var installerRegistry = new InstallerRegistry(processRunner);
            var binDir = config.Paths.BinDir ?? Path.Combine(paths.CacheDir, "..", "bin");
            var appImageDir = config.Paths.AppImageDir ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications");
            var rollbackService = new RollbackService(installerRegistry, binDir, appImageDir);

            var outcome = await rollbackService
                .RollbackAsync(project, projectState, targetVersion, dryRun, cancellationToken)
                .ConfigureAwait(false);

            stateStore.Save(state);

            return PrintOutcomeAndExitCode(outcome);
        });

        return command;
    }

    private static int PrintOutcomeAndExitCode(RollbackOutcome outcome)
    {
        switch (outcome.Status)
        {
            case RollbackStatus.Installed:
                Console.WriteLine($"'{outcome.ProjectId}' rolled back to {outcome.Version} ({outcome.Tag}).");
                return 0;

            case RollbackStatus.DryRun:
                Console.WriteLine($"[dry-run] '{outcome.ProjectId}' would run: {outcome.CommandLine}");
                return 0;

            case RollbackStatus.RequiresElevationOnWindows:
                Console.Error.WriteLine($"'{outcome.ProjectId}' requires elevation: {outcome.ErrorMessage}");
                return 1;

            case RollbackStatus.NoPreviousSuccessfulInstall:
            case RollbackStatus.TargetVersionNotFound:
                Console.Error.WriteLine(outcome.ErrorMessage);
                return 1;

            case RollbackStatus.CachedInstallerMissing:
                Console.Error.WriteLine(outcome.ErrorMessage);
                return ExitInstallerMissing;

            case RollbackStatus.InstallFailed:
            case RollbackStatus.InstallTimedOut:
            default:
                Console.Error.WriteLine($"'{outcome.ProjectId}' rollback failed: {outcome.ErrorMessage}");
                return 1;
        }
    }
}
