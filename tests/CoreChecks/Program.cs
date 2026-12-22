using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;

internal static class Program
{
    [DllImport("PureTuneNative", CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_audio_hog_acquire([MarshalAs(UnmanagedType.LPUTF8Str)] string? deviceName, int pid, IntPtr message, int messageLength);
    [DllImport("PureTuneNative", CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_audio_hog_release();
    [DllImport("PureTuneNative", CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_audio_hog_active();

    private static int _passed;
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException("FAILED: " + name);
        _passed++;
        Console.WriteLine("PASS " + name);
    }

    private sealed class PumpContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _queue = new();
        public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));
        public void PumpOnce()
        {
            while (_queue.TryDequeue(out var item)) item.Callback(item.State);
        }
    }

    public static int Main()
    {
        // Keep all async continuations on this thread, matching the UI-thread affinity of AudioPlayerService.
        var context = new PumpContext();
        SynchronizationContext.SetSynchronizationContext(context);
        var task = RunAllAsync();
        while (!task.IsCompleted)
        {
            context.PumpOnce();
            Thread.Sleep(2);
        }
        context.PumpOnce();
        return task.GetAwaiter().GetResult();
    }

    private static async Task<int> RunAllAsync()
    {
        string dataDir = Path.Combine(Path.GetTempPath(), "puretune-corechecks-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("PURETUNE_DATA_DIR", dataDir);
        try
        {
            Check(AppPaths.DataDirectory == dataDir, "data directory honours PURETUNE_DATA_DIR");
            Check(AppPaths.LogsDirectory.StartsWith(dataDir), "logs live under the app data directory");
            SettingsChecks();
            RecentPlayChecks();
            LrcChecks();
            LocalLibraryChecks();
            await UpdateServiceChecksAsync();
            await AudioEngineSmokeAsync();
            Console.WriteLine($"CoreChecks passed: {_passed}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            try { Directory.Delete(dataDir, recursive: true); } catch { }
        }
    }

    private static void SettingsChecks()
    {
        var settings = new AppSettings { ThemePreset = "Carbon", Volume = 0.42, Quality = AudioQuality.Lossless, HotkeyPlayPause = "Cmd+Shift+Space", LyricsOffsetMs = 650, WindowWidth = 1440, WindowHeight = 900, WindowLeft = 120, WindowTop = 80, ThemeFollowSystem = true, ThemeAutoFamily = "Spotify", SearchHistory = new List<string> { "周杰伦", "晴天" } };
        AppSettingsService.Save(settings);
        var loaded = AppSettingsService.Load();
        Check(loaded.ThemePreset == "Carbon" && Math.Abs(loaded.Volume - 0.42) < 1e-6 && loaded.Quality == AudioQuality.Lossless &&
              loaded.LyricsOffsetMs == 650 && loaded.WindowWidth == 1440 && loaded.WindowHeight == 900 && loaded.WindowLeft == 120 && loaded.WindowTop == 80 &&
              loaded.ThemeFollowSystem && loaded.ThemeAutoFamily == "Spotify" && loaded.SearchHistory.SequenceEqual(new[] { "周杰伦", "晴天" }),
            "settings persist as JSON in the macOS data folder (including lyrics offset, window bounds, auto theme and search history)");
        Check(loaded.HotkeyPlayPause == "Cmd+Shift+Space", "macOS default-style hotkey persists");
        var tracks = new List<TrackItem> { new() { Id = 7, Source = MusicSource.Netease, Name = "fixture", Artists = "tester", DurationMs = 1234 } };
        AppSettingsService.SaveLastQueue("fixture queue", tracks, 7);
        var (name, restored) = AppSettingsService.LoadLastQueue();
        Check(name == "fixture queue" && restored.Count == 1 && restored[0].Name == "fixture", "last queue round-trips through JSON");
        string launch = AppSettingsService.IsLaunchAtStartupEnabled() ? "on" : "off";
        Check(launch is "on" or "off", "launch-at-login status query is safe");
    }

    private static void RecentPlayChecks()
    {
        RecentPlayService.Clear();
        var a = new TrackItem { Id = 11, Source = MusicSource.Netease, Name = "A", Artists = "X", Album = "Al", DurationMs = 1000 };
        var b = new TrackItem { Id = 12, Source = MusicSource.Netease, Name = "B", Artists = "Y", Album = "Al", DurationMs = 2000 };
        var now = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
        RecentPlayService.Record(a, now.AddMinutes(-5));
        RecentPlayService.Record(b, now.AddMinutes(-3));
        RecentPlayService.Record(a, now);
        var recent = RecentPlayService.LoadTracks();
        Check(recent.Count == 2 && recent[0].Name == "A" && recent[1].Name == "B",
            "recent plays dedupe by track and keep newest first");
        Check(RecentPlayService.Load()[0].PlayedAtUnixMs == new DateTimeOffset(now).ToUnixTimeMilliseconds(),
            "recent plays store played timestamp");
        RecentPlayService.Clear();
        Check(RecentPlayService.Load().Count == 0, "recent plays clear removes history");
    }

    private static void LrcChecks()
    {
        var lines = LrcParser.Parse("[00:01.00]hello\n[00:03.50]world", "[00:01.00]你好", null, null);
        Check(lines.Count == 2 && lines[0].Text == "hello" && lines[0].Translation == "你好", "LRC + translation parsing");
        var yrc = LrcParser.Parse("[00:01.00]fallback", null, null, "[1000,2000](1000,500,0)你(1500,500,0)好\n[3000,2000](3000,1000,0)世(4000,1000,0)界");
        Check(yrc.Count == 2 && yrc[0].Words.Count == 2 && yrc[0].Words[1].Text == "好", "YRC word-level parsing");
    }

    private static void LocalLibraryChecks()
    {
        string dir = Path.Combine(Path.GetTempPath(), "puretune-local-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string wav = Path.Combine(dir, "Test Artist - Demo Song.wav");
        WriteWav(wav, 2.0, 440);
        File.WriteAllText(Path.ChangeExtension(wav, ".lrc"), "[00:00.00]line one\n[00:01.00]line two", Encoding.UTF8);
        var library = new LocalMusicService();
        var (added, skipped) = library.AddFolder(dir);
        Check(added >= 1 && skipped == 0, "local folder import discovers supported audio");
        var tracks = library.BuildTrackList();
        var track = tracks.First(t => t.ExternalId == wav);
        Check(track.Source == MusicSource.Local && track.ExternalId == wav, "local track keeps absolute path");
        Check(track.Artists == "Test Artist" && track.Name == "Demo Song", "filename artist/title inference works");
        Check(LocalMusicService.TryLoadLocalLyrics(wav).Count == 2, "sidecar .lrc lyrics load for local tracks");
        string mp3 = Path.Combine(dir, "Embedded Artist - Embedded Song.mp3");
        WriteId3Mp3WithUslt(mp3, "Embedded Song", "Embedded Artist", "[00:01.00]embedded line one\n[00:02.00]embedded line two");
        var embeddedLyrics = LocalMusicService.TryLoadLocalLyrics(mp3);
        Check(embeddedLyrics.Count == 2 && embeddedLyrics[0].Text == "embedded line one", "embedded ID3 USLT lyrics load for local MP3");
        string m3u = Path.Combine(dir, "list.m3u8");
        File.WriteAllText(m3u, "#EXTM3U\n#EXTINF:2,Test Artist - Demo Song\n" + Path.GetFileName(wav) + "\n#EXTINF:2,Embedded\n" + Path.GetFileName(mp3) + "\n", Encoding.UTF8);
        var m3uLibrary = new LocalMusicService();
        var (m3uAdded, m3uSkipped) = m3uLibrary.ImportM3u(m3u);
        Check(m3uAdded == 1 && m3uSkipped == 0 && m3uLibrary.Count == 2, "m3u8 playlist import resolves relative audio paths");
        string exportPath = Path.Combine(dir, "export.m3u8");
        int exported = LocalMusicService.ExportM3u(exportPath, m3uLibrary.BuildTrackList());
        string exportedText = File.ReadAllText(exportPath);
        Check(exported == 2 && exportedText.StartsWith("#EXTM3U") && exportedText.Contains("Embedded Song"), "m3u8 playlist export writes EXTINF and paths");
        library.RemoveFile(wav);
        Check(library.BuildTrackList().All(t => t.ExternalId != wav), "local track removal persists");
        _localDir = dir;
        _wav = wav;
    }

    private sealed class FakeUpdateHandler : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Responder(request));
    }

    private static async Task UpdateServiceChecksAsync()
    {
        Check(MacUpdateService.ParseVersion("v1.3.0-macOS") == new Version(1, 3, 0) && MacUpdateService.ParseVersion("2.10") == new Version(2, 10, 0), "update version parsing accepts tags with suffixes");
        var assets = new[]
        {
            new MacUpdateAsset("PureTune-v1.4.0-macOS-arm64.dmg", "https://example.test/arm.dmg", 100, null),
            new MacUpdateAsset("PureTune-v1.4.0-macOS-x64.dmg", "https://example.test/x64.dmg", 110, null),
            new MacUpdateAsset("PureTune-v1.4.0-macOS-arm64.zip", "https://example.test/arm.zip", 90, null),
            new MacUpdateAsset("PureTune-v1.4.0-macOS-arm64.dmg.sha256", "https://example.test/sha", 10, null),
        };
        Check(MacUpdateService.SelectAsset(assets, "arm64")?.Name.EndsWith("arm64.dmg") == true, "update asset selection prefers matching dmg");
        Check(MacUpdateService.SelectAsset(assets, "x64")?.Name.EndsWith("x64.dmg") == true, "update asset selection picks x64 asset");
        Check(MacUpdateService.SelectAsset(new[] { assets[0] }, "x64") == null, "update asset selection rejects wrong-architecture assets");
        var newNameAsset = new[] { new MacUpdateAsset("PureTune-Mac-v1.4.0-arm64.dmg", "https://example.test/new.dmg", 100, null) };
        Check(MacUpdateService.SelectAsset(newNameAsset, "arm64")?.Name == "PureTune-Mac-v1.4.0-arm64.dmg", "update asset selection accepts PureTune-Mac naming");

        byte[] payload = Encoding.UTF8.GetBytes("puretune-update-payload-" + new string('x', 4096));
        string sha = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        var json = JsonSerializer.Serialize(new
        {
            tag_name = "v1.4.0-macOS",
            name = "PureTune v1.4.0",
            body = "Notes",
            html_url = "https://github.com/example/release",
            assets = new object[]
            {
                new { name = "PureTune-v1.4.0-macOS-arm64.dmg", browser_download_url = "https://example.test/arm.dmg", size = payload.Length, digest = "sha256:" + sha }
            }
        });
        var handler = new FakeUpdateHandler
        {
            Responder = req => req.RequestUri!.AbsoluteUri.Contains("api.github.com")
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) }
        };
        using var service = new MacUpdateService(handler);
        var info = await service.GetLatestReleaseAsync("arm64");
        Check(info != null && info.Version == new Version(1, 4, 0) && info.Asset?.Digest == "sha256:" + sha, "latest release parsing selects matching asset and digest");
        string dl = Path.Combine(AppPaths.DataDirectory, "updates", "test.dmg");
        var reports = new List<MacDownloadProgress>();
        await service.DownloadAsync(info!.Asset!, dl, new Progress<MacDownloadProgress>(p => reports.Add(p)));
        Check(File.ReadAllBytes(dl).SequenceEqual(payload), "update download writes payload");
        Check(await MacUpdateService.ComputeSha256HexAsync(dl) == sha, "update download sha256 matches");
        var bad = info.Asset! with { Digest = "sha256:" + new string('0', 64) };
        bool rejected = false;
        try { await service.DownloadAsync(bad, dl + ".bad"); } catch (InvalidDataException) { rejected = true; }
        Check(rejected && !File.Exists(dl + ".bad") && !File.Exists(dl + ".bad.part"), "update download rejects digest mismatch and cleans temp files");

        var candidates = MacUpdateService.GetDownloadCandidates("https://github.com/Demiannnn0417/puretune/releases/download/v1.3.1-macOS/PureTune-v1.3.1-macOS-arm64.dmg");
        Check(candidates.Count == 4 && candidates[0].StartsWith("https://gh-proxy.com/") && candidates[^1].StartsWith("https://github.com/"),
            "update download candidates prefer mirrors and fall back to official GitHub");
        var mirrorAttempts = new List<string>();
        var mirrorHandler = new FakeUpdateHandler
        {
            Responder = req =>
            {
                string host = req.RequestUri!.Host;
                mirrorAttempts.Add(host);
                if (host.Contains("gh-proxy") || host.Contains("ghfast")) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) };
            }
        };
        using var mirrorService = new MacUpdateService(mirrorHandler);
        string mirrorOut = Path.Combine(AppPaths.DataDirectory, "updates", "mirror-test.dmg");
        var mirrorAsset = new MacUpdateAsset("PureTune-v1.4.0-macOS-arm64.dmg", "https://github.com/Demiannnn0417/puretune/releases/download/v1.4.0-macOS/PureTune-v1.4.0-macOS-arm64.dmg", payload.Length, "sha256:" + sha);
        await mirrorService.DownloadAsync(mirrorAsset, mirrorOut);
        Check(mirrorAttempts.Count >= 3 && mirrorAttempts[0].Contains("gh-proxy") && File.ReadAllBytes(mirrorOut).SequenceEqual(payload),
            "update download falls back across mirrors and completes with verified payload");

