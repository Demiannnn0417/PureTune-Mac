using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CloudLitePlayer.Services;

public sealed record MacUpdateAsset(string Name, string DownloadUrl, long Size, string? Digest);

public sealed record MacUpdateInfo(Version Version, string Tag, string Title, string Notes, string ReleasePageUrl, MacUpdateAsset? Asset);

public readonly record struct MacDownloadProgress(long BytesReceived, long TotalBytes, double BytesPerSecond)
{
    public double Percent => TotalBytes > 0 ? Math.Clamp((double)BytesReceived / TotalBytes, 0, 1) : 0;
}

/// <summary>
/// GitHub Releases based updater for the macOS app. Checks the latest release, picks the asset matching
/// the running CPU architecture (arm64 / x64), downloads with progress and verifies GitHub's sha256 digest.
/// </summary>
public sealed class MacUpdateService : IDisposable
{
    public const string RepoOwner = "Demiannnn0417";
    public const string RepoName = "puretune";

    private readonly HttpClient _http;

    public static string CurrentArchitecture =>
        RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    public MacUpdateService(HttpMessageHandler? handler = null)
    {
        handler ??= new SocketsHttpHandler
        {
            UseProxy = true,
            ConnectTimeout = TimeSpan.FromSeconds(8),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        // Per-request timeouts are applied below; the client-wide timeout is disabled so a large DMG
        // download is not aborted after 20 seconds on slower connections.
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "PureTune-macOS-Updater");
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        _http.DefaultRequestHeaders.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
    }

