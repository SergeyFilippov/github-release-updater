namespace Ghru.Core.Downloads;

public interface IAssetDownloader
{
    /// <summary>
    /// Downloads <paramref name="url"/> to <paramref name="destinationPath"/> via a temp file
    /// in the same directory, renamed into place only on success. If a file already exists at
    /// the destination it is returned as-is without re-downloading (cache hit).
    /// </summary>
    Task<string> DownloadAsync(
        string url, string destinationPath, IProgress<long>? progress, CancellationToken cancellationToken);
}

public sealed class AssetDownloader : IAssetDownloader
{
    private readonly HttpClient _httpClient;

    public AssetDownloader(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string> DownloadAsync(
        string url, string destinationPath, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        if (File.Exists(destinationPath))
        {
            return destinationPath;
        }

        var dir = Path.GetDirectoryName(destinationPath)!;
        Directory.CreateDirectory(dir);

        var tempPath = Path.Combine(dir, $".{Path.GetFileName(destinationPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using var response = await _httpClient
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var destination = File.Create(tempPath))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;
                while ((bytesRead = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
                    totalRead += bytesRead;
                    progress?.Report(totalRead);
                }
            }

            File.Move(tempPath, destinationPath, overwrite: false);
            return destinationPath;
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            File.Delete(tempPath);
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }
}
