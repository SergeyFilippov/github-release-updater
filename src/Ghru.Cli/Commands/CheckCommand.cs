using Ghru.Core.Configuration;
using Ghru.Core.GitHub;
using Ghru.Core.Platforms;
using Ghru.Core.Releases;
using Ghru.Core.State;
using System.CommandLine;
using System.Text.Json;

namespace Ghru.Cli.Commands;

/// <summary>
/// `ghru check [id...]` — fetches the latest matching release per tracked project and compares
/// it against the recorded installed version. Exit code 10 signals at least one outdated project
/// (for scripting); 3 signals a rate-limit error; 0 otherwise.
/// </summary>
public static class CheckCommand
{
    private const int ExitOutdated = 10;
    private const int ExitRateLimited = 3;

    public static Command Create(Option<string?> configOption)
    {
        var idsArgument = new Argument<string[]>("ids")
        {
            Description = "Project ids to check (defaults to all enabled projects).",
            Arity = ArgumentArity.ZeroOrMore,
        };

        var jsonOption = new Option<bool>("--json")
        {
            Description = "Emit machine-readable JSON instead of a table.",
        };

        var tokenOption = new Option<string?>("--token")
        {
            Description = "GitHub token (overrides config/env token resolution).",
        };

        var platformOption = new Option<string?>("--platform")
        {
            Description = "Override the platform used for asset matching, e.g. 'linux-x64'.",
        };

        var command = new Command("check", "Check tracked projects for newer releases.")
        {
            idsArgument,
            jsonOption,
            tokenOption,
            platformOption,
        };

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var ids = parseResult.GetValue(idsArgument) ?? [];
            var asJson = parseResult.GetValue(jsonOption);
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
                    ? "No enabled projects to check."
                    : "No matching enabled projects found for the given ids.");
                return 1;
            }

            var token = GitHubTokenResolver.Resolve(config.GitHub, explicitToken);
            using var httpClient = new HttpClient();
            var etagCache = new FileETagCache(paths.CacheDir);
            var gitHubClient = new GitHubClient(httpClient, etagCache, config.GitHub.ApiBaseUrl, token);
            var checkService = new CheckService(gitHubClient);

            var results = new List<ProjectCheckResult>();
            foreach (var project in projects)
            {
                if (!state.Projects.TryGetValue(project.Id, out var projectState))
                {
                    projectState = new ProjectState();
                    state.Projects[project.Id] = projectState;
                }

                var result = await checkService
                    .CheckProjectAsync(project, projectState, platformKey, cancellationToken)
                    .ConfigureAwait(false);
                results.Add(result);
            }

            stateStore.Save(state);

            if (asJson)
            {
                PrintJson(results);
            }
            else
            {
                PrintTable(results);
            }

            if (results.Any(r => r.Status == CheckStatus.Error && r.ErrorMessage?.Contains("rate limit") == true))
            {
                return ExitRateLimited;
            }

            return results.Any(r => r.Status is CheckStatus.Outdated or CheckStatus.NoInstalledVersion)
                ? ExitOutdated
                : 0;
        });

        return command;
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

    private static void PrintJson(List<ProjectCheckResult> results)
    {
        var payload = results.Select(r => new
        {
            id = r.Id,
            repo = r.Repo,
            status = r.Status.ToString(),
            installedVersion = r.InstalledVersion,
            latestVersion = r.LatestVersion,
            latestTag = r.LatestTag,
            releaseUrl = r.ReleaseUrl,
            error = r.ErrorMessage,
        });

        Console.WriteLine(JsonSerializer.Serialize(
            new { schemaVersion = 1, generatedAt = DateTimeOffset.UtcNow, projects = payload },
            new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void PrintTable(List<ProjectCheckResult> results)
    {
        Console.WriteLine($"{"ID",-20} {"STATUS",-18} {"INSTALLED",-15} {"LATEST",-15}");
        foreach (var result in results)
        {
            Console.WriteLine(
                $"{result.Id,-20} {result.Status,-18} {result.InstalledVersion ?? "-",-15} {result.LatestVersion ?? "-",-15}");

            if (result.ErrorMessage is not null)
            {
                Console.WriteLine($"  {result.ErrorMessage}");
            }
        }
    }
}
