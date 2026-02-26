using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net;

namespace DetectiveAILauncher.Services;

public static class DownloadHelper
{
    private static readonly HttpClient HttpClient = new()
    {
        Timeout = TimeSpan.FromMinutes(10),
        DefaultRequestHeaders = { { "User-Agent", "DetectiveAILauncher/1.0" } }
    };

    public static async Task<string> DownloadFileAsync(string url, string destinationDir, string? fileName = null, IProgress<(long received, long? total)>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(destinationDir);
        var file = Path.Combine(destinationDir, fileName ?? Path.GetFileName(new Uri(url).LocalPath));

        using var response = await HttpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var fs = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);
        var buffer = new byte[81920];
        long received = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await fs.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            received += read;
            progress?.Report((received, total));
        }

        return file;
    }

    public static async Task ExtractZipAsync(string zipPath, string extractDir, CancellationToken ct = default)
    {
        Directory.CreateDirectory(extractDir);
        await Task.Run(() =>
        {
            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
        }, ct).ConfigureAwait(false);
    }
}
