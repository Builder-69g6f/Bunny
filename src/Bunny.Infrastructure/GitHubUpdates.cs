using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Bunny.Infrastructure;
public sealed record AvailableUpdate(Version Version, Uri Download, long Size, string Sha256);
public sealed class GitHubUpdates(HttpClient http, string statePath)
{
    public const string Repository = "Builder-69g6f/Bunny";
    public static bool IsReleaseUri(Uri uri) => uri.Scheme == "https" && uri.Host == "github.com" && uri.Port == 443 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 &&
        uri.AbsolutePath.StartsWith($"/{Repository}/releases/download/", StringComparison.Ordinal);
    public static AvailableUpdate? Parse(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json); var root = doc.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean()) return null;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Regex.IsMatch(tag, @"^v?\d+\.\d+\.\d+$") || !Version.TryParse(tag.TrimStart('v'), out var version) || version <= new Version(current.Major, current.Minor, Math.Max(current.Build, 0))) return null;
        var assetName = $"Bunny-Setup-{version.ToString(3)}-win-x64.exe";
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != assetName || asset.GetProperty("state").GetString() != "uploaded") continue;
            var url = new Uri(asset.GetProperty("browser_download_url").GetString()!);
            var size = asset.GetProperty("size").GetInt64();
            var digest = asset.TryGetProperty("digest", out var found) ? found.GetString() ?? "" : "";
            if (!IsReleaseUri(url) || !url.AbsolutePath.EndsWith("/" + assetName, StringComparison.Ordinal) || size < 1 || size > 250_000_000 ||
                !Regex.IsMatch(digest, @"^sha256:[a-fA-F0-9]{64}$")) throw new InvalidDataException("The release does not contain a valid installer digest, size and origin.");
            return new(version, url, size, digest[7..]);
        }
        return null;
    }
    public bool IsDue(DateTimeOffset now)
    {
        try { return !DateTimeOffset.TryParse(File.ReadAllText(statePath), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var previous) || now - previous >= TimeSpan.FromDays(1); }
        catch (IOException) { return true; }
    }
    public AvailableUpdate? Cached(Version current)
    {
        try
        {
            var path = statePath + ".release.json";
            if (!File.Exists(path) || new FileInfo(path).Length > 2_000_000) return null;
            return Parse(File.ReadAllText(path), current);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException or UriFormatException) { return null; }
    }
    public async Task<AvailableUpdate?> CheckAsync(Version current, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(statePath)!); File.WriteAllText(statePath, DateTimeOffset.UtcNow.ToString("O"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.UserAgent.ParseAdd("Bunny/1.0.0"); request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        AvailableUpdate? result;
        if (response.StatusCode == HttpStatusCode.NotFound) { result = null; if (File.Exists(statePath + ".release.json")) File.Delete(statePath + ".release.json"); }
        else
        {
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > 2_000_000) throw new InvalidDataException("Update metadata is too large.");
            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var memory = new MemoryStream(); var buffer = new byte[8192]; int count;
            while ((count = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
            { if (memory.Length + count > 2_000_000) throw new InvalidDataException("Update metadata is too large."); await memory.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false); }
            var json = System.Text.Encoding.UTF8.GetString(memory.ToArray());
            result = Parse(json, current);
            File.WriteAllText(statePath + ".release.json", json);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(statePath)!); File.WriteAllText(statePath, DateTimeOffset.UtcNow.ToString("O"));
        return result;
    }
    public async Task<string> DownloadAsync(AvailableUpdate update, string directory, IProgress<double>? progress, CancellationToken token)
    {
        if (!IsReleaseUri(update.Download)) throw new InvalidDataException("Invalid update origin.");
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, $"Bunny-Setup-{update.Version.ToString(3)}-{Guid.NewGuid():N}.exe");
        var partial = destination + ".partial";
        try
        {
            var uri = update.Download; HttpResponseMessage? response = null;
            try
            {
                for (var hop = 0; hop < 5; hop++)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, uri); request.Headers.UserAgent.ParseAdd("Bunny/1.0.0");
                    response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                    if ((int)response.StatusCode is >= 300 and < 400)
                    {
                        var location = response.Headers.Location ?? throw new InvalidDataException("Missing update redirect.");
                        uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
                        if (uri.Scheme != "https" || uri.Port != 443 || uri.UserInfo.Length != 0 || !(IsReleaseUri(uri) || uri.Host == "release-assets.githubusercontent.com" || uri.Host == "objects.githubusercontent.com"))
                            throw new InvalidDataException("Untrusted update redirect.");
                        response.Dispose(); response = null; continue;
                    }
                    break;
                }
                if (response is null) throw new IOException("Too many update redirects.");
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is { } length && length != update.Size) throw new InvalidDataException("Update size mismatch.");
                await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[65536]; long total = 0; int read;
                    while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
                    { total += read; if (total > update.Size) throw new InvalidDataException("Update exceeds expected size."); await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false); progress?.Report(total * 100d / update.Size); }
                    if (total != update.Size) throw new InvalidDataException("Incomplete update download.");
                }
                await using var file = File.OpenRead(partial);
                var digest = Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false));
                if (!digest.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Installer integrity check failed.");
            }
            finally { response?.Dispose(); }
            token.ThrowIfCancellationRequested(); File.Move(partial, destination); return destination;
        }
        catch { if (File.Exists(partial)) File.Delete(partial); throw; }
    }
}
