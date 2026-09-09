using Ghru.Core.Configuration;

namespace Ghru.Core.GitHub;

/// <summary>
/// Resolves a GitHub token in priority order: explicit CLI value, config's configured
/// env var, then the conventional GITHUB_TOKEN / GH_TOKEN env vars. Returns null (anonymous)
/// if none are set. Never logged or written back to config.
/// </summary>
public static class GitHubTokenResolver
{
    public static string? Resolve(GitHubOptions options, string? explicitToken)
    {
        if (!string.IsNullOrWhiteSpace(explicitToken))
        {
            return explicitToken;
        }

        var fromConfiguredVar = Environment.GetEnvironmentVariable(options.TokenEnvVar);
        if (!string.IsNullOrWhiteSpace(fromConfiguredVar))
        {
            return fromConfiguredVar;
        }

        var fromGitHubToken = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
        if (!string.IsNullOrWhiteSpace(fromGitHubToken))
        {
            return fromGitHubToken;
        }

        return Environment.GetEnvironmentVariable("GH_TOKEN");
    }
}
