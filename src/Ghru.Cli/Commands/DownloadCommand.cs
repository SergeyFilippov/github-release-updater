using Ghru.Core.Configuration;
using Ghru.Core.Downloads;
using Ghru.Core.GitHub;
using Ghru.Core.Platforms;
using Ghru.Core.State;
using System.CommandLine;

namespace Ghru.Cli.Commands;

/// <summary>
/// `ghru download &lt;id&gt; [--version &lt;tag&gt;]` — downloads (and verifies) the matching asset
/// for a tracked project into the cache, recording a download-only history entry.
/// </summary>
public static class DownloadCommand
{
    public static Command Create(Option<string?> configOption)
    {
        var idArgument = new Argument<string>("id")
        {
            Description = "Project id to download.",
        };

        var versionOption = new Option<string?>("--version")
        {
            Description = "Specific release tag to download (defaults to the latest matching the project's channel).",
        };

        var tokenOption = new Option<string?>("--token")
        {
            Description = "GitHub token (overrides config/env token resolution).",
        };

        var platformOption = new Option<string?>("--platform")
        {
            Description = "Override the platform used for asset matching, e.g. 'linux-x64'.",
        };

        var requireChecksumOption = new Option<bool>("--require-checksum")
        {
            Description = "Fail the download if no checksum is available to verify against.",
        };

        var command = new Command("download", "Download the release asset for a tracked project without installing.")
        {
            idArgument,
            versionOption,
            tokenOption,
            platformOption,
            requireChecksumOption,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var id = parseResult.GetValue(idArgument)!;
            var tag = parseResult.GetValue(versionOption);
            var explicitToken = parseResult.GetValue(tokenOption);
            var platformOverride = parseResult.GetValue(platformOption);
            var requireChecksum = parseResult.GetValue(requireChecksumOption);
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

            var platformKey = new PlatformResolver()
                .Resolve(config.Platform, platformOverride)
                .ToString();

            var token = GitHubTokenResolver.Resolve(config.GitHub, explicitToken);
            using var httpClient = new HttpClient();
            var etagCache = new FileETagCache(paths.CacheDir);
            var gitHubClient = new GitHubClient(httpClient, etagCache, config.GitHub.ApiBaseUrl, token);
            var downloader = new AssetDownloader(httpClient);
            var downloadService = new DownloadService(gitHubClient, downloader, paths.CacheDir, requireChecksum);

            var outcome = await downloadService
                .DownloadAsync(project, platformKey, tag, cancellationToken)
                .ConfigureAwait(false);

            var stateStore = new StateStore(paths);
            var state = stateStore.Load();
            if (!state.Projects.TryGetValue(project.Id, out var projectState))
            {
                projectState = new ProjectState();
                state.Projects[project.Id] = projectState;
            }

            switch (outcome.Status)
            {
                case DownloadStatus.Downloaded:
                case DownloadStatus.AlreadyCached:
                    projectState.History.Insert(0, new InstallHistoryEntry
                    {
                        Version = outcome.Version!,
                        Tag = outcome.Tag!,
                        AssetName = outcome.AssetName,
                        CachedInstallerPath = outcome.FilePath,
                        Sha256 = outcome.Sha256,
                        InstalledAt = DateTimeOffset.UtcNow,
                        Result = InstallResult.DownloadOnly,
                    });
                    stateStore.Save(state);

                    Console.WriteLine(outcome.Status == DownloadStatus.AlreadyCached
                        ? $"Already cached: {outcome.FilePath}"
                        : $"Downloaded '{outcome.AssetName}' ({outcome.Version}) to {outcome.FilePath}");
                    return 0;

                case DownloadStatus.NoMatchingRelease:
                    Console.Error.WriteLine(tag is not null
                        ? $"No release found for tag '{tag}'."
                        : "No release matches the project's channel/tag configuration.");
                    return 1;

                case DownloadStatus.NoAssetForPlatform:
                    Console.Error.WriteLine(
                        $"Release '{outcome.Tag}' has no asset matching platform '{platformKey}'. Check the project's --asset regex.");
                    return 1;

                case DownloadStatus.ChecksumMismatch:
                    Console.Error.WriteLine(outcome.ErrorMessage);
                    return 4;

                case DownloadStatus.ChecksumUnavailable:
                    Console.Error.WriteLine(outcome.ErrorMessage);
                    return 4;

                case DownloadStatus.Error:
                default:
                    Console.Error.WriteLine(outcome.ErrorMessage ?? "Download failed.");
                    return outcome.ErrorMessage?.Contains("rate limit") == true ? 3 : 1;
            }
        });

        return command;
    }
}
