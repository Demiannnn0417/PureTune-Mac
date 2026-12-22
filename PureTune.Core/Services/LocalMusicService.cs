using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloudLitePlayer.Models;
using ManagedBass;

namespace CloudLitePlayer.Services;

/// <summary>
/// 纯本地开放音频曲库管理服务（仅支持未加密标准音频格式，严禁解码任何加密/DRM 格式）。
/// </summary>
public sealed class LocalMusicService
{
    public static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus", ".wma"
    };

    private readonly string _storePath;
    private readonly List<string> _filePaths = [];
    private readonly object _lock = new();

    public LocalMusicService()
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        _storePath = AppPaths.DataFile("local_music.json");
        Load();
    }

    public static bool IsSupportedOpenAudioFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string ext = Path.GetExtension(path);
        return !string.IsNullOrEmpty(ext) && SupportedExtensions.Contains(ext);
    }

    public int Count
    {
        get { lock (_lock) return _filePaths.Count; }
    }

    public (int Added, int SkippedUnsupported) AddFiles(IEnumerable<string> paths)
    {
        int added = 0;
        int skipped = 0;
        lock (_lock)
        {
            var existing = new HashSet<string>(_filePaths, StringComparer.OrdinalIgnoreCase);
            foreach (var raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string full;
                try { full = Path.GetFullPath(raw); }
                catch { continue; }

                if (!File.Exists(full)) continue;
                if (!IsSupportedOpenAudioFile(full))
                {
                    skipped++;
                    continue;
                }
                if (existing.Add(full))
                {
                    _filePaths.Add(full);
                    added++;
                }
            }
            if (added > 0)
                SaveLocked();
        }
        return (added, skipped);
    }

    public (int Added, int SkippedUnsupported) AddFolder(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return (0, 0);

        var discovered = new List<string>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(folderPath, "*.*", SearchOption.AllDirectories))
            {
                if (IsSupportedOpenAudioFile(file))
                    discovered.Add(file);
            }
        }
        catch { }

        return AddFiles(discovered);
    }

    public bool RemoveFile(string fullPath)
    {
        lock (_lock)
        {
            int removed = _filePaths.RemoveAll(p => string.Equals(p, fullPath, StringComparison.OrdinalIgnoreCase));
            if (removed > 0)
            {
                SaveLocked();
                return true;
            }
            return false;
        }
    }

    public List<TrackItem> BuildTrackList()
    {
        List<string> snapshot;
        lock (_lock)
        {
            int before = _filePaths.Count;
            _filePaths.RemoveAll(p => !File.Exists(p));
            if (_filePaths.Count != before)
                SaveLocked();
            snapshot = [.. _filePaths];
        }

        var tracks = new List<TrackItem>(snapshot.Count);
        for (int i = 0; i < snapshot.Count; i++)
        {
            string path = snapshot[i];
            tracks.Add(CreateTrackItem(path, i + 1));
        }
        return tracks;
    }

    public static List<LyricLine> TryLoadLocalLyrics(string audioPath)
    {
        if (string.IsNullOrWhiteSpace(audioPath))
            return [];
        try
        {
            string raw = string.Empty;
            string lrcPath = Path.ChangeExtension(audioPath, ".lrc");
            if (File.Exists(lrcPath))
                raw = File.ReadAllText(lrcPath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(raw))
            {
                // Fallback to embedded lyrics (ID3 USLT/ULT or FLAC/Vorbis LYRICS tag).
                raw = LocalMusicMetadataReader.TryRead(audioPath)?.Lyrics ?? string.Empty;
            }
            if (string.IsNullOrWhiteSpace(raw))
                return [];
            var parsed = LrcParser.Parse(raw);
            if (parsed.Count > 0) return parsed;
            // Plain unsynchronized lyrics: synthesize evenly paced lines so the lyrics page still works.
            var lines = new List<LyricLine>();
            var rawLines = raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(l => l.Length > 0 && l != "//" && l != "/").Take(400).ToList();
            for (int i = 0; i < rawLines.Count; i++)
            {
                lines.Add(new LyricLine
                {
                    Time = TimeSpan.FromSeconds(i * 4.0),
                    Duration = TimeSpan.FromSeconds(4.0),
                    Text = rawLines[i],
                    Words = []
                });
            }
            return lines;
        }
        catch
        {
            return [];
        }
    }

    /// <summary>Imports an .m3u / .m3u8 playlist (absolute or playlist-relative audio paths).</summary>
    public (int Added, int SkippedUnsupported) ImportM3u(string playlistPath)
    {
        if (string.IsNullOrWhiteSpace(playlistPath) || !File.Exists(playlistPath)) return (0, 0);
        try
        {
            string baseDir = Path.GetDirectoryName(Path.GetFullPath(playlistPath)) ?? string.Empty;
            var paths = new List<string>();
            foreach (var rawLine in File.ReadAllLines(playlistPath, Encoding.UTF8))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                if (line.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                    line = Uri.UnescapeDataString(new Uri(line).LocalPath);
                else if (!Path.IsPathRooted(line))
                    line = Path.Combine(baseDir, line.Replace('/', Path.DirectorySeparatorChar));
                paths.Add(line);
            }
            return AddFiles(paths);
        }
        catch { return (0, 0); }
    }

    /// <summary>Exports local tracks as a UTF-8 .m3u8 playlist. Returns the number of tracks written.</summary>
    public static int ExportM3u(string playlistPath, IEnumerable<TrackItem> tracks)
    {
        if (string.IsNullOrWhiteSpace(playlistPath)) return 0;
        try
        {
            var local = tracks.Where(t => t.Source == MusicSource.Local && !string.IsNullOrWhiteSpace(t.ExternalId)).ToList();
            var sb = new StringBuilder();
            sb.AppendLine("#EXTM3U");
            foreach (var t in local)
            {
                int secs = Math.Max(0, (int)Math.Round(t.DurationMs / 1000.0));
                string artist = string.IsNullOrWhiteSpace(t.Artists) ? "未知歌手" : t.Artists;
                sb.AppendLine($"#EXTINF:{secs},{artist} - {t.Name}");
                sb.AppendLine(t.ExternalId);
            }
            File.WriteAllText(playlistPath, sb.ToString(), new UTF8Encoding(false));
            return local.Count;
        }
        catch { return 0; }
    }

    private static TrackItem CreateTrackItem(string path, int index)
    {
        string fileName = Path.GetFileNameWithoutExtension(path);
        string title = fileName;
        string artist = "本地音乐";

        int sep = fileName.IndexOf(" - ", StringComparison.Ordinal);
        if (sep > 0 && sep + 3 < fileName.Length)
        {
            artist = fileName[..sep].Trim();
            title = fileName[(sep + 3)..].Trim();
        }

        string? parentDir = Path.GetFileName(Path.GetDirectoryName(path));
        string album = string.IsNullOrWhiteSpace(parentDir) ? "本地曲库" : parentDir;
        var metadata = LocalMusicMetadataReader.TryRead(path);
        if (!string.IsNullOrWhiteSpace(metadata?.Title)) title = metadata.Title;
        if (!string.IsNullOrWhiteSpace(metadata?.Artist)) artist = metadata.Artist;
        if (!string.IsNullOrWhiteSpace(metadata?.Album)) album = metadata.Album;
        long durationMs = metadata?.DurationMs > 0 ? metadata.DurationMs : ProbeDurationMs(path);

        return new TrackItem
        {
            Index = index,
            Id = ComputeStableLocalId(path),
            Source = MusicSource.Local,
            ExternalId = path,
            Name = title,
            Artists = artist,
            Album = album,
            CoverUrl = EmbeddedCoverStore.CacheEmbeddedCover(metadata?.Picture),
            DurationMs = durationMs
        };
    }

    private static long ProbeDurationMs(string path)
    {
        try
        {
            int h = Bass.CreateStream(path, 0, 0, BassFlags.Decode | BassFlags.Prescan);
            if (h == 0) return 0;
            try
            {
                long len = Bass.ChannelGetLength(h, PositionFlags.Bytes);
                if (len <= 0) return 0;
                double sec = Bass.ChannelBytes2Seconds(h, len);
                return sec > 0 ? (long)Math.Round(sec * 1000.0) : 0;
            }
            finally
            {
                Bass.StreamFree(h);
            }
        }
        catch
        {
            return 0;
        }
    }

    private static long ComputeStableLocalId(string path)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant()));
        long raw = BitConverter.ToInt64(hash, 0) & 0x3FFF_FFFF_FFFF_FFFFL;
        return -(raw + 1_000_000_000L);
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_storePath)) return;
            var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_storePath));
            if (list == null) return;
            foreach (var p in list)
            {
                if (IsSupportedOpenAudioFile(p) && File.Exists(p))
                    _filePaths.Add(p);
            }
        }
        catch { }
    }

    private void SaveLocked()
    {
        try
        {
            var tmp = _storePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_filePaths));
            File.Move(tmp, _storePath, overwrite: true);
        }
        catch { }
    }
}
