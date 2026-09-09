using Ghru.Core.Configuration;
using System.CommandLine;

namespace Ghru.Cli.Commands;

/// <summary>`ghru remove &lt;id&gt;` — removes a project from config.json.</summary>
public static class RemoveCommand
{
    public static Command Create(Option<string?> configOption)
    {
        var idArgument = new Argument<string>("id")
        {
            Description = "Project id to remove.",
        };

        var command = new Command("remove", "Stop tracking a project.")
        {
            idArgument,
        };

        command.SetAction(parseResult =>
        {
            var id = parseResult.GetValue(idArgument)!;
            var configPath = parseResult.GetValue(configOption);

            var paths = new GhruPaths(configPath);
            var store = new ConfigStore(paths);
            var config = store.Load();

            var removed = config.Projects.RemoveAll(p =>
                string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

            if (removed == 0)
            {
                Console.Error.WriteLine($"No project with id '{id}' found.");
                return 1;
            }

            store.Save(config);
            Console.WriteLine($"Removed project '{id}'.");
            return 0;
        });

        return command;
    }
}
