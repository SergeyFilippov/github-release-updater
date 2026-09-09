using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Ghru.Core.GitHub;

/// <summary>
/// GitHub REST API client for release listing. Uses conditional GETs (ETag) to avoid burning
/// rate limit on unchanged data, and retries with bounded backoff on rate-limit/secondary-limit
/// responses before surfacing <see cref="GitHubRateLimitException"/>.
/// </summary>
public sealed class GitHubClient : IGitHubClient
{
    private const string DefaultApiBaseUrl = "https://api.github.com";
    private const string UserAgent = "ghru";
    private const int MaxRetries = 3;

    private readonly HttpClient _httpClient;
    private readonly IETagCache _etagCache;
    private readonly string _apiBaseUrl;
    private readonly string? _token;
    private readonly TimeProvider _timeProvider;

    public GitHubClient(
        HttpClient httpClient,
        IETagCache etagCache,
        string? apiBaseUrl = null,
        string? token = null,
        TimeProvider? timeProvider = null)
    {
        _httpClient = httpClient;
        _etagCache = etagCache;
        _apiBaseUrl = (apiBaseUrl ?? DefaultApiBaseUrl).TrimEnd('/');
        _token = token;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<IReadOnlyList<GitHubRelease>> GetReleasesAsync(
        string repo, bool stableOnly, CancellationToken cancellationToken)
    {
        var path = stableOnly ? $"/repos/{repo}/releases/latest" : $"/repos/{repo}/releases?per_page=30";
        var body = await GetWithEtagAsync(path, cancellationToken).ConfigureAwait(false);

        if (body is null)
        {
            return [];
        }

        if (stableOnly)
        {
            var release = JsonSerializer.Deserialize(body, GitHubJsonContext.Default.GitHubRelease);
            return release is { Draft: false } ? [release] : [];
        }

        var releases = JsonSerializer.Deserialize(body, GitHubJsonContext.Default.ListGitHubRelease) ?? [];
        return releases.Where(r => !r.Draft).ToList();
    }

    /// <summary>
    /// Performs a conditional GET against <paramref name="path"/>, retrying on rate-limit
    /// responses. Returns null for 404 (e.g. repo has no releases yet / "/releases/latest" miss).
    /// </summary>
    private async Task<string?> GetWithEtagAsync(string path, CancellationToken cancellationToken)
    {
        var url = $"{_apiBaseUrl}{path}";
        var cached = _etagCache.TryGet(url);

        for (var attempt = 0; attempt <= MaxRetries; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue(UserAgent, "1.0"));
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

            if (!string.IsNullOrEmpty(_token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            }

            if (cached is not null)
            {
                request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(EnsureQuoted(cached.ETag)));
            }

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotModified && cached is not null)
            {
                return cached.Body;
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (IsRateLimited(response))
            {
                if (attempt < MaxRetries)
                {
                    var delay = ComputeBackoffDelay(response, attempt);
                    await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                throw new GitHubRateLimitException(
                    "GitHub API rate limit exceeded. Set a token via --token, GITHUB_TOKEN, or config.github.tokenEnvVar to raise the limit.",
                    TryParseResetAt(response));
            }

            if (!response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                throw new GitHubApiException(
                    $"GitHub API request to '{path}' failed with {(int)response.StatusCode}: {content}",
                    (int)response.StatusCode);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (response.Headers.ETag is { } etag)
            {
                _etagCache.Set(url, new ETagCacheEntry(etag.Tag, body));
            }

            return body;
        }

        // Unreachable: the loop always returns or throws.
        throw new InvalidOperationException("Unreachable retry loop exit.");
    }

    private static bool IsRateLimited(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            return true;
        }

        if (response.StatusCode == HttpStatusCode.Forbidden &&
            response.Headers.TryGetValues("x-ratelimit-remaining", out var remaining) &&
            remaining.FirstOrDefault() == "0")
        {
            return true;
        }

        return false;
    }

    private static TimeSpan ComputeBackoffDelay(HttpResponseMessage response, int attempt)
    {
        if (response.Headers.TryGetValues("retry-after", out var retryAfterValues) &&
            int.TryParse(retryAfterValues.FirstOrDefault(), out var retryAfterSeconds))
        {
            return TimeSpan.FromSeconds(retryAfterSeconds);
        }

        // Bounded exponential backoff: 1s, 2s, 4s.
        return TimeSpan.FromSeconds(Math.Pow(2, attempt));
    }

    private static DateTimeOffset? TryParseResetAt(HttpResponseMessage response)
    {
        if (response.Headers.TryGetValues("x-ratelimit-reset", out var values) &&
            long.TryParse(values.FirstOrDefault(), out var epochSeconds))
        {
            return DateTimeOffset.FromUnixTimeSeconds(epochSeconds);
        }

        return null;
    }

    private static string EnsureQuoted(string etag) =>
        etag.StartsWith('"') || etag.StartsWith("W/") ? etag : $"\"{etag}\"";
}
