using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Media.Imaging;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;

namespace PureTune.Mac.Services;

/// <summary>
/// Download + disk/memory cache for album artwork, using Avalonia bitmaps instead of WPF BitmapImage.
/// Also extracts a cover-derived ambient palette for the Dynamic theme, lyrics backdrop and accent glow.
/// </summary>
public sealed class CoverService : IDisposable
{
    public static CoverService Shared { get; } = new();

    private readonly HttpClient _http;
    private readonly HttpClient _directHttp;
    private readonly ConcurrentDictionary<string, Bitmap> _cache = new();
    private readonly ConcurrentDictionary<string, Lazy<Task<Bitmap?>>> _inFlight = new();
    private int _adding;

    private CoverService()
    {
        AppPaths.EnsureDirectories();
        var proxy = new SocketsHttpHandler
        {
            UseProxy = true,
            ConnectTimeout = TimeSpan.FromSeconds(4),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            MaxConnectionsPerServer = 8
        };
        _http = new HttpClient(proxy) { Timeout = TimeSpan.FromSeconds(7) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 Chrome/126 Safari/537.36");

        var direct = new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(4),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            MaxConnectionsPerServer = 8
        };
        _directHttp = new HttpClient(direct) { Timeout = TimeSpan.FromSeconds(7) };
        _directHttp.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0");
    }

    public async Task<Bitmap?> GetAsync(string? url, int decodeSize = 300, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        decodeSize = Math.Clamp(decodeSize, 64, 1024);
        string sizedUrl = AppendResizeParam(url, decodeSize);
        string key = $"{sizedUrl}#{decodeSize}";
        if (_cache.TryGetValue(key, out var cached)) return cached;

        var lazy = _inFlight.GetOrAdd(key, _ => new Lazy<Task<Bitmap?>>(() => LoadAsync(key, sizedUrl)));
        try
        {
            var bmp = await lazy.Value.WaitAsync(ct).ConfigureAwait(false);
            if (bmp != null && _cache.TryAdd(key, bmp) && Interlocked.Increment(ref _adding) > 520)
            {
                Interlocked.Exchange(ref _adding, 0);
                TrimCache();
            }
            return bmp;
        }
        catch (OperationCanceledException) { return null; }
        catch { return null; }
        finally { _inFlight.TryRemove(key, out _); }
    }

    private void TrimCache()
    {
        // Keep the most recently inserted half; cover thumbnails are cheap to re-download from memory/disk.
        int drop = _cache.Count / 2;
        foreach (var key in _cache.Keys.Take(drop).ToArray())
            _cache.TryRemove(key, out _);
    }

    private async Task<Bitmap?> LoadAsync(string cacheKey, string sizedUrl)
    {
        try
        {
            if (sizedUrl.StartsWith(EmbeddedCoverStore.Prefix, StringComparison.Ordinal))
            {
                string? path = EmbeddedCoverStore.ResolveEmbeddedCoverPath(sizedUrl);
                return path != null ? await DecodeFileAsync(path).ConfigureAwait(false) : null;
            }

            string diskFile = Path.Combine(AppPaths.CoversDirectory, $"{EmbeddedCoverStore.HashKey(cacheKey)}.img");
            if (File.Exists(diskFile))
            {
                var local = await DecodeFileAsync(diskFile).ConfigureAwait(false);
                if (local != null) return local;
            }

            byte[]? bytes = await DownloadWithRetryAsync(sizedUrl).ConfigureAwait(false);
            if (bytes == null || bytes.Length == 0) return null;
            try { await File.WriteAllBytesAsync(diskFile, bytes).ConfigureAwait(false); } catch { }
            return await Task.Run(() =>
            {
                try
                {
                    using var ms = new MemoryStream(bytes);
                    return new Bitmap(ms);
                }
                catch { return null; }
            }).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<Bitmap?> DecodeFileAsync(string path)
    {
        return await Task.Run(() =>
        {
            try
            {
                using var fs = File.OpenRead(path);
                return new Bitmap(fs);
            }
            catch { return null; }
        }).ConfigureAwait(false);
    }

    private async Task<byte[]?> DownloadWithRetryAsync(string sizedUrl)
    {
        var candidates = BuildCdnCandidates(sizedUrl);
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var data = await _http.GetByteArrayAsync(candidates[0], cts.Token).ConfigureAwait(false);
            if (data.Length > 0) return data;
        }
        catch { }

        foreach (var url in candidates)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var data = await _directHttp.GetByteArrayAsync(url, cts.Token).ConfigureAwait(false);
                if (data.Length > 0) return data;
            }
            catch { }
        }

