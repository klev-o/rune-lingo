using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RuneLingo.Companion;

internal sealed record ReleasePackage(string Tag, Uri Url, long Size, string Digest)
{
    public static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(10) })
        { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("RuneLingo");
        return client;
    }

    public static bool IsRepository(string? value) => value is not null &&
        Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_.-]+\z") &&
        !value.EndsWith("/.") && !value.EndsWith("/..");

    public static async Task<ReleasePackage?> LatestAsync(HttpClient client, string repository, string filename,
        CancellationToken cancellationToken)
    {
        if (!IsRepository(repository)) throw new ArgumentException("Invalid GitHub repository.", nameof(repository));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repository}/releases/latest");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.SendAsync(request, timeout.Token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<Release>(cancellationToken: timeout.Token)
            ?? throw new InvalidDataException("Missing release data.");
        if (release.Draft || release.Prerelease) return null;
        var asset = release.Assets?.FirstOrDefault(candidate => candidate.Name == filename);
        if (asset is null) return null;
        if (asset.Digest is not { Length: 71 } digest || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !digest.AsSpan(7).ToString().All(Uri.IsHexDigit) || asset.Size <= 0 ||
            !Uri.TryCreate(asset.Url, UriKind.Absolute, out var url) || url.Scheme != "https" ||
            !url.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || !url.IsDefaultPort ||
            url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0 ||
            !Uri.UnescapeDataString(url.AbsolutePath).Equals($"/{repository}/releases/download/{release.Tag}/{filename}",
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Missing or invalid release asset verification data.");
        return new ReleasePackage(release.Tag, url, asset.Size, digest[7..]);
    }

    public async Task<string> DownloadAsync(HttpClient client, string name, IProgress<int> progress,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "RuneLingo");
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, name);
        var staging = destination + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using var response = await client.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is { } length && length != Size)
                throw new InvalidDataException("Unexpected release file size.");
            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                var buffer = new byte[65536];
                var lastPercent = -1;
                long received = 0;
                while (true)
                {
                    using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    readTimeout.CancelAfter(TimeSpan.FromSeconds(45));
                    var read = await input.ReadAsync(buffer, readTimeout.Token);
                    if (read == 0) break;
                    received += read;
                    if (received > Size) throw new InvalidDataException("Unexpected release file size.");
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    var percent = (int)(100.0 * received / Size);
                    if (percent == lastPercent) continue;
                    progress.Report(percent);
                    lastPercent = percent;
                }
                if (received != Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(Digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Release file SHA-256 verification failed.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(staging, destination, overwrite: true);
            return destination;
        }
        finally
        {
            try { File.Delete(staging); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    public string SizeText => (Size / (1024d * 1024)).ToString("N0", CultureInfo.CurrentCulture);

    private sealed record Release([property: JsonPropertyName("tag_name")] string Tag, bool Draft, bool Prerelease, Asset[]? Assets);
    private sealed record Asset(string Name, long Size, string? Digest,
        [property: JsonPropertyName("browser_download_url")] string Url);
}
