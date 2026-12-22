using System.Collections;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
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
                    else if (mode == "verify") await RunVerify(window, outDir);
                    else if (mode == "toggles") await RunToggles(window, outDir);
                    else if (mode == "themes") await RunThemes(window, outDir);
                    else if (mode == "improvements") await RunImprovements(window, outDir);
                    else if (mode == "mainstream") await RunMainstream(window, outDir);
                    else if (mode == "audit") await RunAudit(window, outDir);
                    else if (mode == "extras") await RunExtras(window, outDir);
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

    static Button? FindButtonByTip(Control root, string tip)
    {
        if (root is Button b && ToolTip.GetTip(b) as string == tip) return b;
        if (root is Panel p) { foreach (var c in p.Children) { var f = FindButtonByTip(c, tip); if (f != null) return f; } }
        if (root is Decorator d && d.Child is Control dc) { var f = FindButtonByTip(dc, tip); if (f != null) return f; }
        if (root is ContentControl cc && cc.Content is Control c2) { var f = FindButtonByTip(c2, tip); if (f != null) return f; }
        if (root is Border br && br.Child != null) return FindButtonByTip(br.Child, tip);
        return null;
    }

    static string TextOf(Control c)
    {
        if (c is TextBlock tb) return tb.Text ?? "";
        if (c is Panel p) return string.Join("", p.Children.Select(TextOf));
        if (c is Decorator d && d.Child is Control dc) return TextOf(dc);
        if (c is ContentControl cc && cc.Content is Control c2) return TextOf(c2);
        if (c is Border br && br.Child != null) return TextOf(br.Child);
        return "";
    }

    static Button? FindButtonByText(Control root, string text)
    {
        if (root is Button b && TextOf(b).Contains(text)) return b;
        if (root is Panel p) { foreach (var c in p.Children) { var f = FindButtonByText(c, text); if (f != null) return f; } }
        if (root is Decorator d && d.Child is Control dc) { var f = FindButtonByText(dc, text); if (f != null) return f; }
        if (root is ContentControl cc && cc.Content is Control c2) { var f = FindButtonByText(c2, text); if (f != null) return f; }
        if (root is Border br && br.Child != null) return FindButtonByText(br.Child, text);
        return null;
    }

    static double LayerTranslateY(Control? layer) =>
        layer?.RenderTransform is Avalonia.Media.TranslateTransform t ? t.Y : 0;

    static void LogAlignment(MainWindow window)
    {
        var host = Field<Border>(window, "_playerHost");
        var prog = Field<Slider>(window, "_progressSlider");
        var vol = Field<Slider>(window, "_volumeSlider");
        var cur = Field<TextBlock>(window, "_timeCurrentText");
        var tot = Field<TextBlock>(window, "_timeTotalText");
        var cover = Field<Control>(window, "_miniCover");
        var title = Field<TextBlock>(window, "_miniTitle");
        var root = (Control)window.Content!;
        void LogC(string name, Control? c)
        {
            if (c == null) { Log("align " + name + "=null"); return; }
            var pt = c.TranslatePoint(new Point(0, 0), root) ?? new Point(0, 0);
            Log($"align {name}: x={pt.X:F1} y={pt.Y:F1} w={c.Bounds.Width:F1} h={c.Bounds.Height:F1} cy={pt.Y + c.Bounds.Height / 2:F1} cx={pt.X + c.Bounds.Width / 2:F1}");
        }
        LogC("playerHost", host);
        LogC("progressSlider", prog);
        LogC("timeCurrent", cur);
        LogC("timeTotal", tot);
        LogC("volumeSlider", vol);
        LogC("miniCover", cover);
        LogC("miniTitle", title);
        if (host.Bounds.Width > 0)
        {
            var hpt = host.TranslatePoint(new Point(0, 0), root) ?? new Point(0, 0);
            Log($"align playerHost centerX={hpt.X + host.Bounds.Width / 2:F1} centerY={hpt.Y + host.Bounds.Height / 2:F1}");
            if (prog != null && cur != null && tot != null && vol != null)
            {
                var p = prog.TranslatePoint(new Point(0, 0), root)!.Value;
                var c = cur.TranslatePoint(new Point(0, 0), root)!.Value;
                var t2 = tot.TranslatePoint(new Point(0, 0), root)!.Value;
                var v = vol.TranslatePoint(new Point(0, 0), root)!.Value;
                Log($"align delta progress-row: timeCur={((p.Y + prog.Bounds.Height / 2) - (c.Y + cur.Bounds.Height / 2)):F2} timeTotal={((p.Y + prog.Bounds.Height / 2) - (t2.Y + tot.Bounds.Height / 2)):F2} progressCenterXOffset={(p.X + prog.Bounds.Width / 2) - (hpt.X + host.Bounds.Width / 2):F2}");
                var q = FindButtonByTip(host, "切换播放音质");
                var qb = FindButtonByTip(host, "播放队列");
                var mb = FindButtonByTip(host, "静音") ?? FindButtonByTip(host, "取消静音");
                LogC("qualityBtn", q);
                LogC("muteBtn", mb);
                LogC("queueBtn", qb);
            }
        }
    }

    static async Task RunVerify(MainWindow window, string outDir)
    {
        await Task.Delay(800);
        LogAlignment(window);
        Capture(window, outDir, "verify-home");
        var host = Field<Border>(window, "_playerHost");
        var coverBtn = FindButtonByTip(host, "点击专辑封面进入歌词页");
        Log("cover button found=" + (coverBtn != null));
        if (coverBtn == null) return;
        var clickPt = coverBtn.TranslatePoint(new Point(coverBtn.Bounds.Width / 2, coverBtn.Bounds.Height / 2), window) ?? new Point(0, 0);
        window.MouseMove(clickPt, RawInputModifiers.None);
        await Task.Delay(60);
        Capture(window, outDir, "verify-cover-hover");
        window.MouseDown(clickPt, MouseButton.Left, RawInputModifiers.None);
        await Task.Delay(30);
        window.MouseUp(clickPt, MouseButton.Left, RawInputModifiers.None);
        await Task.Delay(30);
        bool open = Field<bool>(window, "_isLyricsOpen");
        var layer = Field<Control?>(window, "_immersiveLayer");
        Log($"after real mouse click on cover ({clickPt.X:F1},{clickPt.Y:F1}): open={open} layer={(layer != null)} opacity={layer?.Opacity:F2} translateY={LayerTranslateY(layer):F1} (hostH={Field<Grid>(window, "_immersiveHost").Bounds.Height:F1})");
        if (!open) { coverBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(30); open = Field<bool>(window, "_isLyricsOpen"); layer = Field<Control?>(window, "_immersiveLayer"); Log($"fallback RaiseEvent: open={open} translateY={LayerTranslateY(layer):F1}"); }
        await Task.Delay(120);
        var layer2 = Field<Control?>(window, "_immersiveLayer");
        Log($"mid open anim: opacity={layer2?.Opacity:F2} translateY={LayerTranslateY(layer2):F1} transform={(layer2?.RenderTransform != null)}");
        Capture(window, outDir, "verify-lyrics-mid");
        await Task.Delay(500);
        var layer3 = Field<Control?>(window, "_immersiveLayer");
        Log($"after open anim: opacity={layer3?.Opacity:F2} translateY={LayerTranslateY(layer3):F1} transform={(layer3?.RenderTransform != null)} hostVisible={Field<Grid>(window, "_immersiveHost").IsVisible}");
        Capture(window, outDir, "verify-lyrics-open");
        // close via the top-left "收起歌词" button to exercise the real UI path
        var hostGrid = Field<Grid>(window, "_immersiveHost");
        var closeBtn = FindButtonByText(hostGrid, "收起歌词");
        Log("close button found=" + (closeBtn != null));
        if (closeBtn != null) closeBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(30);
        Log($"after close click: open={Field<bool>(window, "_isLyricsOpen")} hostVisible={hostGrid.IsVisible} children={hostGrid.Children.Count} hitTest={hostGrid.IsHitTestVisible} translateY={LayerTranslateY(hostGrid.Children.Count > 0 ? hostGrid.Children[0] as Control : null):F1}");
        await Task.Delay(120);
        Log($"mid close anim: children={hostGrid.Children.Count} translateY={LayerTranslateY(hostGrid.Children.Count > 0 ? hostGrid.Children[0] as Control : null):F1}");
        Capture(window, outDir, "verify-lyrics-closing");
        await Task.Delay(240);
        Log($"after close anim: hostVisible={hostGrid.IsVisible} children={hostGrid.Children.Count} hitTest={hostGrid.IsHitTestVisible} open={Field<bool>(window, "_isLyricsOpen")}");
        Capture(window, outDir, "verify-home-after-close");
    }

    static Button? FindButtonByExactText(Control root, string text)
    {
        if (root is Button b && TextOf(b).Trim() == text) return b;
        if (root is Panel p) { foreach (var c in p.Children) { var f = FindButtonByExactText(c, text); if (f != null) return f; } }
        if (root is Decorator d && d.Child is Control dc) { var f = FindButtonByExactText(dc, text); if (f != null) return f; }
        if (root is ContentControl cc && cc.Content is Control c2) { var f = FindButtonByExactText(c2, text); if (f != null) return f; }
        if (root is Border br && br.Child != null) return FindButtonByExactText(br.Child, text);
        return null;
    }

    static bool HasText(Control root, string needle)
    {
        if (root is TextBlock tb && (tb.Text ?? "").Contains(needle)) return true;
        if (root is Panel p) { foreach (var c in p.Children) if (HasText(c, needle)) return true; return false; }
        if (root is Decorator d && d.Child is Control dc) return HasText(dc, needle);
        if (root is ContentControl cc && cc.Content is Control c2) return HasText(c2, needle);
        if (root is Border br && br.Child != null) return HasText(br.Child, needle);
        return false;
    }

    static async Task RunToggles(MainWindow window, string outDir)
    {
        await Task.Delay(700);
        var settings = Field<AppSettings>(window, "_settings");
        settings.ShowLyricsTranslation = true;
        settings.ShowLyricsRomaji = false;
        window.DebugLoadFakeTrack(false);
        var lrc = LrcParser.Parse(
            "[00:01.00]Hello world\n[00:04.00]Second line",
            "[00:01.00]你好世界\n[00:04.00]第二行",
            "[00:01.00]he-llo world\n[00:04.00]se-kon-do");
        typeof(MainWindow).GetField("_lyrics", Flags)!.SetValue(window, lrc);
        window.DebugShowLyrics();
        await Task.Delay(420);
        var host = Field<Grid>(window, "_immersiveHost");
        var transBtn = FindButtonByExactText(host, "译");
        var romaBtn = FindButtonByExactText(host, "音");
        string Bg(Button? b) => b?.Background is Avalonia.Media.ISolidColorBrush sb ? sb.Color.ToString() : "null";
        void LogState(string tag) => Log($"toggles {tag}: transSetting={settings.ShowLyricsTranslation} romaSetting={settings.ShowLyricsRomaji} transBg={Bg(transBtn)} transOp={transBtn?.Opacity:F2} romaBg={Bg(romaBtn)} romaOp={romaBtn?.Opacity:F2} transText={HasText(host, "你好世界")} romaText={HasText(host, "he-llo")} tipT={ToolTip.GetTip(transBtn!)} tipR={ToolTip.GetTip(romaBtn!)}");
        LogState("initial");
        Capture(window, outDir, "toggles-initial");
        transBtn!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(150);
        LogState("trans-off");
        Capture(window, outDir, "toggles-trans-off");
        transBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(150);
        LogState("trans-on");
        romaBtn!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(150);
        LogState("roma-on");
        Capture(window, outDir, "toggles-roma-on");
        romaBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(150);
        LogState("roma-off");
        // No-romaji lyrics + clicking romaji on should update button and show explanatory toast
        var plain = LrcParser.Parse("[00:01.00]晴天 - 周杰伦\n[00:04.00]故事的小黄花", "[00:01.00]Qing Tian\n[00:04.00]Story");
        typeof(MainWindow).GetField("_lyrics", Flags)!.SetValue(window, plain);
        Call(window, "RenderLyricsIntoHost");
        Call(window, "UpdateLyricsToggleButtons");
        await Task.Delay(120);
        LogState("plain-initial");
        romaBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(150);
        LogState("plain-roma-on");
        Log("toggles toast=" + ToastText(window));
        Capture(window, outDir, "toggles-plain-roma-on");
    }

    static async Task RunThemes(MainWindow window, string outDir)
    {
        await Task.Delay(500);
        foreach (var key in new[] { "AppleMusic", "AppleMusicDark", "Spotify", "SpotifyLight", "Dynamic", "WarmSand" })
        {
            window.DebugSetTheme(key);
            await Task.Delay(900);
            Capture(window, outDir, "theme-" + key + "-home");
            window.DebugShowSettings("appearance");
            await Task.Delay(300);
            Capture(window, outDir, "theme-" + key + "-settings");
            window.DebugCloseDialog();
            await Task.Delay(200);
        }
        // Lyrics page appearance for Apple Music dark and Spotify (pills, play button contrast)
        window.DebugSetTheme("Spotify");
        window.DebugLoadFakeTrack(true);
        await Task.Delay(420);
        Capture(window, outDir, "theme-Spotify-lyrics");
        window.DebugCloseDialog();
        Call(window, "CloseLyricsView");
        await Task.Delay(300);
        window.DebugSetTheme("AppleMusic");
        window.DebugLoadFakeTrack(true);
        await Task.Delay(420);
        Capture(window, outDir, "theme-AppleMusic-lyrics");
    }

    static async Task RunImprovements(MainWindow window, string outDir)
    {
        await Task.Delay(600);
        var settings = Field<AppSettings>(window, "_settings");
        // --- window bounds persistence ---
        window.Width = 1200; window.Height = 760;
        await Task.Delay(250);
        Call(window, "SaveSettings", true);
        Log($"bounds saved: w={settings.WindowWidth} h={settings.WindowHeight} left={settings.WindowLeft} top={settings.WindowTop}");
        window.Width = 1260; window.Height = 800;
        await Task.Delay(200);
        // --- lyrics offset ---
        window.DebugLoadFakeTrack(false);
        var find = typeof(MainWindow).GetMethod("FindActiveLyric", Flags)!;
        int idx0 = (int)find.Invoke(window, new object[] { TimeSpan.FromSeconds(20) })!;
        Call(window, "SetLyricsOffset", 5000);
        int idxAhead = (int)find.Invoke(window, new object[] { TimeSpan.FromSeconds(20) })!;
        Call(window, "SetLyricsOffset", -5000);
        int idxBehind = (int)find.Invoke(window, new object[] { TimeSpan.FromSeconds(20) })!;
        Log($"lyrics offset: base(20s)={idx0} ahead+5s={idxAhead} behind-5s={idxBehind} savedMs={settings.LyricsOffsetMs} toast={ToastText(window)}");
        Call(window, "SetLyricsOffset", 0);
        Log($"lyrics offset reset: idx={(int)find.Invoke(window, new object[] { TimeSpan.FromSeconds(20) })!} ms={settings.LyricsOffsetMs} toast={ToastText(window)}");
        // --- immersive auto-hide chrome ---
        window.DebugLoadFakeTrack(true);
        await Task.Delay(500);
        var topBar = Field<Grid?>(window, "_immersiveTopBar");
        var bottomBar = Field<Grid?>(window, "_immersiveBottomBar");
        Log($"chrome initial: topOpacity={topBar?.Opacity:F2} topHit={topBar?.IsHitTestVisible} bottomOpacity={bottomBar?.Opacity:F2}");
        Capture(window, outDir, "chrome-visible");
        await Task.Delay(4300);
        Log($"chrome after idle: topOpacity={topBar?.Opacity:F2} topHit={topBar?.IsHitTestVisible} bottomOpacity={bottomBar?.Opacity:F2} hidden={Field<bool>(window, "_immersiveChromeHidden")}");
        Capture(window, outDir, "chrome-hidden");
        window.MouseMove(new Point(640, 360), RawInputModifiers.None);
        await Task.Delay(350);
        Log($"chrome after mouse move: topOpacity={topBar?.Opacity:F2} topHit={topBar?.IsHitTestVisible} hidden={Field<bool>(window, "_immersiveChromeHidden")}");
        Capture(window, outDir, "chrome-revealed");
        // settings page updated with offset + auto-hide controls
        window.DebugShowSettings("lyrics");
        await Task.Delay(350);
        Capture(window, outDir, "lyrics-settings-improved");
    }

    static async Task RunMainstream(MainWindow window, string outDir)
    {
        await Task.Delay(600);
        var settings = Field<AppSettings>(window, "_settings");
        // --- queue append + clear upcoming ---
        var player = Field<AudioPlayerService>(window, "_player");
        var tracks = new List<TrackItem>
        {
            new() { Id = 101, Source = MusicSource.Local, ExternalId = "/tmp/a.wav", Name = "A", Artists = "X", DurationMs = 180000 },
            new() { Id = 102, Source = MusicSource.Local, ExternalId = "/tmp/b.wav", Name = "B", Artists = "X", DurationMs = 180000 },
            new() { Id = 103, Source = MusicSource.Local, ExternalId = "/tmp/c.wav", Name = "C", Artists = "X", DurationMs = 180000 },
        };
        player.SetQueueAndSelect(tracks, tracks[0]);
        var extra = new TrackItem { Id = 104, Source = MusicSource.Local, ExternalId = "/tmp/d.wav", Name = "D", Artists = "X", DurationMs = 180000 };
        player.AppendToQueue(new[] { extra });
        Log($"queue after append: count={player.Queue.Count} names={string.Join(",", player.Queue.Select(t => t.Name))}");
        window.DebugShowQueue();
        await Task.Delay(300);
        Capture(window, outDir, "queue-with-items");
        int cleared = player.ClearUpcoming();
        Call(window, "RenderQueue");
        await Task.Delay(200);
        Log($"queue after clear upcoming: cleared={cleared} count={player.Queue.Count} names={string.Join(",", player.Queue.Select(t => t.Name))}");
        Capture(window, outDir, "queue-cleared");
        Call(window, "ToggleQueue");
        await Task.Delay(200);
        // --- sleep timer ---
        window.DebugLoadFakeTrack(false);
        Call(window, "StartSleepTimer", 30);
        Log($"sleep 30m: status='{Call(window, "SleepTimerStatusText")}' minutes={Field<int>(window, "_sleepTimerMinutes")} endSet={Field<DateTime?>(window, "_sleepTimerEndUtc") != null}");
        Call(window, "SetSleepAtTrackEnd");
        Log($"sleep track-end: status='{Call(window, "SleepTimerStatusText")}' atEnd={Field<bool>(window, "_sleepAtTrackEnd")}");
        Call(window, "CancelSleepTimer");
        Log($"sleep cancelled: status='{Call(window, "SleepTimerStatusText")}' toast={ToastText(window)}");
        // Simulate 1-minute timer expiry (force end timestamp to the past, wait for tick)
        Call(window, "StartSleepTimer", 1);
        typeof(MainWindow).GetField("_sleepTimerEndUtc", Flags)!.SetValue(window, DateTime.UtcNow.AddMilliseconds(-100));
        await Task.Delay(900);
        Log($"sleep expired: endSet={Field<DateTime?>(window, "_sleepTimerEndUtc") != null} status='{Call(window, "SleepTimerStatusText")}' toast={ToastText(window)}");
        window.DebugShowSettings("playback");
        await Task.Delay(350);
        Capture(window, outDir, "playback-settings-sleep");
        window.DebugCloseDialog();
        await Task.Delay(200);
        // --- desktop lyrics romaji (immersive + classic) ---
        settings.ShowLyricsTranslation = true;
        settings.ShowLyricsRomaji = true;
        window.DebugLoadFakeTrack(false);
        var lrc = LrcParser.Parse(
            "[00:01.00]Hello world\n[00:04.00]Second line",
            "[00:01.00]你好世界\n[00:04.00]第二行",
            "[00:01.00]he-llo world\n[00:04.00]se-kon-do");
        typeof(MainWindow).GetField("_lyrics", Flags)!.SetValue(window, lrc);
        typeof(MainWindow).GetField("_activeLyric", Flags)!.SetValue(window, 0);
        Call(window, "RefreshDesktopLyrics");
        window.DebugShowDesktopLyrics();
        await Task.Delay(700);
        var dl = Field<Window>(window, "_desktopLyrics");
        Call(dl, "UpdateContent");
        await Task.Delay(150);
        Log($"desktop lyrics immersive romaji: roma={HasText(dl, "he-llo")} trans={HasText(dl, "你好世界")} ru={HasText(dl, "Second")}");
        Capture(dl, outDir, "desktop-lyrics-romaji");
        settings.DesktopLyricsStyle = "Classic";
        Call(dl, "ApplyStyleFromSettings");
        await Task.Delay(300);
        Log($"desktop lyrics classic combined: all={HasText(dl, "he-llo") && HasText(dl, "你好世界")}");
        Capture(dl, outDir, "desktop-lyrics-classic-romaji");
        settings.DesktopLyricsStyle = "Immersive";
        Call(dl, "ApplyStyleFromSettings");
    }

    static async Task RunAudit(MainWindow window, string outDir)
    {
        await Task.Delay(700);
        var settings = Field<AppSettings>(window, "_settings");
        // --- system auto theme mapping ---
        Log($"auto theme: Apple light={AppTheme.ResolveAutoTheme("AppleMusic", false)} dark={AppTheme.ResolveAutoTheme("AppleMusic", true)} | Spotify light={AppTheme.ResolveAutoTheme("Spotify", false)} dark={AppTheme.ResolveAutoTheme("Spotify", true)}");
        window.DebugSetFollowSystem(true, "Spotify");
        await Task.Delay(300);
        Log($"follow system: key={window.DebugEffectiveThemeKey()} current={AppTheme.Current.Key} family={settings.ThemeAutoFamily}");
        Capture(window, outDir, "audit-follow-system");
        window.DebugShowSettings("appearance");
        await Task.Delay(300);
        Capture(window, outDir, "audit-appearance-follow");
        window.DebugCloseDialog();
        window.DebugSetTheme("AppleMusic");
        await Task.Delay(300);
        // --- recent plays ---
        RecentPlayService.Clear();
        RecentPlayService.Record(new TrackItem { Id = 201, Source = MusicSource.Netease, Name = "晴天", Artists = "周杰伦", Album = "叶惠美", DurationMs = 269000, CoverUrl = "" }, DateTime.UtcNow.AddMinutes(-30));
        RecentPlayService.Record(new TrackItem { Id = 202, Source = MusicSource.Netease, Name = "故事的小黄花", Artists = "周杰伦", Album = "叶惠美", DurationMs = 240000, CoverUrl = "" }, DateTime.UtcNow.AddMinutes(-10));
        RecentPlayService.Record(new TrackItem { Id = 201, Source = MusicSource.Netease, Name = "晴天", Artists = "周杰伦", Album = "叶惠美", DurationMs = 269000, CoverUrl = "" }, DateTime.UtcNow);
        Call(window, "OpenRecentView", false);
        await Task.Delay(350);
        var recentTracks = Field<List<TrackItem>>(window, "_allTracksInView");
        Log($"recent view: count={recentTracks.Count} first={recentTracks.FirstOrDefault()?.Name} active={Field<string>(window, "_activeViewKey")}");
        Capture(window, outDir, "audit-recent");
        RecentPlayService.Clear();
        Call(window, "OpenRecentView", false);
        await Task.Delay(200);
        Log($"recent cleared: count={Field<List<TrackItem>>(window, "_allTracksInView").Count}");
        // --- search history dropdown & categorized suggestions ---
        Call(window, "AddSearchHistory", "周杰伦");
        Call(window, "AddSearchHistory", "晴天");
        Call(window, "AddSearchHistory", "Taylor Swift");
        Field<TextBox>(window, "_searchBox").Focus();
        await Task.Delay(250);
        Call(window, "ShowSearchDropdown");
        Call(window, "RenderSearchDropdown", "", null);
        await Task.Delay(250);
        Capture(window, outDir, "audit-search-history");
        var suggest = new SearchSuggestResult
        {
            Keywords = { "周杰伦", "晴天" },
            Artists = { new ArtistSuggestion { Id = 6452, Name = "周杰伦", AvatarUrl = "" } },
            Songs = { new TrackItem { Id = 301, Source = MusicSource.Netease, Name = "晴天", Artists = "周杰伦", DurationMs = 269000 } }
        };
        Call(window, "RenderSearchDropdown", "周杰", suggest);
        await Task.Delay(250);
        Capture(window, outDir, "audit-search-suggest");
        Call(window, "HideSearchSuggest");
        Field<TextBox>(window, "_searchBox").Text = string.Empty;
        window.FocusManager?.ClearFocus();
        Log($"search history count={settings.SearchHistory.Count} items={string.Join(",", settings.SearchHistory)}");
        // --- shortcuts via real key events ---
        await (Task)Call(window, "NavigateNavAsync", "discover")!;
        await Task.Delay(180);
        window.KeyPressQwerty(PhysicalKey.Digit2, RawInputModifiers.Meta);
        await Task.Delay(250);
        Log($"shortcut Cmd+2 view={Field<string>(window, "_activeViewKey")}");
        window.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.Meta);
        await Task.Delay(250);
        Log($"shortcut Cmd+3 view={Field<string>(window, "_activeViewKey")}");
        window.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.Meta);
        await Task.Delay(250);
        Log($"shortcut Cmd+1 view={Field<string>(window, "_activeViewKey")}");
        window.KeyPressQwerty(PhysicalKey.Comma, RawInputModifiers.Meta);
        await Task.Delay(250);
        Log($"shortcut Cmd+, settingsOpen={Field<bool>(window, "_isSettingsOpen")}");
        window.DebugCloseDialog();
        await Task.Delay(150);
        window.DebugLoadFakeTrack(false);
        window.FocusManager?.ClearFocus();
        Field<AudioPlayerService>(window, "_player").Seek(TimeSpan.FromSeconds(5));
        Log($"focus before shift: {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "null"}");
        window.KeyPress(Key.Right, RawInputModifiers.Shift, PhysicalKey.ArrowRight, null);
        await Task.Delay(150);
        Log($"shortcut Shift+Right toast={ToastText(window)} currentTrack={Field<TrackItem?>(window, "_currentTrack")?.Name}");
        Call(window, "SeekRelative", 5);
        await Task.Delay(100);
        Log($"direct SeekRelative toast={ToastText(window)}");
        // --- sleep timer indicator + custom settings page ---
        Call(window, "StartSleepTimer", 45);
        await Task.Delay(200);
        var ind = Field<Button?>(window, "_sleepIndicatorTopBtn");
        var indText = Field<TextBlock?>(window, "_sleepIndicatorText");
        Log($"sleep indicator: visible={ind?.IsVisible} text='{indText?.Text}' status='{Call(window, "SleepTimerStatusText")}'");
        Capture(window, outDir, "audit-sleep-indicator");
        window.DebugShowSettings("playback");
        await Task.Delay(300);
        Capture(window, outDir, "audit-playback-settings");
        window.DebugCloseDialog();
        Call(window, "CancelSleepTimer");
        await Task.Delay(150);
        Log($"sleep cancelled: indicatorVisible={ind?.IsVisible} status='{Call(window, "SleepTimerStatusText")}'");
    }

    static async Task RunExtras(MainWindow window, string outDir)
    {
        await Task.Delay(600);
        var settings = Field<AppSettings>(window, "_settings");
        var player = Field<AudioPlayerService>(window, "_player");
        // --- equalizer settings UI + application ---
        window.DebugShowSettings("playback");
        await Task.Delay(350);
        Capture(window, outDir, "extras-playback-top");
        // Scroll settings content to the equalizer section
        var dialogHost = Field<Grid>(window, "_dialogHost");
        var sv = FindAllScrollViewers(dialogHost).OrderByDescending(x => x.Bounds.Height).FirstOrDefault();
        if (sv != null) { sv.Offset = new Vector(0, 430); await Task.Delay(250); Capture(window, outDir, "extras-equalizer"); }
        window.DebugCloseDialog();
        player.SetEqualizer(EqualizerPresets.GetGains("Rock"));
        settings.EqualizerPreset = "Rock";
        settings.EqualizerGains = EqualizerPresets.GetGains("Rock").Select(g => (double)g).ToArray();
        Call(window, "SaveSettings", true);
        Log($"equalizer: preset={settings.EqualizerPreset} gains={string.Join(",", EqualizerPresets.GetGains(settings.EqualizerPreset, settings.EqualizerGains))}");
        player.SetEqualizer(EqualizerPresets.GetGains("Off"));
        settings.EqualizerPreset = "Off";
        Call(window, "SaveSettings", true);
        // --- lyrics personalization ---
        window.DebugLoadFakeTrack(true);
        settings.LyricsFontScale = 1.25;
        settings.LyricsBackgroundStyle = "Black";
        Call(window, "RenderImmersive");
        await Task.Delay(400);
        Capture(window, outDir, "extras-lyrics-black-large");
        settings.LyricsFontScale = 1.0;
        settings.LyricsBackgroundStyle = "Soft";
        Call(window, "RenderImmersive");
        await Task.Delay(400);
        Capture(window, outDir, "extras-lyrics-soft");
        settings.LyricsBackgroundStyle = "Cinematic";
        Call(window, "RenderImmersive");
        Call(window, "CloseLyricsView");
        await Task.Delay(320);
        // --- desktop lyrics light card + lock ---
        settings.DesktopLyricsColorTheme = "Light";
        settings.DesktopLyricsPositionLocked = true;
        settings.ShowLyricsTranslation = true;
        settings.ShowLyricsRomaji = false;
        var lrc = LrcParser.Parse("[00:01.00]Hello world\n[00:04.00]Second line", "[00:01.00]你好世界\n[00:04.00]第二行");
        typeof(MainWindow).GetField("_lyrics", Flags)!.SetValue(window, lrc);
        typeof(MainWindow).GetField("_activeLyric", Flags)!.SetValue(window, 0);
        window.DebugShowDesktopLyrics();
        await Task.Delay(700);
        var dl = Field<Window>(window, "_desktopLyrics");
        Call(dl, "ApplyStyleFromSettings");
        Call(dl, "UpdateContent");
        await Task.Delay(250);
        Capture(dl, outDir, "extras-desktop-light");
        settings.DesktopLyricsColorTheme = "Theme";
        Call(dl, "ApplyStyleFromSettings");
        await Task.Delay(250);
        Capture(dl, outDir, "extras-desktop-theme");
        settings.DesktopLyricsColorTheme = "Dark";
        settings.DesktopLyricsPositionLocked = false;
        Call(dl, "ApplyStyleFromSettings");
        // --- mini player ---
        window.DebugShowMiniPlayer();
        await Task.Delay(700);
        var mini = Field<Window?>(window, "_miniPlayer");
        Log($"mini player: visible={mini?.IsVisible} size={mini?.Bounds.Width:0}x{mini?.Bounds.Height:0}");
        Capture(mini!, outDir, "extras-mini-player");
        window.MiniNext();
        await Task.Delay(250);
        Capture(mini!, outDir, "extras-mini-player-2");
        // theme change should refresh mini player
        window.DebugSetTheme("Spotify");
        await Task.Delay(450);
        Capture(mini!, outDir, "extras-mini-player-spotify");
        window.HideMiniPlayer();
        // --- custom accent ---
        settings.CustomAccent = "#FF7A45";
        Call(window, "ApplyThemeFromSettings");
        await Task.Delay(350);
        Log($"custom accent: current={AppTheme.Current.Accent} key={AppTheme.Current.Key}");
        Capture(window, outDir, "extras-custom-accent");
        window.DebugShowSettings("appearance");
        await Task.Delay(350);
        Capture(window, outDir, "extras-appearance-accent");
        window.DebugCloseDialog();
        settings.CustomAccent = string.Empty;
        Call(window, "ApplyThemeFromSettings");
    }

    static List<ScrollViewer> FindAllScrollViewers(Control root)
    {
        var list = new List<ScrollViewer>();
        void Walk(Control c)
        {
            if (c is ScrollViewer s) list.Add(s);
            if (c is Panel p) { foreach (var child in p.Children) Walk(child); }
            else if (c is Decorator d && d.Child is Control dc) Walk(dc);
            else if (c is ContentControl cc && cc.Content is Control c2) Walk(c2);
            else if (c is Border b && b.Child != null) Walk(b.Child);
        }
        Walk(root);
        return list;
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
        window.DebugSetTheme("AppleMusicDark");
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
