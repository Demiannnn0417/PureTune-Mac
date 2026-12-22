using System.IO;
using System.Text.Json;
using CloudLitePlayer.Models;

namespace CloudLitePlayer.Services;

public sealed class RecentPlayEntry
{
    public long PlayedAtUnixMs { get; set; }
    public SavedTrackSnapshot Track { get; set; } = new();

    public TrackItem ToTrackItem() => Track.ToTrackItem();
}

/// <summary>本地「最近播放」记录：按最近播放时间倒序，同一首歌只保留最新一条，最多 200 首。</summary>
public static class RecentPlayService
{
    private static readonly string StorePath = AppPaths.DataFile("recent_plays.json");
    private static readonly object Sync = new();
    public const int MaxEntries = 200;

    public static List<RecentPlayEntry> Load()
    {
        lock (Sync) return LoadLocked();
    }

    public static List<TrackItem> LoadTracks()
    {
        var entries = Load();
        var result = new List<TrackItem>(entries.Count);
        foreach (var e in entries)
        {
            var t = e.ToTrackItem();
            if (t.Source == MusicSource.Local && !File.Exists(t.ExternalId)) continue;
            result.Add(t);
        }
        return result;
    }

    public static void Record(TrackItem track, DateTime? playedAt = null)
    {
        if (track == null) return;
        lock (Sync)
        {
            var list = LoadLocked();
            list.RemoveAll(e => SameTrack(e.ToTrackItem(), track));
            list.Insert(0, new RecentPlayEntry
            {
                PlayedAtUnixMs = new DateTimeOffset(playedAt ?? DateTime.UtcNow).ToUnixTimeMilliseconds(),
                Track = SavedTrackSnapshot.FromTrack(track)
            });
            if (list.Count > MaxEntries) list.RemoveRange(MaxEntries, list.Count - MaxEntries);
            SaveLocked(list);
        }
    }

    public static void Clear()
    {
        lock (Sync)
        {
            try { if (File.Exists(StorePath)) File.Delete(StorePath); } catch { }
        }
    }

    private static bool SameTrack(TrackItem a, TrackItem b)
    {
        if (a.Source != b.Source) return false;
        if (a.Source == MusicSource.Local)
            return !string.IsNullOrEmpty(a.ExternalId) && string.Equals(a.ExternalId, b.ExternalId, StringComparison.OrdinalIgnoreCase);
        if (a.Id != 0 && b.Id != 0) return a.Id == b.Id;
        return !string.IsNullOrEmpty(a.ExternalId) && a.ExternalId == b.ExternalId;
    }

    private static List<RecentPlayEntry> LoadLocked()
    {
        try
        {
            if (!File.Exists(StorePath)) return new List<RecentPlayEntry>();
            var list = JsonSerializer.Deserialize<List<RecentPlayEntry>>(File.ReadAllText(StorePath)) ?? new List<RecentPlayEntry>();
            list.RemoveAll(e => e?.Track == null || string.IsNullOrEmpty(e.Track.Name));
            list.Sort((a, b) => b.PlayedAtUnixMs.CompareTo(a.PlayedAtUnixMs));
            return list;
        }
        catch { return new List<RecentPlayEntry>(); }
    }

    private static void SaveLocked(List<RecentPlayEntry> list)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            string staging = StorePath + ".tmp";
            File.WriteAllBytes(staging, JsonSerializer.SerializeToUtf8Bytes(list));
            File.Move(staging, StorePath, overwrite: true);
        }
        catch { }
    }
}
