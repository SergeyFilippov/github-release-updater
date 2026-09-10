using Ghru.Cli.Commands;
using Ghru.Core.Releases;
using System.CommandLine;

var configOption = new Option<string?>("--config")
{
    Description = "Path to config.json (overrides the OS default location).",
};

var rootCommand = new RootCommand("ghru — track GitHub releases, compare versions, and install updates.")
{
    configOption,
};

rootCommand.Add(InitCommand.Create(configOption));
rootCommand.Add(AddCommand.Create(configOption));
rootCommand.Add(RemoveCommand.Create(configOption));
rootCommand.Add(ListCommand.Create(configOption));
rootCommand.Add(SetVersionCommand.Create(configOption));
rootCommand.Add(CheckCommand.Create(configOption));
rootCommand.Add(DownloadCommand.Create(configOption));
rootCommand.Add(UpdateCommand.Create(configOption, InstallMode.Install));
rootCommand.Add(UpdateCommand.Create(configOption, InstallMode.Update));
rootCommand.Add(HistoryCommand.Create(configOption));
rootCommand.Add(RollbackCommand.Create(configOption));
rootCommand.Add(CacheCommand.Create(configOption));

var parseResult = rootCommand.Parse(args);
return await parseResult.InvokeAsync();