        // GitHub API rate limit (403) fallback: resolve tag from the release redirect and assets from expanded_assets HTML.
        var htmlHandler = new FakeUpdateHandler
        {
            Responder = req =>
            {
                string uri = req.RequestUri!.AbsoluteUri;
                if (uri.Contains("api.github.com")) return new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("rate limit") };
                if (uri.EndsWith("/releases/latest"))
                {
                    var ok = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>") };
                    ok.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://github.com/Demiannnn0417/puretune/releases/tag/v1.5.0-macOS");
                    return ok;
                }
                if (uri.Contains("/releases/expanded_assets/v1.5.0-macOS"))
                {
                    string html = "<a href=\"/Demiannnn0417/puretune/releases/download/v1.5.0-macOS/PureTune-v1.5.0-macOS-arm64.dmg\">arm</a>" +
                                  "<a href=\"/Demiannnn0417/puretune/releases/download/v1.5.0-macOS/PureTune-v1.5.0-macOS-x64.dmg\">x64</a>" +
                                  "<a href=\"/Demiannnn0417/puretune/releases/download/v1.5.0-macOS/PureTune-v1.5.0-macOS-arm64.dmg.sha256\">sha</a>";
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, "text/html") };
                }
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
        };
        using var htmlService = new MacUpdateService(htmlHandler);
        var htmlInfo = await htmlService.GetLatestReleaseAsync("arm64");
        Check(htmlInfo != null && htmlInfo.Version == new Version(1, 5, 0) && htmlInfo.Tag == "v1.5.0-macOS" &&
              htmlInfo.Asset?.Name == "PureTune-v1.5.0-macOS-arm64.dmg" &&
              htmlInfo.Asset.DownloadUrl.EndsWith("/releases/download/v1.5.0-macOS/PureTune-v1.5.0-macOS-arm64.dmg"),
            "GitHub API 403 falls back to release HTML asset discovery");
    }

    private static string _localDir = "", _wav = "";

    private static async Task AudioEngineSmokeAsync()
    {
        string dir = _localDir; string wav = _wav;
        if (!File.Exists(wav)) WriteWav(wav, 2.0, 440);
        string mainWav = Path.Combine(dir, "smoke-long.wav");
        WriteWav(mainWav, 8.0, 440);
        var track = new TrackItem { Id = -42, Source = MusicSource.Local, ExternalId = wav, Name = "Demo Song", Artists = "Test Artist", DurationMs = 2000 };
        using var player = new AudioPlayerService { Volume = 0.5, PauseFadeMs = 0 };
        var started = new ManualResetEventSlim(false);
        var positions = 0;
        player.PositionUpdated += (pos, dur) => { positions++; if (pos.TotalMilliseconds > 200) started.Set(); };
        player.PlaybackError += msg => Console.WriteLine("  playback error: " + msg);
        player.SetQueueAndSelect(new[] { track }, track);
        bool ok = await player.PlayUrlAsync(track, mainWav, isLocalFile: true);
        Check(ok, "BASS engine opens a local WAV via libbass/libbassmix");
        for (int i = 0; i < 40 && !started.IsSet && player.Position.TotalMilliseconds < 200; i++) await Task.Delay(100);
        bool progressed = started.IsSet;
        Check(player.IsPlaying, "player reports playing after attach");
        Check(progressed || player.Position > TimeSpan.Zero, "playback position advances using CoreAudio output");
        var rockEq = EqualizerPresets.GetGains("Rock");
        Check(rockEq.Length == 7 && Math.Abs(rockEq[0] - 4f) < 0.01f && EqualizerPresets.IsFlat(EqualizerPresets.GetGains("Off")),
            "equalizer presets expose 7 bands and flat off preset");
        player.SetEqualizer(rockEq);
        await Task.Delay(120);
        Check(player.IsPlaying, "7-band equalizer preset applies without interrupting playback");

        // CoreAudio Hog Mode exclusive output smoke check (macOS native bridge).
        IntPtr msg = Marshal.AllocHGlobal(512);
        int hogResult = -99;
        string hogMsg = "";
        try
        {
            hogResult = pt_audio_hog_acquire(null, Environment.ProcessId, msg, 512);
            hogMsg = Marshal.PtrToStringUTF8(msg) ?? "";
        }
        finally { Marshal.FreeHGlobal(msg); }
        Console.WriteLine($"  hog result={hogResult} msg={hogMsg} active={pt_audio_hog_active()}");
        Check(hogResult == 1 && pt_audio_hog_active() == 1, "CoreAudio Hog Mode exclusive access can be acquired");
        var posBeforeHog = player.Position;
        await Task.Delay(900);
        var posAfterHog = player.Position;
        Console.WriteLine($"  hog playback pos {posBeforeHog.TotalSeconds:F2}s -> {posAfterHog.TotalSeconds:F2}s");
        Check(posAfterHog > posBeforeHog, "BASS playback keeps advancing while process holds CoreAudio Hog Mode");
        pt_audio_hog_release();
        Check(pt_audio_hog_active() == 0, "CoreAudio Hog Mode releases cleanly");
        await Task.Delay(250);
        // Releasing Hog Mode resets CoreAudio's shared stream, so BASS drops the old handle.
        // In the app, the next resume reconnects from the remembered position (RequestPlayTrack).
        await Task.Delay(150);
        bool reattached = await player.PlayUrlAsync(track, mainWav, isLocalFile: true, startPosition: TimeSpan.FromSeconds(1.0));
        Check(reattached && player.IsPlaying, "playback reattaches after Hog Mode release");
        player.TogglePlayPause();
        Check(!player.IsPlaying, "pause flips playback state");
        player.Seek(TimeSpan.FromSeconds(1.2));
        player.TogglePlayPause();
        Check(player.IsPlaying, "resume after pause");
        await Task.Delay(250);
        player.StopImmediatelyForSwitch();
        Check(player.Queue.Count == 1 && player.CurrentTrack == track, "queue identity preserved");
        player.Dispose();
        // Queue clear-upcoming + stop-after-current (sleep timer) checks.
        using (var queuePlayer = new AudioPlayerService { Volume = 0.2, PauseFadeMs = 0 })
        {
            var t2 = new TrackItem { Id = -43, Source = MusicSource.Local, ExternalId = wav, Name = "Next", Artists = "A", DurationMs = 2000 };
            var t3 = new TrackItem { Id = -44, Source = MusicSource.Local, ExternalId = wav, Name = "Later", Artists = "A", DurationMs = 2000 };
            var t4 = new TrackItem { Id = -45, Source = MusicSource.Local, ExternalId = wav, Name = "Added", Artists = "A", DurationMs = 2000 };
            queuePlayer.SetQueueAndSelect(new[] { track, t2, t3 }, track);
            queuePlayer.AppendToQueue(new[] { t4 });
            Check(queuePlayer.Queue.Count == 4, "append to queue adds a single track");
            bool stopReached = false;
            queuePlayer.StopAfterCurrentReached += () => stopReached = true;
            bool startedStop = await queuePlayer.PlayUrlAsync(track, wav, isLocalFile: true);
            queuePlayer.SetStopAfterCurrent(true);
            for (int i = 0; i < 40 && !stopReached; i++) await Task.Delay(100);
            Check(startedStop && stopReached && !queuePlayer.IsPlaying && queuePlayer.CurrentTrack?.Id == track.Id,
                "stop-after-current pauses at track end without advancing to the next track");
            int cleared = queuePlayer.ClearUpcoming();
            Check(cleared == 3 && queuePlayer.Queue.Count == 1 && queuePlayer.CurrentTrack?.Id == track.Id,
                "clear upcoming keeps only the current track");
        }

        try { Directory.Delete(dir, true); } catch { }
    }

    private static void WriteId3Mp3WithUslt(string path, string title, string artist, string lyrics)
    {
        static byte[] TextFrame(string id, byte encoding, string text)
        {
            var body = new List<byte> { encoding };
            body.AddRange(encoding == 3 ? Encoding.UTF8.GetBytes(text) : Encoding.Latin1.GetBytes(text));
            var frame = new List<byte>();
            frame.AddRange(Encoding.ASCII.GetBytes(id));
            uint len = (uint)body.Count;
            frame.Add((byte)(len >> 24)); frame.Add((byte)(len >> 16)); frame.Add((byte)(len >> 8)); frame.Add((byte)len);
            frame.Add(0); frame.Add(0);
            frame.AddRange(body);
            return frame.ToArray();
        }
        static byte[] UsltFrame(string lyrics)
        {
            var body = new List<byte> { 3 };
            body.AddRange(Encoding.ASCII.GetBytes("eng"));
            body.Add(0); // empty descriptor terminator
            body.AddRange(Encoding.UTF8.GetBytes(lyrics));
            var frame = new List<byte>();
            frame.AddRange(Encoding.ASCII.GetBytes("USLT"));
            uint len = (uint)body.Count;
            frame.Add((byte)(len >> 24)); frame.Add((byte)(len >> 16)); frame.Add((byte)(len >> 8)); frame.Add((byte)len);
            frame.Add(0); frame.Add(0);
            frame.AddRange(body);
            return frame.ToArray();
        }
        var frames = new List<byte>();
        frames.AddRange(TextFrame("TIT2", 3, title));
        frames.AddRange(TextFrame("TPE1", 3, artist));
        frames.AddRange(UsltFrame(lyrics));
        int size = frames.Count;
        var header = new byte[]
        {
            (byte)'I', (byte)'D', (byte)'3', 3, 0, 0,
            (byte)((size >> 21) & 0x7f), (byte)((size >> 14) & 0x7f), (byte)((size >> 7) & 0x7f), (byte)(size & 0x7f)
        };
        using var fs = File.Create(path);
        fs.Write(header, 0, header.Length);
        fs.Write(frames.ToArray(), 0, frames.Count);
        fs.Write(new byte[64], 0, 64);
    }

    private static void WriteWav(string path, double seconds, double frequency)
    {
        const int sampleRate = 44100, channels = 2, bits = 16;
        int frames = (int)(sampleRate * seconds);
        int dataSize = frames * channels * bits / 8;
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);
        bw.Write(Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + dataSize); bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)channels);
        bw.Write(sampleRate); bw.Write(sampleRate * channels * bits / 8); bw.Write((short)(channels * bits / 8)); bw.Write((short)bits);
        bw.Write(Encoding.ASCII.GetBytes("data")); bw.Write(dataSize);
        for (int i = 0; i < frames; i++)
        {
            short sample = (short)(Math.Sin(2 * Math.PI * frequency * i / sampleRate) * 8000);
            bw.Write(sample); bw.Write(sample);
        }
    }
}