        for (int i = 1; i < candidates.Count; i++)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var data = await _http.GetByteArrayAsync(candidates[i], cts.Token).ConfigureAwait(false);
                if (data.Length > 0) return data;
            }
            catch { }
        }
        return null;
    }

    private static List<string> BuildCdnCandidates(string url)
    {
        var list = new List<string> { url };
        if (url.Contains(".music.126.net", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            foreach (var host in new[] { "p1.music.126.net", "p2.music.126.net" })
            {
                string alt = new UriBuilder(uri) { Host = host }.Uri.ToString();
                if (!list.Contains(alt, StringComparer.OrdinalIgnoreCase)) list.Add(alt);
            }
        }
        return list;
    }

    private static string AppendResizeParam(string url, int size)
    {
        if (url.StartsWith(EmbeddedCoverStore.Prefix, StringComparison.Ordinal)) return url;
        if (url.Contains("music.126.net", StringComparison.OrdinalIgnoreCase))
        {
            int idx = url.IndexOf("?param=", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) url = url[..idx];
            return $"{url}{(url.Contains('?') ? "&" : "?")}param={size}y{size}";
        }
        if (url.Contains("y.gtimg.cn", StringComparison.OrdinalIgnoreCase))
        {
            if (size >= 500 && url.Contains("R300x300M000", StringComparison.OrdinalIgnoreCase))
                return url.Replace("R300x300M000", "R800x800M000", StringComparison.OrdinalIgnoreCase);
            if (size >= 500 && url.Contains("R500x500M000", StringComparison.OrdinalIgnoreCase))
                return url.Replace("R500x500M000", "R800x800M000", StringComparison.OrdinalIgnoreCase);
        }
        return url;
    }

    /// <summary>Returns the already-cached artwork file path for a cover URL, if present.</summary>
    public string? ExistingArtworkPath(string? url, int decodeSize)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        decodeSize = Math.Clamp(decodeSize, 64, 1024);
        if (url.StartsWith(EmbeddedCoverStore.Prefix, StringComparison.Ordinal))
            return EmbeddedCoverStore.ResolveEmbeddedCoverPath(url);
        string sizedUrl = AppendResizeParam(url, decodeSize);
        string key = $"{sizedUrl}#{decodeSize}";
        string diskFile = Path.Combine(AppPaths.CoversDirectory, $"{EmbeddedCoverStore.HashKey(key)}.img");
        return File.Exists(diskFile) ? diskFile : null;
    }

    public (long TotalBytes, int FileCount) GetDiskStats()
    {
        try
        {
            var files = new DirectoryInfo(AppPaths.CoversDirectory).GetFiles("*.img");
            return (files.Sum(f => f.Length), files.Length);
        }
        catch { return (0, 0); }
    }

    public int ClearDiskCache()
    {
        _cache.Clear();
        int removed = 0;
        try
        {
            foreach (var f in new DirectoryInfo(AppPaths.CoversDirectory).GetFiles("*.img"))
            {
                try { f.Delete(); removed++; } catch { }
            }
        }
        catch { }
        return removed;
    }

    // -----------------------------------------------------------------
    // Ambient palette extraction (ported from the WPF ColorExtractor)
    // -----------------------------------------------------------------
    public static unsafe AmbientPalette ExtractPalette(Bitmap? bitmap)
    {
        if (bitmap == null) return new AmbientPalette();
        try
        {
            int w = bitmap.PixelSize.Width, h = bitmap.PixelSize.Height;
            if (w <= 0 || h <= 0) return new AmbientPalette();
            int stride = w * 4;
            int size = stride * h;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                bitmap.CopyPixels(new PixelRect(0, 0, w, h), buffer, size, stride);
                byte* p = (byte*)buffer;
                var buckets = new (double r, double g, double b, double w)[12];
                double totalR = 0, totalG = 0, totalB = 0, totalCount = 0;
                int step = Math.Max(1, Math.Max(w, h) / 48);
                for (int y = 0; y < h; y += step)
                {
                    for (int x = 0; x < w; x += step)
                    {
                        byte* px = p + y * stride + x * 4;
                        byte b = px[0], g = px[1], r = px[2], a = px[3];
                        if (a < 128) continue;
                        totalR += r; totalG += g; totalB += b; totalCount++;
                        RgbToHsl(r, g, b, out double hue, out double s, out double l);
                        if (l < 0.07 || l > 0.93) continue;
                        int bin = ((int)(hue / 30.0)) % 12;
                        double weight = (s * 2.2 + 0.15) * (1.0 - Math.Abs(l - 0.45));
                        buckets[bin].r += r * weight; buckets[bin].g += g * weight; buckets[bin].b += b * weight;
                        buckets[bin].w += weight;
                    }
                }

                var top = buckets.Select((v, i) => (v, i)).Where(x => x.v.w > 0.1).OrderByDescending(x => x.v.w).ToList();
                RgbColor primary, secondary, accent;
                if (top.Count > 0)
                    primary = Tone(top[0].v.r / top[0].v.w, top[0].v.g / top[0].v.w, top[0].v.b / top[0].v.w, 0.36, 0.44);
                else
                    primary = Tone(totalR / Math.Max(1, totalCount), totalG / Math.Max(1, totalCount), totalB / Math.Max(1, totalCount), 0.32, 0.3);

                if (top.Count > 1)
                {
                    var second = top.Skip(1).FirstOrDefault(x => HueDistance(x.i, top[0].i) >= 2);
                    if (second.v.w <= 0) second = top[1];
                    secondary = Tone(second.v.r / second.v.w, second.v.g / second.v.w, second.v.b / second.v.w, 0.28, 0.38);
                }
                else secondary = ShiftHue(primary, 35, 0.26);

                if (top.Count > 2)
                    accent = Tone(top[2].v.r / top[2].v.w, top[2].v.g / top[2].v.w, top[2].v.b / top[2].v.w, 0.44, 0.52);
                else accent = ShiftHue(primary, -40, 0.4);

                var deep = new RgbColor(
                    (byte)Math.Clamp(primary.R * 0.2 + 8, 8, 34),
                    (byte)Math.Clamp(primary.G * 0.2 + 8, 8, 34),
                    (byte)Math.Clamp(primary.B * 0.22 + 12, 10, 40));
                return new AmbientPalette { Primary = primary, Secondary = secondary, Accent = accent, DeepBase = deep };
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        catch
        {
            return new AmbientPalette();
        }
    }

    private static int HueDistance(int a, int b)
    {
        int d = Math.Abs(a - b);
        return Math.Min(d, 12 - d);
    }

    private static RgbColor Tone(double r, double g, double b, double targetL, double minS)
    {
        RgbToHsl(r, g, b, out double h, out double s, out double l);
        s = Math.Clamp(Math.Max(s * 1.28, minS), 0.32, 0.85);
        l = Math.Clamp(l * 0.35 + targetL * 0.65, 0.22, 0.55);
        return HslToRgb(h, s, l);
    }

    private static RgbColor ShiftHue(RgbColor c, double delta, double targetL)
    {
        RgbToHsl(c.R, c.G, c.B, out double h, out double s, out _);
        return HslToRgb((h + delta + 360) % 360, Math.Clamp(s, 0.3, 0.72), targetL);
    }

    private static void RgbToHsl(double r, double g, double b, out double h, out double s, out double l)
    {
        r /= 255.0; g /= 255.0; b /= 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        l = (max + min) / 2.0;
        if (Math.Abs(max - min) < 0.0001) { h = 0; s = 0; return; }
        double d = max - min;
        s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
        if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
        else if (max == g) h = (b - r) / d + 2;
        else h = (r - g) / d + 4;
        h *= 60.0;
    }

    private static RgbColor HslToRgb(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = l - c / 2.0;
        double r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }
        return new RgbColor(
            (byte)Math.Clamp((r + m) * 255, 0, 255),
            (byte)Math.Clamp((g + m) * 255, 0, 255),
            (byte)Math.Clamp((b + m) * 255, 0, 255));
    }

    public void Dispose()
    {
        _http.Dispose();
        _directHttp.Dispose();
    }
}
