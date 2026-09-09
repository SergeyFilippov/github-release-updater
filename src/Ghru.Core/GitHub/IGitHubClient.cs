namespace Ghru.Core.GitHub;

/// <summary>Thrown when GitHub responds with a rate-limit or abuse-detection error after retries.</summary>
public sealed class GitHubRateLimitException : Exception
{
    public DateTimeOffset? ResetAt { get; }

    public GitHubRateLimitException(string message, DateTimeOffset? resetAt) : base(message)
    {
        ResetAt = resetAt;
    }
}

/// <summary>Thrown for any other non-success GitHub API response.</summary>
public sealed class GitHubApiException : Exception
{
    public int StatusCode { get; }

    public GitHubApiException(string message, int statusCode) : base(message)
    {
        StatusCode = statusCode;
    }
}

public interface IGitHubClient
{
    /// <summary>
    /// Fetches releases for a repo, newest-first, excluding drafts. When <paramref name="stableOnly"/>
    /// is true, only the single latest non-prerelease release is fetched (mirrors GitHub's
    /// "/releases/latest" semantics); otherwise a page of recent releases (including prereleases) is returned.
    /// </summary>
    Task<IReadOnlyList<GitHubRelease>> GetReleasesAsync(
        string repo, bool stableOnly, CancellationToken cancellationToken);
}
