using Ghru.Core.Configuration;
using Ghru.Core.Downloads;
using Ghru.Core.GitHub;
using Ghru.Core.Installers;
using Ghru.Core.Platforms;
using Ghru.Core.Releases;
using Ghru.Core.State;
using System.CommandLine;

namespace Ghru.Cli.Commands;

/// <summary>
/// `ghru update [id...]` / `ghru install [id...]` - downloads and installs the latest matching
/// release for tracked projects. `update` refuses (unless --force) projects that have never been
/// installed; `install` refuses (unless --force) projects that already have a recorded installed
/// version. `update` skips projects whose installed version is already equal to or newer than the
/// latest release (unless --force). Prompts [Y/n] per pending install, showing the versions, unless
/// --yes is passed (or the defaults' confirmBeforeInstall is false). --dry-run prints the exact installer command
/// without executing it. --download-only stops after caching the asset.
/// </summary>
public static class UpdateCommand
{
    private const int ExitRateLimited = 3;
    private const int ExitChecksumFailed = 4;

    public static Command Create(Option<string?> configOption, InstallMode mode)
    {
        var isInstall = mode == InstallMode.Install;
        var commandName = isInstall ? "install" : "update";
        var commandDescription = isInstall
            ? "Install the latest matching release for tracked projects that aren't installed yet."
            : "Download and install the latest matching release for already-installed tracked projects.";

        var idsArgument = new Argument<string[]>("ids")
        {
            Description = isInstall
                ? "Project ids to install."
                : "Project ids to update (defaults to all enabled projects).",
            Arity = isInstall ? ArgumentArity.OneOrMore : ArgumentArity.ZeroOrMore,
        };

        var yesOption = new Option<bool>("--yes")
        {
            Description = "Skip the confirmation prompt before installing.",
        };

        var dryRunOption = new Option<bool>("--dry-run")
        {
            Description = "Print the installer command that would run, without executing it.",
        };

        var downloadOnlyOption = new Option<bool>("--download-only")
        {
            Description = "Download and verify the asset but do not install it.",
        };

        var requireChecksumOption = new Option<bool>("--require-checksum")
        {
            Description = "Fail the update if no checksum is available to verify against.",
        };

        var forceOption = new Option<bool>("--force")
        {
            Description = isInstall
                ? "Reinstall even if a version is already recorded as installed."
                : "Install even if no version is currently recorded as installed.",
        };

        var tokenOption = new Option<string?>("--token")
        {
            Description = "GitHub token (overrides config/env token resolution).",
        };

        var platformOption = new Option<string?>("--platform")
        {
            Description = "Override the platform used for asset matching, e.g. 'linux-x64'.",
        };

        var command = new Command(commandName, commandDescription)
        {
            idsArgument,
            yesOption,
            dryRunOption,
            downloadOnlyOption,
            requireChecksumOption,
            forceOption,
            tokenOption,
            platformOption,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var ids = parseResult.GetValue(idsArgument) ?? [];
            var yes = parseResult.GetValue(yesOption);
            var dryRun = parseResult.GetValue(dryRunOption);
            var downloadOnly = parseResult.GetValue(downloadOnlyOption);
            var requireChecksum = parseResult.GetValue(requireChecksumOption);
            var force = parseResult.GetValue(forceOption);
            var explicitToken = parseResult.GetValue(tokenOption);
            var platformOverride = parseResult.GetValue(platformOption);
            var configPath = parseResult.GetValue(configOption);

            var paths = new GhruPaths(configPath);
            var config = new ConfigStore(paths).Load();
            var stateStore = new StateStore(paths);
            var state = stateStore.Load();

            var platformKey = new PlatformResolver()
                .Resolve(config.Platform, platformOverride)
                .ToString();

            var projects = SelectProjects(config.Projects, ids);
            if (projects.Count == 0)
            {
                Console.Error.WriteLine(ids.Length == 0
                    ? "No enabled projects to update."
                    : "No matching enabled projects found for the given ids.");
                return 1;
            }

            var token = GitHubTokenResolver.Resolve(config.GitHub, explicitToken);
            using var httpClient = new HttpClient();
            var etagCache = new FileETagCache(paths.CacheDir);
            var gitHubClient = new GitHubClient(httpClient, etagCache, config.GitHub.ApiBaseUrl, token);
            var downloader = new AssetDownloader(httpClient);
            var downloadService = new DownloadService(gitHubClient, downloader, paths.CacheDir, requireChecksum);
            var processRunner = new ProcessRunner();
            var installerRegistry = new InstallerRegistry(processRunner);
            var binDir = config.Paths.BinDir ?? Path.Combine(paths.CacheDir, "..", "bin");
            var appImageDir = config.Paths.AppImageDir ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications");
            var updateService = new UpdateService(downloadService, installerRegistry, binDir, appImageDir);

            var exitCode = 0;

            foreach (var project in projects)
            {
                if (!state.Projects.TryGetValue(project.Id, out var projectState))
                {
                    projectState = new ProjectState();
                    state.Projects[project.Id] = projectState;
                }

                Func<string?, string, bool>? confirm = null;
                if (!yes && !dryRun && !downloadOnly && config.Defaults.ConfirmBeforeInstall)
                {
                    confirm = (installed, latest) => Confirm(project, installed, latest);
                }

                var outcome = await updateService
                    .UpdateAsync(project, projectState, platformKey, mode, force, downloadOnly, dryRun, cancellationToken, confirm)
                    .ConfigureAwait(false);

                PrintOutcome(outcome);

                exitCode = Math.Max(exitCode, ExitCodeFor(outcome));
            }

            stateStore.Save(state);
            return exitCode;
        });

