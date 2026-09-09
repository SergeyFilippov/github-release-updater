using System.Net;
using System.Text;
using Ghru.Core.Downloads;
using Xunit;

namespace Ghru.Core.Tests.Downloads;

public class AssetDownloaderTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly byte[] _content;
        public int CallCount { get; private set; }

        public StubHandler(string content) => _content = Encoding.UTF8.GetBytes(content);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            CallCount++;
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(_content),
            };
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task DownloadAsync_WritesFileAndCleansUpTempFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var handler = new StubHandler("payload-bytes");
            using var httpClient = new HttpClient(handler);
            var downloader = new AssetDownloader(httpClient);
            var destination = Path.Combine(tempDir, "asset.bin");

            var result = await downloader.DownloadAsync(
                "https://example.test/asset.bin", destination, progress: null, CancellationToken.None);

            Assert.Equal(destination, result);
            Assert.Equal("payload-bytes", await File.ReadAllTextAsync(destination));
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadAsync_DestinationAlreadyExists_SkipsNetworkCall()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var destination = Path.Combine(tempDir, "asset.bin");
            await File.WriteAllTextAsync(destination, "already-here");

            var handler = new StubHandler("should-not-be-fetched");
            using var httpClient = new HttpClient(handler);
            var downloader = new AssetDownloader(httpClient);

            var result = await downloader.DownloadAsync(
                "https://example.test/asset.bin", destination, progress: null, CancellationToken.None);

            Assert.Equal(destination, result);
            Assert.Equal("already-here", await File.ReadAllTextAsync(destination));
            Assert.Equal(0, handler.CallCount);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private sealed class SynchronousProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;
        public SynchronousProgress(Action<T> handler) => _handler = handler;
        public void Report(T value) => _handler(value);
    }

    [Fact]
    public async Task DownloadAsync_ReportsProgress()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ghru-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var handler = new StubHandler(new string('x', 200_000));
            using var httpClient = new HttpClient(handler);
            var downloader = new AssetDownloader(httpClient);
            var destination = Path.Combine(tempDir, "asset.bin");
            var reported = new List<long>();
            // Use a synchronous IProgress<T> instead of System.Progress<T>: the latter posts
            // callbacks to the captured SynchronizationContext (typically the thread pool under
            // xunit), which is fire-and-forget and can be delayed or reordered under load,
            // making assertions on the final reported value flaky.
            var progress = new SynchronousProgress<long>(reported.Add);

            await downloader.DownloadAsync("https://example.test/asset.bin", destination, progress, CancellationToken.None);

            Assert.NotEmpty(reported);
            Assert.Equal(200_000, reported[^1]);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
