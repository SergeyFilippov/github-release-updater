using Ghru.Core.Configuration;
using Ghru.Core.State;
using System.CommandLine;

namespace Ghru.Cli.Commands;

/// <summary>`ghru set-version &lt;id&gt; &lt;version&gt;` — records the installed version manually.</summary>
public static class SetVersionCommand
{
    public static Command Create(Option<string?> configOption)
    {
        var idArgument = new Argument<string>("id")
        {
            Description = "Project id.",
        };

        var versionArgument = new Argument<string>("version")
        {
            Description = "Installed version to record (without any 'v' prefix, e.g. 3.16.2).",
        };

        var command = new Command("set-version", "Manually record the installed version of a project.")
        {
            idArgument,
            versionArgument,
        };

        command.SetAction(parseResult =>
        {
            var id = parseResult.GetValue(idArgument)!;
            var version = parseResult.GetValue(versionArgument)!;
            var configPath = parseResult.GetValue(configOption);

            var paths = new GhruPaths(configPath);
            var config = new ConfigStore(paths).Load();

            if (!config.Projects.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                Console.Error.WriteLine($"No project with id '{id}' found. Use 'ghru add' first.");
                return 1;
            }

            var stateStore = new StateStore(paths);
            var state = stateStore.Load();

            if (!state.Projects.TryGetValue(id, out var projectState))
            {
                projectState = new ProjectState();
                state.Projects[id] = projectState;
            }

            projectState.InstalledVersion = version;
            projectState.InstalledAt = DateTimeOffset.UtcNow;

            stateStore.Save(state);
            Console.WriteLine($"Recorded installed version '{version}' for '{id}'.");
            return 0;
        });

        return command;
    }
}