        return command;
    }

    private static bool Confirm(ProjectConfig project, string? installedVersion, string latestVersion)
    {
        var change = string.IsNullOrEmpty(installedVersion)
            ? $"Install '{project.Id}' ({project.Repo}) {latestVersion}"
            : $"Update '{project.Id}' ({project.Repo}) {installedVersion} -> {latestVersion}";

        Console.Write($"{change}? [Y/n] ");
        var response = Console.ReadLine()?.Trim();

        // null means stdin is closed (non-interactive); don't install without an answer.
        return response is not null
            && (response.Length == 0
                || string.Equals(response, "y", StringComparison.OrdinalIgnoreCase)
                || string.Equals(response, "yes", StringComparison.OrdinalIgnoreCase));
    }

    private static List<ProjectConfig> SelectProjects(List<ProjectConfig> allProjects, string[] ids)
    {
        if (ids.Length == 0)
        {
            return allProjects.Where(p => p.Enabled).ToList();
        }

        return allProjects
            .Where(p => ids.Any(id => string.Equals(id, p.Id, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    private static void PrintOutcome(UpdateOutcome outcome)
    {
        switch (outcome.Status)
        {
            case UpdateStatus.Installed:
                Console.WriteLine($"'{outcome.ProjectId}' installed successfully: {outcome.Version} ({outcome.Tag}).");
                break;
            case UpdateStatus.DryRun:
                Console.WriteLine($"[dry-run] '{outcome.ProjectId}' would run: {outcome.CommandLine}");
                break;
            case UpdateStatus.DownloadOnly:
                Console.WriteLine($"'{outcome.ProjectId}' downloaded {outcome.Version} ({outcome.Tag}), not installed.");
                break;
            case UpdateStatus.NoMatchingRelease:
                Console.Error.WriteLine($"'{outcome.ProjectId}': no release matches the configured channel/tag pattern.");
                break;
            case UpdateStatus.NoAssetForPlatform:
                Console.Error.WriteLine($"'{outcome.ProjectId}': release '{outcome.Tag}' has no matching asset for this platform.");
                break;
            case UpdateStatus.ChecksumMismatch:
            case UpdateStatus.ChecksumUnavailable:
            case UpdateStatus.InstallFailed:
            case UpdateStatus.InstallTimedOut:
            case UpdateStatus.Error:
                Console.Error.WriteLine($"'{outcome.ProjectId}' failed: {outcome.ErrorMessage}");
                break;
            case UpdateStatus.RequiresElevationOnWindows:
                Console.Error.WriteLine($"'{outcome.ProjectId}' requires elevation: {outcome.ErrorMessage}");
                break;
            case UpdateStatus.AlreadyInstalled:
                Console.Error.WriteLine(
                    $"'{outcome.ProjectId}' is already installed at {outcome.Version} — use 'ghru update {outcome.ProjectId}', or 'ghru install {outcome.ProjectId} --force' to reinstall.");
                break;
            case UpdateStatus.NotInstalled:
                Console.Error.WriteLine(
                    $"'{outcome.ProjectId}' is not installed — use 'ghru install {outcome.ProjectId}'.");
                break;
            case UpdateStatus.UpToDate:
                Console.WriteLine($"'{outcome.ProjectId}' is up to date ({outcome.Version}).");
                break;
            case UpdateStatus.Skipped:
                Console.WriteLine($"Skipped '{outcome.ProjectId}'.");
                break;
        }
    }

    private static int ExitCodeFor(UpdateOutcome outcome) => outcome.Status switch
    {
        UpdateStatus.Installed or UpdateStatus.DryRun or UpdateStatus.DownloadOnly
            or UpdateStatus.UpToDate or UpdateStatus.Skipped => 0,
        UpdateStatus.ChecksumMismatch or UpdateStatus.ChecksumUnavailable => ExitChecksumFailed,
        UpdateStatus.Error when outcome.ErrorMessage?.Contains("rate limit") == true => ExitRateLimited,
        _ => 1,
    };
}
