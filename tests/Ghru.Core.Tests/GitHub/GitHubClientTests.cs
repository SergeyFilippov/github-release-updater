using System.Net;
using System.Text;
using Ghru.Core.GitHub;
using Xunit;

namespace Ghru.Core.Tests.GitHub;

public class GitHubClientTests
{
    private const string ReleaseJson = """
        {"tag_name":"v1.0.0","name":"1.0.0","draft":false,"prerelease":false,
         "published_at":"2026-01-01T00:00:00Z","html_url":"https://github.com/o/r/releases/tag/v1.0.0",
         "assets":[{"name":"tool-windows-amd64.msi","browser_download_url":"https://example.test/tool.msi","size":100}]}
        """;

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string body, string? etag = null)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (etag is not null)
        {
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue($"\"{etag}\"");
        }

        return response;
    }

    [Fact]
    public async Task GetReleasesAsync_StableOnly_UsesLatestEndpointAndReturnsSingleRelease()
    {
        var handler = new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.OK, ReleaseJson, "abc"));
        using var httpClient = new HttpClient(handler);
        var client = new GitHubClient(httpClient, new InMemoryETagCache());

        var releases = await client.GetReleasesAsync("o/r", stableOnly: true, CancellationToken.None);

        Assert.Single(releases);
        Assert.Equal("v1.0.0", releases[0].TagName);
        Assert.Contains("/releases/latest", handler.Requests[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task GetReleasesAsync_NotFound_ReturnsEmptyList()
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(handler);
        var client = new GitHubClient(httpClient, new InMemoryETagCache());

        var releases = await client.GetReleasesAsync("o/r", stableOnly: true, CancellationToken.None);

        Assert.Empty(releases);
    }

    [Fact]
    public async Task GetReleasesAsync_SecondCallWithMatchingEtag_SendsIfNoneMatchAndUsesCachedBodyOn304()
    {
        var callCount = 0;
        var handler = new StubHttpMessageHandler(request =>
        {
            callCount++;
            if (callCount == 1)
            {
                return JsonResponse(HttpStatusCode.OK, ReleaseJson, "abc123");
            }

            Assert.NotNull(request.Headers.IfNoneMatch);
            Assert.Contains(request.Headers.IfNoneMatch, t => t.Tag == "\"abc123\"");
            return new HttpResponseMessage(HttpStatusCode.NotModified);
        });
        using var httpClient = new HttpClient(handler);
        var cache = new InMemoryETagCache();
        var client = new GitHubClient(httpClient, cache);

        var first = await client.GetReleasesAsync("o/r", stableOnly: true, CancellationToken.None);
        var second = await client.GetReleasesAsync("o/r", stableOnly: true, CancellationToken.None);

        Assert.Equal(2, callCount);
        Assert.Equal(first[0].TagName, second[0].TagName);
    }

    [Fact]
    public async Task GetReleasesAsync_Authenticated_SendsBearerToken()
    {
        var handler = new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.OK, ReleaseJson));
        using var httpClient = new HttpClient(handler);
        var client = new GitHubClient(httpClient, new InMemoryETagCache(), token: "my-token");

        await client.GetReleasesAsync("o/r", stableOnly: true, CancellationToken.None);

        Assert.Equal("Bearer", handler.Requests[0].Headers.Authorization!.Scheme);
        Assert.Equal("my-token", handler.Requests[0].Headers.Authorization!.Parameter);
    }

    [Fact]
    public async Task GetReleasesAsync_RateLimitedBeyondRetries_ThrowsGitHubRateLimitException()
    {
        var response = new Func<HttpRequestMessage, HttpResponseMessage>(_ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.Forbidden);
            r.Headers.TryAddWithoutValidation("x-ratelimit-remaining", "0");
            r.Headers.TryAddWithoutValidation("retry-after", "0");
            return r;
        });
        var handler = new StubHttpMessageHandler(response);
        using var httpClient = new HttpClient(handler);
        var client = new GitHubClient(httpClient, new InMemoryETagCache());

        await Assert.ThrowsAsync<GitHubRateLimitException>(
            () => client.GetReleasesAsync("o/r", stableOnly: true, CancellationToken.None));

        // Initial attempt + MaxRetries(3) retries = 4 total requests.
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public async Task GetReleasesAsync_OtherError_ThrowsGitHubApiException()
    {
        var handler = new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("boom"),
            });
        using var httpClient = new HttpClient(handler);
        var client = new GitHubClient(httpClient, new InMemoryETagCache());

        var ex = await Assert.ThrowsAsync<GitHubApiException>(
            () => client.GetReleasesAsync("o/r", stableOnly: true, CancellationToken.None));

        Assert.Equal(500, ex.StatusCode);
    }

    [Fact]
    public async Task GetReleasesAsync_NonStable_ExcludesDrafts()
    {
        const string listJson = """
            [
              {"tag_name":"v2.0.0","draft":true,"prerelease":false,"assets":[]},
              {"tag_name":"v1.0.0","draft":false,"prerelease":false,"assets":[]}
            ]
            """;
        var handler = new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.OK, listJson));
        using var httpClient = new HttpClient(handler);
        var client = new GitHubClient(httpClient, new InMemoryETagCache());

        var releases = await client.GetReleasesAsync("o/r", stableOnly: false, CancellationToken.None);

        Assert.Single(releases);
        Assert.Equal("v1.0.0", releases[0].TagName);
    }
}
