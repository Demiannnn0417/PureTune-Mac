using System.Collections;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;
using PureTune.Mac;
using PureTune.Mac.Services;

public static class Program
{
    static void Log(string s) { File.AppendAllText("/tmp/harness-debug.log", DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\n"); Console.WriteLine(s); }
    static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static T Field<T>(object o, string name) => (T)o.GetType().GetField(name, Flags)!.GetValue(o)!;
    static object? Call(object o, string name, params object?[] args) => o.GetType().GetMethod(name, Flags)!.Invoke(o, args);

    public static int Main(string[] args)
    {
        try
        {
            Log("start");
            Environment.SetEnvironmentVariable("PURETUNE_HEADLESS", "1");
            string outDir = args.Length > 0 ? args[0] : "/tmp/puretune-shots";
            string mode = args.Length > 1 ? args[1] : "all";
            Directory.CreateDirectory(outDir);
            AppBuilder.Configure<App>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .UseSkia()
                .WithInterFont()
                .SetupWithoutStarting();
            var window = new MainWindow { Width = 1260, Height = 800 };
            window.Show();
            var cts = new CancellationTokenSource();
            DispatcherTimer.RunOnce(async () =>
            {
                try
                {
                    await Task.Delay(mode == "quick" ? 1200 : 8500);
                    if (mode == "all") await RunAll(window, outDir);
                    else if (mode == "flow") await RunFlow(window, outDir);
                    else if (mode == "dark") await RunDark(window, outDir);
                    else if (mode == "glass") await RunGlass(window, outDir);
                }
                catch (Exception ex) { Log("EX capture " + ex); }
                cts.Cancel();
            }, TimeSpan.FromSeconds(0.2));
            Dispatcher.UIThread.MainLoop(cts.Token);
            Log("done");
            return 0;
        }
        catch (Exception ex) { Log("EX " + ex); return 1; }
    }

    static async Task RunAll(MainWindow window, string outDir)
    {
        Capture(window, outDir, "home");
        window.DebugShowSettings("appearance"); await Task.Delay(300); Capture(window, outDir, "settings-appearance");
        window.DebugShowSettings("playback"); await Task.Delay(300); Capture(window, outDir, "settings-playback");
        window.DebugShowSettings("desktop"); await Task.Delay(300); Capture(window, outDir, "settings-desktop");
        window.DebugShowSettings("hotkeys"); await Task.Delay(300); Capture(window, outDir, "settings-hotkeys");
        window.DebugShowSettings("about"); await Task.Delay(300); Capture(window, outDir, "settings-about");
        window.DebugShowLogin(MusicSource.Netease); await Task.Delay(2200); Capture(window, outDir, "login-netease");
        window.DebugShowLogin(MusicSource.QQ); await Task.Delay(1800); Capture(window, outDir, "login-qq");
        window.DebugCloseDialog(); await Task.Delay(200);
        window.DebugLoadFakeTrack(true); await Task.Delay(2500); Capture(window, outDir, "lyrics");
        window.DebugWordPreview(5, 1.1); window.DebugFakeSpectrum(); await Task.Delay(300); Capture(window, outDir, "lyrics-words");
        window.DebugShowDesktopLyrics(); await Task.Delay(600);
        var dl = Field<Window>(window, "_desktopLyrics");
        Capture(dl, outDir, "desktop-lyrics");
        window.DebugShowCoverFocus(); await Task.Delay(1200); Capture(window, outDir, "cover-focus");
        window.DebugShowQueue(); await Task.Delay(400); Capture(window, outDir, "queue");
    }

    static async Task RunFlow(MainWindow window, string outDir)
    {
        var lists = Field<List<PlaylistItem>>(window, "_discoverPlaylists");
        Log("discover playlists=" + lists.Count);
        if (lists.Count == 0) return;
        var pl = lists[0];
        Log("opening playlist " + pl.Name + " id=" + pl.Id);
        await (Task)Call(window, "OpenPlaylistAsync", pl, true, false)!;
        await Task.Delay(2500);
        Capture(window, outDir, "playlist");
        var tracks = Field<List<TrackItem>>(window, "_allTracksInView");
        int freeIndex = tracks.FindIndex(t => t.Fee != 1);
        Log("playlist tracks=" + tracks.Count + " freeIndex=" + freeIndex + " freeTrack=" + (freeIndex >= 0 ? tracks[freeIndex].Name + " / " + tracks[freeIndex].Artists + " id=" + tracks[freeIndex].Id : "-"));
        if (freeIndex < 0) freeIndex = 0;
        var player = Field<AudioPlayerService>(window, "_player");
        await (Task)Call(window, "PlayTracksAsync", tracks, pl.Name, freeIndex)!;
        for (int i = 0; i < 14; i++)
        {
            await Task.Delay(1000);
            Log($"t+{i + 1}s playing={player.IsPlaying} pos={player.Position.TotalSeconds:F1} track={player.CurrentTrack?.Name ?? "-"} toast={ToastText(window)}");
            if (i == 1) Capture(window, outDir, "playing-early");
            if (player.IsPlaying && player.Position.TotalSeconds > 3) break;
        }
        Capture(window, outDir, "playing");
        window.DebugShowLyrics();
        await Task.Delay(3500);
        Capture(window, outDir, "real-lyrics");
        window.DebugShowCoverFocus();
        await Task.Delay(1500);
        Capture(window, outDir, "real-cover-focus");
        Call(window, "CloseLyricsView");
        await Task.Delay(300);
        // search flow
        await (Task)Call(window, "ExecuteSearchAsync", "周杰伦")!;
        await Task.Delay(2500);
        Capture(window, outDir, "search");
        // local view
        Call(window, "OpenLocalView", true);
        await Task.Delay(400);
        Capture(window, outDir, "local-empty");
    }

    static string ToastText(MainWindow w)
    {
        var host = Field<Grid>(w, "_toastHost");
        if (host.Children.Count == 0) return "-";
        if (host.Children[0] is Border b && b.Child is TextBlock tb) return tb.Text ?? "";
        return "?";
    }

    static async Task RunGlass(MainWindow window, string outDir)
    {
        window.DebugSetGlass("Standard");
        await Task.Delay(1400);
        Capture(window, outDir, "glass-standard");
        window.DebugSetGlass("High");
        await Task.Delay(1600);
        Capture(window, outDir, "glass-high");
        var lists = Field<List<PlaylistItem>>(window, "_discoverPlaylists");
        if (lists.Count > 0)
        {
            await (Task)Call(window, "OpenPlaylistAsync", lists[0], true, false)!;
            await Task.Delay(3000);
            Capture(window, outDir, "glass-high-playlist");
            var tracks = Field<List<TrackItem>>(window, "_allTracksInView");
            int freeIndex = tracks.FindIndex(t => t.Fee != 1);
            if (freeIndex >= 0)
            {
                await (Task)Call(window, "PlayTracksAsync", tracks, lists[0].Name, freeIndex)!;
                await Task.Delay(3500);
                Capture(window, outDir, "glass-high-playing");
            }
        }
    }

    static async Task RunDark(MainWindow window, string outDir)
    {
        // use fake cover palette for dynamic/dark appearance checks
        var pl = Field<List<PlaylistItem>>(window, "_discoverPlaylists");
        var cover = pl.FirstOrDefault()?.CoverUrl;
        Avalonia.Media.Imaging.Bitmap? bmp = cover != null ? await CoverService.Shared.GetAsync(cover, 500) : null;
        var palette = CoverService.ExtractPalette(bmp);
        window.DebugSetTheme("Carbon");
        await Task.Delay(400);
        Capture(window, outDir, "carbon-home");
        window.DebugSetTheme("Dynamic", palette);
        await Task.Delay(800);
        Capture(window, outDir, "dynamic-home");
        window.DebugShowSettings("appearance"); await Task.Delay(400);
        Capture(window, outDir, "dynamic-settings");
        window.DebugCloseDialog(); await Task.Delay(200);
        window.DebugLoadFakeTrack(true); await Task.Delay(1200);
        Capture(window, outDir, "dynamic-lyrics");
    }

    static void Capture(Window w, string outDir, string name)
    {
        var frame = w.CaptureRenderedFrame();
        if (frame != null) frame.Save(Path.Combine(outDir, name + ".png"));
        Log("saved " + name + " frame=" + (frame != null));
    }
}

internal static class PlayerDebugExtensions
{
    public static string PlaybackErrorLast(this AudioPlayerService player) => "-";
}