    /// <summary>Extracts the first semantic version (major.minor[.patch]) from tags like "v1.3.0-macOS".</summary>
    public static Version ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new Version(0, 0, 0);
        var match = Regex.Match(text, @"(\d+)\.(\d+)(?:\.(\d+))?");
        if (!match.Success) return new Version(0, 0, 0);
        int major = int.Parse(match.Groups[1].Value);
        int minor = int.Parse(match.Groups[2].Value);
        int patch = match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 0;
        return new Version(major, minor, patch);
    }

    /// <summary>Selects the best macOS disk image (preferred) or zip for the requested CPU architecture.</summary>
    public static MacUpdateAsset? SelectAsset(IEnumerable<MacUpdateAsset> assets, string architecture)
    {
        string arch = architecture.ToLowerInvariant().Contains("arm") ? "arm64" : "x64";
        MacUpdateAsset? best = null;
        int bestScore = 0;
        foreach (var asset in assets)
        {
            string name = asset.Name.ToLowerInvariant();
            bool isDmg = name.EndsWith(".dmg", StringComparison.Ordinal);
            bool isZip = name.EndsWith(".zip", StringComparison.Ordinal);
            if (!isDmg && !isZip) continue;
            if (name.Contains("sha256") || name.EndsWith(".sig", StringComparison.Ordinal)) continue;

            int score = 0;
            bool mentionsMac = name.Contains("macos") || name.Contains("mac-") || name.Contains("darwin") || name.Contains("osx");
            bool arm = name.Contains("arm64") || name.Contains("aarch64");
            bool x64 = name.Contains("x64") || name.Contains("x86_64") || name.Contains("intel");
            bool universal = name.Contains("universal");
            if (mentionsMac) score += 12;
            if (arch == "arm64")
            {
                if (arm) score += 40;
                else if (universal) score += 36;
                else if (x64) score -= 60;
            }
            else
            {
                if (x64) score += 40;
                else if (universal) score += 36;
                else if (arm) score -= 60;
            }
            if (isDmg) score += 25;
            if (isZip) score += 8;
            if (score > bestScore)
            {
                bestScore = score;
                best = asset;
            }
        }
        return bestScore > 0 ? best : null;
    }

    /// <summary>Returns the latest GitHub release decorated with the best matching macOS asset, or null when no release exists yet.</summary>
    public async Task<MacUpdateInfo?> GetLatestReleaseAsync(string architecture, CancellationToken ct = default)
    {
        string url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
        try
        {
            using var response = await SendWithTimeoutAsync(token => _http.GetAsync(url, token), ct, TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return await TryGetLatestReleaseViaHtmlAsync(architecture, ct).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                // Anonymous API rate limit: use the HTML fallback. A null fallback here means there is
                // no published release yet (the redirect lands on /releases), not a fatal update error.
                return await TryGetLatestReleaseViaHtmlAsync(architecture, ct).ConfigureAwait(false);
            }
            if (!response.IsSuccessStatusCode)
            {
                var fallbackOnError = await TryGetLatestReleaseViaHtmlAsync(architecture, ct).ConfigureAwait(false);
                if (fallbackOnError != null) return fallbackOnError;
                throw new HttpRequestException($"GitHub Releases 返回 {(int)response.StatusCode}", null, response.StatusCode);
            }
            return await ParseApiReleaseAsync(response, architecture, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or TaskCanceledException)
        {
            var fallback = await TryGetLatestReleaseViaHtmlAsync(architecture, ct).ConfigureAwait(false);
            if (fallback != null) return fallback;
            if (ex is HttpRequestException) throw;
            throw new HttpRequestException($"检查更新失败：{ex.Message}", ex);
        }
    }

    private static async Task<HttpResponseMessage> SendWithTimeoutAsync(Func<CancellationToken, Task<HttpResponseMessage>> send, CancellationToken ct, TimeSpan timeout)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try { return await send(cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("更新服务器响应超时");
        }
    }

    private async Task<MacUpdateInfo?> ParseApiReleaseAsync(HttpResponseMessage response, string architecture, CancellationToken ct)
    {
        string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string tag = ReadString(root, "tag_name");
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var version = ParseVersion(tag);
        if (version == new Version(0, 0, 0)) return null;

        var assets = new List<MacUpdateAsset>();
        if (root.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in arr.EnumerateArray())
            {
                string name = ReadString(a, "name");
                string download = ReadString(a, "browser_download_url");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(download)) continue;
                long size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out long sz) ? sz : 0;
                string? digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                assets.Add(new MacUpdateAsset(name, download, size, digest));
            }
        }

        string title = ReadString(root, "name");
        if (string.IsNullOrWhiteSpace(title)) title = tag;
        return new MacUpdateInfo(
            version, tag, title, ReadString(root, "body"),
            ReadString(root, "html_url"),
            SelectAsset(assets, architecture));
    }

    /// <summary>
    /// Fallback for unauthenticated GitHub API rate limits (HTTP 403/429): resolve the latest release tag
    /// via the github.com redirect and parse the expanded_assets HTML fragment instead of the REST API.
    /// </summary>
    private async Task<MacUpdateInfo?> TryGetLatestReleaseViaHtmlAsync(string architecture, CancellationToken ct)
    {
        try
        {
            const string browserUa = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36";
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://github.com/{RepoOwner}/{RepoName}/releases/latest");
            req.Headers.TryAddWithoutValidation("User-Agent", browserUa);
            req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");
            using var resp = await SendWithTimeoutAsync(token => _http.SendAsync(req, token), ct, TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            string path = resp.RequestMessage?.RequestUri?.AbsolutePath ?? string.Empty;
            const string marker = "/releases/tag/";
            int idx = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;
            string tag = Uri.UnescapeDataString(path[(idx + marker.Length)..].Split('?', '#')[0].TrimEnd('/'));
            if (string.IsNullOrWhiteSpace(tag)) return null;
            var version = ParseVersion(tag);
            if (version == new Version(0, 0, 0)) return null;

            var assets = new List<MacUpdateAsset>();
            string assetsUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases/expanded_assets/{Uri.EscapeDataString(tag)}";
            using (var assetsReq = new HttpRequestMessage(HttpMethod.Get, assetsUrl))
            {
                assetsReq.Headers.TryAddWithoutValidation("User-Agent", browserUa);
                assetsReq.Headers.TryAddWithoutValidation("Accept", "text/html");
                using var assetsResp = await SendWithTimeoutAsync(token => _http.SendAsync(assetsReq, token), ct, TimeSpan.FromSeconds(15)).ConfigureAwait(false);
                if (assetsResp.IsSuccessStatusCode)
                {
                    string html = await assetsResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    foreach (Match match in Regex.Matches(html, "href=\"([^\"]*/releases/download/[^\"]+)\"", RegexOptions.IgnoreCase))
                    {
                        string href = WebUtility.HtmlDecode(match.Groups[1].Value);
                        string name = Uri.UnescapeDataString(href[(href.LastIndexOf('/') + 1)..]);
                        if (string.IsNullOrWhiteSpace(name) || assets.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))) continue;
                        string downloadUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? href : "https://github.com" + (href.StartsWith('/') ? href : "/" + href);
                        assets.Add(new MacUpdateAsset(name, downloadUrl, 0, null));
                    }
                }
            }
            string pageUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/{Uri.EscapeDataString(tag)}";
            return new MacUpdateInfo(version, tag, tag, string.Empty, pageUrl, SelectAsset(assets, architecture));
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }

    /// <summary>Returns download URL candidates: China-friendly GitHub mirrors first, official GitHub last.</summary>
    public static IReadOnlyList<string> GetDownloadCandidates(string downloadUrl)
    {
        var list = new List<string>(4);
        if (downloadUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var prefix in new[] { "https://gh-proxy.com/", "https://ghfast.top/", "https://ghproxy.net/" })
                list.Add(prefix + downloadUrl);
        }
        list.Add(downloadUrl);
        return list;
    }

    /// <summary>Downloads an asset to destinationPath with progress reporting, mirror fallback and optional sha256 verification.</summary>
    public async Task DownloadAsync(MacUpdateAsset asset, string destinationPath, IProgress<MacDownloadProgress>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destinationPath))!);
        string tempPath = destinationPath + ".part";
        Exception? lastError = null;

        foreach (var candidateUrl in GetDownloadCandidates(asset.DownloadUrl))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                using var request = new HttpRequestMessage(HttpMethod.Get, candidateUrl);
                request.Headers.TryAddWithoutValidation("Accept", "application/octet-stream");
                request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 Chrome/126 Safari/537.36");
                using var response = await SendWithTimeoutAsync(token => _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token), ct, TimeSpan.FromSeconds(15)).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                long total = asset.Size > 0 ? asset.Size : (response.Content.Headers.ContentLength ?? 0);
                await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                await using (var target = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
                {
                    byte[] buffer = new byte[65536];
                    long received = 0;
                    var started = System.Diagnostics.Stopwatch.StartNew();
                    var lastReport = TimeSpan.Zero;
                    while (true)
                    {
                        // Abort a stalled mirror after 20 seconds without receiving any bytes and try the next source.
                        using var stallCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        stallCts.CancelAfter(TimeSpan.FromSeconds(20));
                        int read;
                        try { read = await source.ReadAsync(buffer, stallCts.Token).ConfigureAwait(false); }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                        {
                            throw new TimeoutException("更新包下载停滞（20 秒无数据）");
                        }
                        if (read <= 0) break;
                        await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                        received += read;
                        var elapsed = started.Elapsed;
                        if (elapsed - lastReport >= TimeSpan.FromMilliseconds(120))
                        {
                            lastReport = elapsed;
                            double speed = elapsed.TotalSeconds > 0.05 ? received / elapsed.TotalSeconds : 0;
                            progress?.Report(new MacDownloadProgress(received, total, speed));
                        }
                    }
                    progress?.Report(new MacDownloadProgress(received, total, started.Elapsed.TotalSeconds > 0.05 ? received / started.Elapsed.TotalSeconds : 0));
                }

                string? expected = null;
                if (!string.IsNullOrWhiteSpace(asset.Digest) && asset.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    expected = asset.Digest["sha256:".Length..].Trim().ToLowerInvariant();
                else
                    // Rate-limited HTML discovery cannot read the API digest field; the release companion
                    // "<asset>.sha256" file provides the same integrity check.
                    expected = await TryFetchCompanionSha256Async(asset.DownloadUrl, ct).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(expected))
                {
                    string actual = await ComputeSha256HexAsync(tempPath, ct).ConfigureAwait(false);
                    if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(tempPath); } catch { }
                        lastError = new InvalidDataException($"更新包 SHA-256 校验失败（来源：{new Uri(candidateUrl).Host}）");
                        continue;
                    }
                }
                File.Move(tempPath, destinationPath, overwrite: true);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TimeoutException or TaskCanceledException or System.Net.Sockets.SocketException)
            {
                lastError = ex;
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
        }

        if (lastError is InvalidDataException invalid) throw invalid;
        throw new HttpRequestException($"更新包下载失败（已尝试加速镜像与 GitHub 官方）：{lastError?.Message}", lastError);
    }

    private async Task<string?> TryFetchCompanionSha256Async(string assetUrl, CancellationToken ct)
    {
        foreach (var candidate in GetDownloadCandidates(assetUrl + ".sha256"))
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, candidate);
                req.Headers.TryAddWithoutValidation("Accept", "text/plain, */*");
                req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 Chrome/126 Safari/537.36");
                using var resp = await SendWithTimeoutAsync(token => _http.SendAsync(req, token), ct, TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) continue;
                string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var match = Regex.Match(text, @"\b[0-9a-fA-F]{64}\b");
                if (match.Success) return match.Value.ToLowerInvariant();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or TimeoutException or TaskCanceledException or IOException) { }
        }
        return null;
    }

    public static async Task<string> ComputeSha256HexAsync(string path, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(path);
        byte[] hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    public void Dispose() => _http.Dispose();
}
