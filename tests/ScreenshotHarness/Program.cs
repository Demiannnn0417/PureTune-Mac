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
                    else if (mode == "stress") await RunStress(window, outDir);
                    else if (mode == "ui") await RunUi(window, outDir);
                    else if (mode == "resize") await RunResize(window, outDir);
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

    static async Task RunResize(MainWindow window, string outDir)
    {
        window.Width = 1040; window.Height = 680;
        await Task.Delay(1600);
        var panel = Field<StackPanel>(window, "_contentPanel");
        var scroll = Field<ScrollViewer>(window, "_contentScroll");
        var scrollers = Field<System.Collections.Generic.List<ScrollViewer>>(window, "_scrollers");
        Log($"panel.bounds={panel.Bounds.Width:0.0} desired={panel.DesiredSize.Width:0.0} scroll.bounds={scroll.Bounds.Width:0.0} viewport={scroll.Viewport.Width:0.0} scrollers={scrollers.Count}");
        foreach (var c in panel.Children.Take(2)) Log($"  child {c.GetType().Name} bounds={c.Bounds.Width:0.0} desired={c.DesiredSize.Width:0.0}");
        if (panel.Children.Count > 0 && panel.Children[0] is StackPanel rootStack) { int k=0; foreach (var rc in rootStack.Children) { Log($"    root[{k++}] {rc.GetType().Name} bounds={rc.Bounds.Width:0.0} desired={rc.DesiredSize.Width:0.0}"); } }
        foreach (var sv in scrollers.Take(4)) Log($"  scroller bounds={sv.Bounds.Width:0.0} desired={sv.DesiredSize.Width:0.0} extent={sv.Extent.Width:0.0} viewport={sv.Viewport.Width:0.0}");
        Capture(window, outDir, "resize-home");
    }

    static async Task RunUi(MainWindow window, string outDir)
    {
        await Task.Delay(6500);
        await (Task)Call(window, "SwitchSourceAsync", MusicSource.QQ)!;
        await Task.Delay(5000);
        Capture(window, outDir, "qq-home");
        await (Task)Call(window, "SwitchSourceAsync", MusicSource.Netease)!;
        await Task.Delay(4000);
        Call(window, "ToggleSidebar");
        await Task.Delay(900);
        Capture(window, outDir, "collapsed-home");
        Call(window, "ToggleSidebar");
        await Task.Delay(700);
        window.Width = 1040; window.Height = 680;
        await Task.Delay(900);
        Capture(window, outDir, "min-home");
        var lists = Field<List<PlaylistItem>>(window, "_discoverPlaylists");
        if (lists.Count > 0)
        {
            await (Task)Call(window, "OpenPlaylistAsync", lists[0], true, false)!;
            await Task.Delay(2600);
            Capture(window, outDir, "min-playlist");
            var lb = Field<ListBox>(window, "_trackList");
            int n = Field<List<TrackItem>>(window, "_currentTracks").Count;
            for (int i = 0; i < 18 && n > 0; i++) { lb.ScrollIntoView((i * 13) % n); await Task.Delay(45); }
            lb.ScrollIntoView(Math.Max(0, n - 1));
            await Task.Delay(300);
            Capture(window, outDir, "min-playlist-scrolled");
        }
        await (Task)Call(window, "ExecuteSearchAsync", "周杰伦")!;
        await Task.Delay(2200);
        Capture(window, outDir, "min-search");
        window.DebugShowSettings("lyrics");
        await Task.Delay(500);
        Capture(window, outDir, "lyrics-settings");
    }

    static ScrollViewer? FindScrollViewer(Control root)
    {
        if (root is ScrollViewer sv) return sv;
        if (root is Panel p) { foreach (var c in p.Children) { var f = FindScrollViewer(c); if (f != null) return f; } }
        if (root is Decorator d && d.Child is Control dc) return FindScrollViewer(dc);
        if (root is ContentControl cc && cc.Content is Control c2) return FindScrollViewer(c2);
        if (root is Border b && b.Child != null) return FindScrollViewer(b.Child);
        return null;
    }

    static async Task RunStress(MainWindow window, string outDir)
    {
        var lists = Field<List<PlaylistItem>>(window, "_discoverPlaylists");
        if (lists.Count == 0) { Log("stress: no playlists"); return; }
        await (Task)Call(window, "OpenPlaylistAsync", lists[0], true, false)!;
        await Task.Delay(2600);
        var mTrack = typeof(MainWindow).GetMethod("BuildTrackRow", Flags)!;
        var placeholder = mTrack.Invoke(window, new object?[] { null });
        Log("BuildTrackRow(null)=" + (placeholder != null ? placeholder.GetType().Name : "null"));
        var mQueue = typeof(MainWindow).GetMethod("BuildQueueRow", Flags)!;
        var queuePlaceholder = mQueue.Invoke(window, new object?[] { null, new List<TrackItem>() });
        Log("BuildQueueRow(null)=" + (queuePlaceholder != null ? queuePlaceholder.GetType().Name : "null"));
        var lb = Field<ListBox>(window, "_trackList");
        var sv = FindScrollViewer(lb);
        Log("trackList scrollViewer=" + (sv != null) + " tracks=" + Field<List<TrackItem>>(window, "_currentTracks").Count);
        if (sv != null)
        {
            for (int round = 0; round < 16; round++)
            {
                sv.Offset = new Vector(0, (round % 4) * 1800 + 600);
                await Task.Delay(50);
                sv.Offset = new Vector(0, 0);
                await Task.Delay(35);
            }
        }
        var fb = Field<TextBox>(window, "_filterBox");
        fb.Text = "童话";
        await Task.Delay(500);
        Log("filtered count=" + Field<List<TrackItem>>(window, "_currentTracks").Count);
        Capture(window, outDir, "stress-filtered");
        fb.Text = "";
        await Task.Delay(500);
        Call(window, "NavigateBack");
        await Task.Delay(500);
        Capture(window, outDir, "stress-back");
        Log("stress ok activeView=" + Field<string>(window, "_activeViewKey") + " tracks=" + Field<List<TrackItem>>(window, "_allTracksInView").Count);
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
