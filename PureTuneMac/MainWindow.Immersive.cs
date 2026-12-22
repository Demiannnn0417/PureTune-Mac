using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Controls.Documents;
using CloudLitePlayer.Models;
using PureTune.Mac.Controls;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    private ScrollViewer? _lyricsScroll;
    private StackPanel? _lyricsStack;
    private readonly List<Border> _lyricRows = new();
    private readonly List<TextBlock> _lyricMainTexts = new();
    private Border? _lyricsPlaceholder;
    private Button? _immPlayBtn;
    private Button? _immLikeBtn;
    private Button? _immFocusToggle;
    private Button? _immTransBtn;
    private Button? _immRomaBtn;
    private TextBlock? _immCurText;
    private TextBlock? _immTotalText;
    private Slider? _immProgress;
    private Slider? _immVolume;
    private Button? _immMuteBtn;
    private bool _immSyncingProgress;
    private TextBlock? _focusTitleText;
    private TextBlock? _focusArtistText;
    private SpectrumVisualizer? _spectrum;
    private Control? _immersiveLayer;
    private int _immersiveAnimGen;
    private bool _animateImmersiveOpen;
    private Grid? _immersiveTopBar;
    private Grid? _immersiveBottomBar;
    private DispatcherTimer? _immersiveChromeTimer;
    private DateTime _immersiveLastActivityUtc = DateTime.UtcNow;
    private bool _immersiveChromeHidden;
    private const double ImmersiveChromeIdleSeconds = 3.2;
    private readonly float[] _fftBuffer = new float[128];
    private readonly List<List<Run>?> _lyricWordRuns = new();
    private readonly List<List<byte>?> _lyricWordSteps = new();
    private static readonly IBrush[] WordActiveBrushes = BuildWordBrushes();

    private static IBrush[] BuildWordBrushes()
    {
        var brushes = new IBrush[17];
        for (int i = 0; i <= 16; i++)
        {
            byte alpha = (byte)(0x66 + (0xFF - 0x66) * i / 16);
            brushes[i] = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255));
        }
        return brushes;
    }

    private void ResetWordRunState()
    {
        _lyricWordRuns.Clear();
        _lyricWordSteps.Clear();
    }

    private void ToggleLyricsView()
    {
        if (_isLyricsOpen) CloseLyricsView();
        else OpenLyricsView();
    }

    private void OpenLyricsView()
    {
        if (_isLyricsOpen) return;
        HideSearchSuggest();
        _isLyricsOpen = true;
        _isCoverFocus = false;
        _animateImmersiveOpen = true;
        if (_isQueueOpen) ToggleQueue();
        RenderImmersive();
        UpdatePlayerBarVisuals();
        UpdateGlassTimers();
    }

    private void CloseLyricsView()
    {
        if (!_isLyricsOpen)
        {
            _immersiveHost.Children.Clear();
            _immersiveHost.IsVisible = false;
            _immersiveLayer = null;
            _immersiveTopBar = null;
            _immersiveBottomBar = null;
            _immersiveChromeHidden = false;
            return;
        }
        _isLyricsOpen = false;
        _isCoverFocus = false;
        _animateImmersiveOpen = false;
        int closeGen = ++_immersiveAnimGen;
        var layer = _immersiveLayer;
        _immersiveLayer = null;
        _immersiveHost.IsHitTestVisible = false;
        _lyricsStack = null;
        _lyricsScroll = null;
        _lyricRows.Clear();
        _lyricMainTexts.Clear();
        ResetWordRunState();
        _spectrum = null;
        _immPlayBtn = null; _immLikeBtn = null; _immFocusToggle = null; _immTransBtn = null; _immRomaBtn = null; _immProgress = null; _immVolume = null; _immMuteBtn = null;
        _immCurText = null; _immTotalText = null;
        _immersiveTopBar = null; _immersiveBottomBar = null; _immersiveChromeHidden = false;
        UpdatePlayerBarVisuals();
        RefreshTopBarButtons();
        UpdateGlassTimers();
        _glassDirty = true;
        if (layer != null) _ = AnimateImmersiveCloseAsync(layer, closeGen);
        else
        {
            _immersiveHost.Children.Clear();
            _immersiveHost.IsVisible = false;
            _immersiveHost.IsHitTestVisible = true;
        }
        if (_playerGlass != null)
            DispatcherTimer.RunOnce(() => CaptureGlassBackdrop(), TimeSpan.FromMilliseconds(180));
    }

    private double ImmersiveSlideHeight()
    {
        if (_immersiveHost.Bounds.Height > 1) return _immersiveHost.Bounds.Height;
        if (Bounds.Height > 1) return Bounds.Height;
        return 800;
    }

    private async Task AnimateImmersiveOpenAsync(Control layer, int generation)
    {
        // Entering lyrics: pull the whole page up from below the bottom edge of the window.
        var translate = new TranslateTransform(0, ImmersiveSlideHeight());
        layer.Opacity = 1;
        layer.RenderTransform = translate;
        var watch = Stopwatch.StartNew();
        const double durationMs = 340;
        while (true)
        {
            if (generation != _immersiveAnimGen) return;
            double t = Math.Clamp(watch.Elapsed.TotalMilliseconds / durationMs, 0, 1);
            double eased = 1 - Math.Pow(1 - t, 3); // cubic ease-out
            translate.Y = ImmersiveSlideHeight() * (1 - eased);
            if (t >= 1) break;
            await Task.Delay(15);
        }
        if (generation != _immersiveAnimGen) return;
        layer.RenderTransform = null;
    }

    private async Task AnimateImmersiveCloseAsync(Control layer, int generation)
    {
        // Closing lyrics: slide the page back down below the bottom edge, revealing the main page behind it.
        var translate = new TranslateTransform(0, 0);
        layer.Opacity = 1;
        layer.RenderTransform = translate;
        var watch = Stopwatch.StartNew();
        const double durationMs = 240;
        while (true)
        {
            if (generation != _immersiveAnimGen) return;
            double t = Math.Clamp(watch.Elapsed.TotalMilliseconds / durationMs, 0, 1);
            double eased = t * t * t; // cubic ease-in
            translate.Y = ImmersiveSlideHeight() * eased;
            if (t >= 1) break;
            await Task.Delay(15);
        }
        if (generation != _immersiveAnimGen || _isLyricsOpen) return;
        _immersiveHost.Children.Clear();
        _immersiveHost.IsVisible = false;
        _immersiveHost.IsHitTestVisible = true;
    }

    private void ToggleLyricsTranslation()
    {
        _settings.ShowLyricsTranslation = !_settings.ShowLyricsTranslation;
        SaveSettings();
        UpdateLyricsToggleButtons();
        RefreshLyricsDisplay();
        RefreshDesktopLyrics();
        NotifyIfLyricsAuxiliaryMissing(_settings.ShowLyricsTranslation, "trans");
    }

    private void ToggleLyricsRomaji()
    {
        _settings.ShowLyricsRomaji = !_settings.ShowLyricsRomaji;
        SaveSettings();
        UpdateLyricsToggleButtons();
        RefreshLyricsDisplay();
        RefreshDesktopLyrics();
        NotifyIfLyricsAuxiliaryMissing(_settings.ShowLyricsRomaji, "roma");
    }

    private void NotifyIfLyricsAuxiliaryMissing(bool enabled, string kind)
    {
        if (!enabled) return;
        if (_lyricsLoading) { ShowToast("歌词正在加载…", 1.6); return; }
        if (_lyrics.Count == 0) { ShowToast("当前歌曲暂无歌词", 2.0); return; }
        bool available = kind == "trans" ? _lyrics.Any(l => l.HasTranslation) : _lyrics.Any(l => l.HasRomaji);
        if (!available)
            ShowToast(kind == "trans" ? "当前歌词暂无翻译" : "当前歌词暂无音译 / 罗马音", 2.0);
    }

    /// <summary>Re-renders lyrics after toggling translation or romaji without recreating the whole page.</summary>
    private void RefreshLyricsDisplay()
    {
        if (!_isLyricsOpen) return;
        if (_isCoverFocus)
        {
            RenderImmersive();
            return;
        }
        RenderLyricsIntoHost();
        int idx = FindActiveLyric(_player.Position);
        _activeLyric = idx;
        SetActiveLyricVisual(idx, scrollToActive: true, smooth: false);
        UpdateLyricsToggleButtons();
    }

    private void UpdateLyricsToggleButtons()
    {
        bool hasTrans = _lyrics.Any(l => l.HasTranslation);
        bool hasRoma = _lyrics.Any(l => l.HasRomaji);
        UpdateLyricsToggleButton(_immTransBtn, _settings.ShowLyricsTranslation, hasTrans,
            _settings.ShowLyricsTranslation
                ? (hasTrans ? "歌词翻译：已开启 · 点击隐藏" : "歌词翻译：已开启 · 当前歌词暂无译文")
                : "歌词翻译：已关闭 · 点击显示");
        UpdateLyricsToggleButton(_immRomaBtn, _settings.ShowLyricsRomaji, hasRoma,
            _settings.ShowLyricsRomaji
                ? (hasRoma ? "音译 / 罗马音：已开启 · 点击隐藏" : "音译 / 罗马音：已开启 · 当前歌词暂无音译")
                : "音译 / 罗马音：已关闭 · 点击显示");
    }

    private static void UpdateLyricsToggleButton(Button? btn, bool active, bool available, string tip)
    {
        if (btn == null) return;
        var t = AppTheme.Current;
        btn.Background = active
            ? AppTheme.Brush(t.Accent)
            : AppTheme.Brush(AppTheme.C("#24FFFFFF"));
        Ui.RecolorContent(btn.Content as Control, active
            ? AppTheme.Brush(t.OnAccent)
            : AppTheme.Brush(AppTheme.C("#E6FFFFFF")));
        btn.Opacity = available ? 1.0 : (active ? 0.72 : 0.55);
        ToolTip.SetTip(btn, tip);
    }

    private void EnsureImmersiveChromeTimer()
    {
        if (_immersiveChromeTimer != null) return;
        _immersiveChromeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _immersiveChromeTimer.Tick += (_, _) => TickImmersiveChromeAutoHide();
        _immersiveChromeTimer.Start();
    }

    private bool ShouldAutoHideImmersiveChrome() =>
        _isLyricsOpen && _settings.AutoHideImmersiveControls &&
        (_isCoverFocus ? _settings.AutoHideOnCoverFocusPage : _settings.AutoHideOnLyricsPage) &&
        !_dialogHost.IsVisible;

    private void NotifyImmersiveChromeActivity()
    {
        if (!_isLyricsOpen) return;
        _immersiveLastActivityUtc = DateTime.UtcNow;
        if (_immersiveChromeHidden) ApplyImmersiveChromeVisibility(true);
    }

    private void ShowImmersiveChrome()
    {
        _immersiveLastActivityUtc = DateTime.UtcNow;
        if (_isLyricsOpen) ApplyImmersiveChromeVisibility(true);
    }

    private void ApplyImmersiveChromeVisibility(bool visible)
    {
        _immersiveChromeHidden = !visible;
        foreach (var bar in new[] { _immersiveTopBar, _immersiveBottomBar })
        {
            if (bar == null) continue;
            bar.Opacity = visible ? 1 : 0;
            bar.IsHitTestVisible = visible;
        }
    }

    private void TickImmersiveChromeAutoHide()
    {
        if (!_isLyricsOpen || _immersiveTopBar == null || _immersiveBottomBar == null) return;
        if (!ShouldAutoHideImmersiveChrome())
        {
            if (_immersiveChromeHidden) ApplyImmersiveChromeVisibility(true);
            return;
        }
        if (_immersiveChromeHidden) return;
        if (_immersiveTopBar.IsPointerOver || _immersiveBottomBar.IsPointerOver || _draggingProgress) return;
        if ((DateTime.UtcNow - _immersiveLastActivityUtc).TotalSeconds >= ImmersiveChromeIdleSeconds)
            ApplyImmersiveChromeVisibility(false);
    }

    internal void ShiftLyricsOffset(int deltaMs) => SetLyricsOffset(_settings.LyricsOffsetMs + deltaMs);

    internal void SetLyricsOffset(int offsetMs)
    {
        _settings.LyricsOffsetMs = Math.Clamp(offsetMs, -10000, 10000);
        SaveSettings();
        int idx = FindActiveLyric(_player.Position);
        _activeLyric = idx;
        if (_isLyricsOpen)
        {
            SetActiveLyricVisual(idx, scrollToActive: true, smooth: false);
            UpdateActiveWordProgress(_player.Position);
        }
        RefreshDesktopLyrics();
        ShowToast(LyricsOffsetLabel(_settings.LyricsOffsetMs), 1.8);
    }

    private static string LyricsOffsetLabel(int offsetMs) =>
        offsetMs == 0 ? "歌词偏移已重置（0 秒）" :
        offsetMs > 0 ? $"歌词已提前 {offsetMs / 1000.0:0.#} 秒" :
        $"歌词已延后 {-offsetMs / 1000.0:0.#} 秒";

    private void ToggleCoverFocus()
    {
        if (!_isLyricsOpen) return;
        _isCoverFocus = !_isCoverFocus;
        _animateImmersiveOpen = true;
        RenderImmersive();
    }

    private void ToggleFullscreen()
    {
        WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
    }

    private void UpdateImmersiveHeader()
    {
        // Track change re-renders the immersive layer through OnPlayerTrackChanged; these are live fallbacks.
        if (_focusTitleText != null && _currentTrack != null) _focusTitleText.Text = _currentTrack.Name;
        if (_focusArtistText != null && _currentTrack != null)
            _focusArtistText.Text = $"{_currentTrack.Artists}" + (string.IsNullOrWhiteSpace(_currentTrack.Album) ? string.Empty : $" — {_currentTrack.Album}");
    }

    private void UpdateImmersivePlayState()
    {
        if (_immPlayBtn != null)
            _immPlayBtn.Content = Ui.Icon(_player.IsPlaying ? Icons.Pause : Icons.Play, 24, Ui.B(AppTheme.Current.OnAccent));
        if (_immLikeBtn != null && _currentTrack != null)
        {
            bool liked = IsTrackLiked(_currentTrack);
            _immLikeBtn.Content = Ui.Icon(liked ? Icons.Heart : Icons.HeartOutline, 22, Ui.B(liked ? AppTheme.C("#FF5C7A") : Colors.White));
        }
    }

    private void UpdateImmersiveProgress(double pos, double dur)
    {
        if (_immCurText != null) _immCurText.Text = Ui.FormatDuration(TimeSpan.FromSeconds(pos));
        if (_immTotalText != null) _immTotalText.Text = Ui.FormatDuration(TimeSpan.FromSeconds(dur));
        if (_immProgress != null && !_immProgress.IsPointerOver)
        {
            _immSyncingProgress = true;
            if (Math.Abs(_immProgress.Maximum - Math.Max(1, dur)) > 0.05) _immProgress.Maximum = Math.Max(1, dur);
            _immProgress.Value = Math.Clamp(pos, 0, Math.Max(1, dur));
            _immSyncingProgress = false;
        }
    }

    private static void StyleDarkSlider(Slider slider, Color accent)
    {
        slider.Resources["SliderTrackValueFill"] = AppTheme.Brush(accent);
        slider.Resources["SliderTrackValueFillPointerOver"] = AppTheme.Brush(accent);
        slider.Resources["SliderTrackValueFillPressed"] = AppTheme.Brush(accent);
        slider.Resources["SliderTrackFill"] = AppTheme.Brush(AppTheme.C("#45FFFFFF"));
        slider.Resources["SliderTrackFillPointerOver"] = AppTheme.Brush(AppTheme.C("#55FFFFFF"));
        slider.Resources["SliderTrackFillPressed"] = AppTheme.Brush(AppTheme.C("#55FFFFFF"));
        slider.Resources["SliderThumbBackground"] = Brushes.White;
        slider.Resources["SliderThumbBackgroundPointerOver"] = Brushes.White;
        slider.Resources["SliderThumbBackgroundPressed"] = Brushes.White;
        slider.Resources["SliderThumbWidth"] = 12.0;
        slider.Resources["SliderThumbHeight"] = 12.0;
        slider.Resources["SliderHorizontalThumbWidth"] = 12.0;
        slider.Resources["SliderHorizontalThumbHeight"] = 12.0;
        slider.Resources["SliderThumbCornerRadius"] = new CornerRadius(6);
    }

    private Button GlassPill(string label, string? icon, bool active, Action click, string? tip = null, Color? accent = null)
    {
        var fg = active ? AppTheme.Brush(AppTheme.Current.OnAccent) : AppTheme.Brush(AppTheme.C("#E6FFFFFF"));
        var content = Ui.Row(6,
            icon != null ? Ui.Icon(icon, 15, fg) : null,
            Ui.Text(label, 12.5, FontWeight.SemiBold, fg));
        var bg = active ? AppTheme.Brush(accent ?? AppTheme.Current.Accent) : AppTheme.Brush(AppTheme.C("#24FFFFFF"));
        var btn = Ui.Btn(content, click, "pill", bg: bg, radius: 17, padding: new Thickness(13, 6), height: 34, tip: tip);
        btn.BorderBrush = AppTheme.Brush(AppTheme.C("#2EFFFFFF"));
        btn.BorderThickness = new Thickness(1);
        btn.VerticalAlignment = VerticalAlignment.Center;
        return btn;
    }

    private Button GlassIcon(string icon, string tip, Action click, bool active = false, double size = 36, double iconSize = 18)
    {
        var fg = active ? AppTheme.Brush(AppTheme.Current.OnAccent) : AppTheme.Brush(AppTheme.C("#E6FFFFFF"));
        var btn = Ui.Btn(Ui.Icon(icon, iconSize, fg), click, "pill",
            bg: AppTheme.Brush(active ? AppTheme.Current.Accent : AppTheme.C("#24FFFFFF")), radius: size / 2, width: size, height: size,
            padding: new Thickness(0), tip: tip);
        btn.BorderBrush = AppTheme.Brush(AppTheme.C("#2EFFFFFF"));
        btn.BorderThickness = new Thickness(1);
        btn.VerticalAlignment = VerticalAlignment.Center;
        return btn;
    }

    private void RenderImmersive()
    {
        int layerGen = ++_immersiveAnimGen;
        _immersiveHost.Children.Clear();
        _immersiveHost.IsVisible = _isLyricsOpen;
        _immersiveHost.IsHitTestVisible = true;
        _immersiveLayer = null;
        _immersiveTopBar = null;
        _immersiveBottomBar = null;
        _immersiveChromeHidden = false;
        _lyricsStack = null;
        _lyricsScroll = null;
        _lyricRows.Clear();
        _lyricMainTexts.Clear();
        ResetWordRunState();
        _spectrum = null;
        _lyricsPlaceholder = null;
        _immPlayBtn = null; _immLikeBtn = null; _immFocusToggle = null; _immTransBtn = null; _immRomaBtn = null; _immCurText = null; _immTotalText = null;
        _immProgress = null; _immVolume = null; _immMuteBtn = null; _focusTitleText = null; _focusArtistText = null;
        if (!_isLyricsOpen) return;

        var palette = AppTheme.Palette;
        Color p = AppTheme.FromRgb(palette.Primary);
        Color s = AppTheme.FromRgb(palette.Secondary);
        Color a = AppTheme.FromRgb(palette.Accent);
        Color deep = AppTheme.FromRgb(palette.DeepBase);
        // Immersive backdrop is always dark and tinted; style follows LyricsBackgroundStyle.
        string bgStyle = (_settings.LyricsBackgroundStyle ?? "Cinematic").Trim();
        Color top, bottom;
        double glowP, glowS, glowA;
        if (bgStyle.Equals("Black", StringComparison.OrdinalIgnoreCase))
        {
            top = AppTheme.C("#060608");
            bottom = AppTheme.C("#020203");
            glowP = 0.10; glowS = 0.08; glowA = 0.07;
        }
        else if (bgStyle.Equals("Soft", StringComparison.OrdinalIgnoreCase))
        {
            top = AppTheme.Mix(deep, AppTheme.C("#101018"), 0.55);
            bottom = AppTheme.Mix(AppTheme.Darken(p, 0.58), AppTheme.Darken(s, 0.62), 0.5);
            glowP = 0.24; glowS = 0.20; glowA = 0.14;
        }
        else
        {
            top = AppTheme.Mix(deep, AppTheme.C("#090A12"), 0.35);
            bottom = AppTheme.Mix(AppTheme.Darken(p, 0.45), AppTheme.Darken(s, 0.5), 0.45);
            glowP = 0.46; glowS = 0.42; glowA = 0.32;
        }
        var backdrop = new Grid
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(top, 0), new GradientStop(bottom, 0.62), new GradientStop(AppTheme.Mix(bottom, Colors.Black, 0.35), 1) }
            },
            ClipToBounds = true
        };
        AddGlow(backdrop, p, 760, -180, -220, glowP, HorizontalAlignment.Left, VerticalAlignment.Top);
        AddGlow(backdrop, s, 620, -100, -160, glowS, HorizontalAlignment.Right, VerticalAlignment.Bottom);
        AddGlow(backdrop, a, 460, -40, -80, glowA, HorizontalAlignment.Right, VerticalAlignment.Top);
        // Cinematic masthead gradient overlay
        backdrop.Children.Add(new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(AppTheme.C("#66000000"), 0), new GradientStop(AppTheme.C("#00000000"), 0.35), new GradientStop(AppTheme.C("#33000000"), 1) }
            },
            IsHitTestVisible = false
        });

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(34, 44, 34, 20) };

        // Top bar
        var topBar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), Height = 38 };
        var chromeFade = new Transitions { new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) } };
        topBar.Transitions = chromeFade;
        _immersiveTopBar = topBar;
        var topLeft = Ui.Row(8,
            GlassPill("收起歌词", Icons.Down, false, CloseLyricsView),
            _currentTrack != null ? Ui.Text(_currentTrack.Name, 13, FontWeight.SemiBold, AppTheme.Brush(AppTheme.C("#E6FFFFFF"))) : null);
        topBar.Children.Add(topLeft);
        var topCenter = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        topBar.Children.Add(topCenter);

        _immTransBtn = GlassPill("译", null, _settings.ShowLyricsTranslation, ToggleLyricsTranslation, "显示 / 隐藏歌词翻译");
        _immRomaBtn = GlassPill("音", null, _settings.ShowLyricsRomaji, ToggleLyricsRomaji, "显示 / 隐藏音译 / 罗马音");
        _immFocusToggle = GlassPill(_isCoverFocus ? "歌词模式" : "封面模式", _isCoverFocus ? Icons.Lyrics : Icons.Album, false, ToggleCoverFocus,
            _isCoverFocus ? "返回歌词" : "进入纯享封面模式");
        var topRight = Ui.Row(8,
            GlassPill(_desktopLyrics?.IsVisible == true ? "桌面歌词 开" : "桌面歌词", Icons.Desktop, _desktopLyrics?.IsVisible == true, ToggleDesktopLyrics, "显示 / 隐藏桌面悬浮歌词"),
            _immTransBtn,
            _immRomaBtn,
            _immFocusToggle,
            GlassIcon(WindowState == WindowState.FullScreen ? Icons.FullscreenExit : Icons.Fullscreen, "全屏 (F11)", ToggleFullscreen, size: 34, iconSize: 16));
        topRight.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(topRight, 2);
        topBar.Children.Add(topRight);
        UpdateLyricsToggleButtons();
        root.Children.Add(topBar);

        // Body
        Control body = _isCoverFocus || _currentTrack == null ? BuildCoverFocusBody() : BuildLyricsBody();
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        // Bottom hint / mini controls
        var bottomBar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), Height = 30 };
        bottomBar.Transitions = new Transitions { new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) } };
        _immersiveBottomBar = bottomBar;
        var hintLeft = Ui.Text("空格 播放/暂停  ·  ←/→ 切歌  ·  L 歌词  ·  F11 全屏", 11, fg: AppTheme.Brush(AppTheme.C("#80FFFFFF")));
        bottomBar.Children.Add(hintLeft);
        var bottomRight = Ui.Row(8, Ui.Text("PureTune Mac · 沉浸歌词", 11, fg: AppTheme.Brush(AppTheme.C("#66FFFFFF"))));
        bottomRight.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(bottomRight, 2);
        bottomBar.Children.Add(bottomRight);
        if (!_isCoverFocus)
        {
            // Compact transport strip centered at bottom of lyrics view
            var transport = Ui.Row(10,
                GlassIcon(Icons.Prev, "上一首", () => _ = PreviousTrackAsync(), size: 34, iconSize: 17),
                _immPlayBtn = Ui.Btn(Ui.Icon(_player.IsPlaying ? Icons.Pause : Icons.Play, 19, Ui.B(AppTheme.Current.OnAccent)), () => _ = TogglePlayPauseAsync(),
                    "pill", width: 42, height: 42, bg: AppTheme.Brush(AppTheme.C("#FFFFFFFF")), radius: 21, padding: new Thickness(0)),
                GlassIcon(Icons.Next, "下一首", () => _ = NextTrackAsync(), size: 34, iconSize: 17));
            // re-tint play icon because button background is translucent white (use regular play button accent instead)
            _immPlayBtn.Background = AppTheme.Brush(AppTheme.Current.Accent);
            _immPlayBtn.Content = Ui.Icon(_player.IsPlaying ? Icons.Pause : Icons.Play, 20, Ui.B(AppTheme.Current.OnAccent));
            transport.HorizontalAlignment = HorizontalAlignment.Center;
            bottomBar.Children.Add(transport);
        }
        Grid.SetRow(bottomBar, 2);
        root.Children.Add(bottomBar);

        var layer = new Grid();
        layer.Children.Add(backdrop);
        layer.Children.Add(root);
        _immersiveHost.Children.Add(layer);
        _immersiveLayer = layer;
        bool animateIn = _animateImmersiveOpen;
        _animateImmersiveOpen = false;
        if (animateIn) _ = AnimateImmersiveOpenAsync(layer, layerGen);

        if (!_isCoverFocus && _currentTrack != null)
        {
            RenderLyricsIntoHost();
            int idx = FindActiveLyric(_player.Position);
            _activeLyric = idx;
            SetActiveLyricVisual(idx, scrollToActive: true, smooth: false);
            UpdateSpectrumFrame();
        }
        UpdateImmersiveProgress(_player.Position.TotalSeconds, Math.Max(1, EffectiveDuration().TotalSeconds));
        _immersiveLastActivityUtc = DateTime.UtcNow;
        ApplyImmersiveChromeVisibility(true);
    }

    private static void AddGlow(Grid host, Color color, double size, double marginLeft, double marginTop, double opacity,
        HorizontalAlignment h, VerticalAlignment v)
    {
        var c = AppTheme.WithAlpha(color, opacity);
        var e = new Ellipse
        {
            Width = size, Height = size,
            HorizontalAlignment = h, VerticalAlignment = v,
            Margin = new Thickness(h == HorizontalAlignment.Left ? marginLeft : 0, v == VerticalAlignment.Top ? marginTop : 0,
                h == HorizontalAlignment.Right ? -marginLeft * 0.5 : 0, v == VerticalAlignment.Bottom ? -marginTop * 0.5 : 0),
            Fill = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(c, 0),
                    new GradientStop(AppTheme.WithAlpha(color, opacity * 0.45), 0.5),
                    new GradientStop(AppTheme.WithAlpha(color, 0), 1)
                }
            },
            IsHitTestVisible = false
        };
        host.Children.Add(e);
    }

    private Control BuildLyricsBody()
    {
        var track = _currentTrack;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("0.92*,1.08*"), ColumnSpacing = 26, Margin = new Thickness(16, 4, 8, 4) };

        // Left: cover + metadata
        var coverUrl = track?.CoverUrl ?? string.Empty;
        var cover = Ui.Cover(coverUrl, 320, 24, Icons.Note);
        cover.HorizontalAlignment = HorizontalAlignment.Center;
        cover.Cursor = new Cursor(StandardCursorType.Hand);
        cover.BoxShadow = Ui.Shadow(150, 46, 22);
        ToolTip.SetTip(cover, "点击进入纯享封面模式");
        cover.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(cover).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed && _isLyricsOpen && !_isCoverFocus)
                ToggleCoverFocus();
        };
        var title = Ui.Text(track?.Name ?? "还没有播放歌曲", 22, FontWeight.Bold, Brushes.White, wrap: true, maxLines: 2, align: TextAlignment.Center, lineHeight: 28);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.MaxWidth = 420;
        var artist = Ui.Text(track == null ? "选择一首歌开始沉浸聆听" : (string.IsNullOrWhiteSpace(track.Artists) ? "未知歌手" : track.Artists), 14, FontWeight.Medium,
            AppTheme.Brush(AppTheme.C("#BFFFFFFF")), wrap: true, maxLines: 1, align: TextAlignment.Center);
        artist.HorizontalAlignment = HorizontalAlignment.Center;
        var album = Ui.Text(track == null || string.IsNullOrWhiteSpace(track.Album) ? string.Empty : track.Album, 12,
            fg: AppTheme.Brush(AppTheme.C("#80FFFFFF")), align: TextAlignment.Center, wrap: true, maxLines: 1);
        album.HorizontalAlignment = HorizontalAlignment.Center;
        var meta = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        meta.Children.Add(title);
        meta.Children.Add(artist);
        meta.Children.Add(album);

        var left = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        left.Children.Add(cover);
        left.Children.Add(meta);
        grid.Children.Add(left);

        // Right: synced lyrics
        _lyricsStack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2, Margin = new Thickness(0, 30, 0, 30) };
        _lyricsScroll = new ScrollViewer
        {
            Content = _lyricsStack,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Margin = new Thickness(4, 12, 0, _settings.EnableLyricsVisualizer ? 76 : 8),
            IsHitTestVisible = true
        };
        _lyricsPlaceholder = new Border
        {
            IsVisible = _lyrics.Count == 0,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Text(_currentTrack == null ? "选择一首歌曲，歌词会显示在这里" : (_lyricsLoading ? "正在加载歌词…" : "暂时没有这首歌曲的歌词"),
                15, FontWeight.Medium, AppTheme.Brush(AppTheme.C("#99FFFFFF")), wrap: true, maxLines: 2, align: TextAlignment.Center)
        };
        var right = new Grid();
        right.Children.Add(_lyricsScroll);
        right.Children.Add(_lyricsPlaceholder);
        if (_settings.EnableLyricsVisualizer)
        {
            _spectrum = new SpectrumVisualizer
            {
                Height = 92, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(8, 0, 18, 18), IsHitTestVisible = false, Opacity = 0.92
            };
            _spectrum.SetColors(AppTheme.FromRgb(AppTheme.Palette.Accent), AppTheme.FromRgb(AppTheme.Palette.Primary));
            right.Children.Add(_spectrum);
        }
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return grid;
    }

    private double LyricFontScale => Math.Clamp(_settings.LyricsFontScale <= 0 ? 1.0 : _settings.LyricsFontScale, 0.85, 1.30);

    private void RenderLyricsIntoHost()
    {
        if (_lyricsStack == null) return;
        _lyricsStack.Children.Clear();
        _lyricRows.Clear();
        _lyricMainTexts.Clear();
        ResetWordRunState();
        var showTrans = _settings.ShowLyricsTranslation;
        var showRoma = _settings.ShowLyricsRomaji;
        double scale = LyricFontScale;
        if (_lyricsPlaceholder != null)
        {
            _lyricsPlaceholder.IsVisible = _lyrics.Count == 0;
            if (_lyricsPlaceholder.Child is TextBlock tb)
                tb.Text = _currentTrack == null ? "选择一首歌曲，歌词会显示在这里" : (_lyricsLoading ? "正在加载歌词…" : "暂时没有这首歌曲的歌词");
        }
        if (_lyrics.Count == 0) { _activeLyric = -1; return; }

        for (int i = 0; i < _lyrics.Count; i++)
        {
            var line = _lyrics[i];
            var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 3 };
            var main = new TextBlock
            {
                FontSize = 19 * scale, FontWeight = FontWeight.Medium,
                Foreground = AppTheme.Brush(AppTheme.C("#70FFFFFF")),
                TextWrapping = TextWrapping.Wrap, LineHeight = 28 * scale
            };
            List<Run>? wordRuns = null;
            List<byte>? wordSteps = null;
            if (_settings.EnableWordByWordLyrics && line.Words.Count > 1)
            {
                wordRuns = new List<Run>(line.Words.Count);
                wordSteps = new List<byte>(line.Words.Count);
                foreach (var word in line.Words)
                {
                    var run = new Run(string.IsNullOrEmpty(word.Text) ? " " : word.Text)
                    {
                        Foreground = AppTheme.Brush(AppTheme.C("#70FFFFFF"))
                    };
                    wordRuns.Add(run);
                    wordSteps.Add(0);
                    main.Inlines!.Add(run);
                }
            }
            else
            {
                main.Text = string.IsNullOrWhiteSpace(line.Text) ? "♪" : line.Text;
            }
            _lyricWordRuns.Add(wordRuns);
            _lyricWordSteps.Add(wordSteps);
            stack.Children.Add(main);
            if (showTrans && line.HasTranslation)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = line.Translation, FontSize = 13.5 * scale, FontWeight = FontWeight.Medium,
                    Foreground = AppTheme.Brush(AppTheme.C("#8CFFFFFF")), TextWrapping = TextWrapping.Wrap, LineHeight = 20 * scale
                });
            }
            if (showRoma && line.HasRomaji)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = line.Romaji, FontSize = 12.5 * scale, FontStyle = FontStyle.Italic,
                    Foreground = AppTheme.Brush(AppTheme.C("#70FFFFFF")), TextWrapping = TextWrapping.Wrap, LineHeight = 19 * scale
                });
            }
            var row = new Border
            {
                Child = stack,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 9 * scale),
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 1),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            int lineIndex = i;
            row.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(row).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed) return;
                if (lineIndex >= 0 && lineIndex < _lyrics.Count)
                {
                    var seekTarget = _lyrics[lineIndex].Time - TimeSpan.FromMilliseconds(_settings.LyricsOffsetMs);
                    if (seekTarget < TimeSpan.Zero) seekTarget = TimeSpan.Zero;
                    _player.Seek(seekTarget);
                    _activeLyric = -1;
                    UpdateActiveLyric(seekTarget);
                }
            };
            _lyricRows.Add(row);
            _lyricMainTexts.Add(main);
            _lyricsStack.Children.Add(row);
        }
    }

    private void UpdateLyricsHighlight(TimeSpan pos)
    {
        int idx = FindActiveLyric(pos);
        SetActiveLyricVisual(idx, scrollToActive: true, smooth: true);
    }

    private void SetActiveLyricVisual(int idx, bool scrollToActive, bool smooth)
    {
        if (_lyricsStack == null || _lyrics.Count == 0) return;
        bool showTrans = _settings.ShowLyricsTranslation;
        double scale = LyricFontScale;
        for (int i = 0; i < _lyricRows.Count && i < _lyrics.Count; i++)
        {
            bool active = i == idx;
            bool near = Math.Abs(i - idx) <= 1;
            var row = _lyricRows[i];
            var main = _lyricMainTexts[i];
            row.Background = active ? AppTheme.Brush(AppTheme.C("#22FFFFFF")) : Brushes.Transparent;
            main.FontSize = (active ? 23 : (near ? 20 : 19)) * scale;
            main.FontWeight = active ? FontWeight.Bold : (near ? FontWeight.SemiBold : FontWeight.Medium);
            main.Foreground = active ? Brushes.White : AppTheme.Brush(near ? AppTheme.C("#B0FFFFFF") : AppTheme.C("#66FFFFFF"));
            if (i < _lyricWordRuns.Count && _lyricWordRuns[i] is { } runs)
            {
                var steps = _lyricWordSteps[i];
                if (!active)
                {
                    var inactive = AppTheme.Brush(near ? AppTheme.C("#B0FFFFFF") : AppTheme.C("#66FFFFFF"));
                    for (int w = 0; w < runs.Count; w++)
                    {
                        runs[w].Foreground = inactive;
                        if (steps != null) steps[w] = 0;
                    }
                }
                else
                {
                    var dim = AppTheme.Brush(AppTheme.C("#66FFFFFF"));
                    for (int w = 0; w < runs.Count; w++)
                    {
                        runs[w].Foreground = dim;
                        if (steps != null) steps[w] = 0;
                    }
                }
            }
            if (row.Child is StackPanel sp)
            {
                int child = 1;
                var line = _lyrics[i];
                if (showTrans && line.HasTranslation && child < sp.Children.Count && sp.Children[child] is TextBlock tr)
                {
                    tr.Foreground = active ? AppTheme.Brush(AppTheme.C("#F0FFFFFF")) : AppTheme.Brush(near ? AppTheme.C("#8CFFFFFF") : AppTheme.C("#4DFFFFFF"));
                    child++;
                }
                if (_settings.ShowLyricsRomaji && line.HasRomaji && child < sp.Children.Count && sp.Children[child] is TextBlock ro)
                    ro.Foreground = active ? AppTheme.Brush(AppTheme.C("#CCFFFFFF")) : AppTheme.Brush(AppTheme.C("#44FFFFFF"));
            }
        }
        if (idx >= 0 && idx < _layoutPosForWords()) UpdateActiveWordProgress(_player.Position);
        if (idx < 0 || idx >= _lyricRows.Count || _lyricsScroll == null) return;
        var targetRow = _lyricRows[idx];
        double? y = targetRow.TranslatePoint(new Point(0, 0), _lyricsStack)?.Y;
        if (y is not { } rowY) return;
        double viewport = _lyricsScroll.Viewport.Height;
        if (viewport <= 1) viewport = _lyricsScroll.Bounds.Height;
        double target = Math.Max(0, rowY + targetRow.Bounds.Height / 2 - viewport / 2);
        _lyricsScroll.Offset = new Vector(0, target);
    }

    private int _layoutPosForWords() => _lyricRows.Count;

    /// <summary>Updates per-word karaoke colors for the active lyric line (YRC words or fallback tokens).</summary>
    private void UpdateActiveWordProgress(TimeSpan pos)
    {
        if (!_settings.EnableWordByWordLyrics || _activeLyric < 0 || _activeLyric >= _lyrics.Count) return;
        if (_activeLyric >= _lyricWordRuns.Count || _lyricWordRuns[_activeLyric] is not { } runs || runs.Count == 0) return;
        var words = _lyrics[_activeLyric].Words;
        var steps = _lyricWordSteps[_activeLyric];
        if (words.Count == 0 || steps == null) return;
        int count = Math.Min(words.Count, runs.Count);
        double posMs = (pos + TimeSpan.FromMilliseconds(_settings.LyricsOffsetMs)).TotalMilliseconds;
        for (int i = 0; i < count; i++)
        {
            double startMs = words[i].Start.TotalMilliseconds;
            double durMs = Math.Max(60.0, words[i].Duration.TotalMilliseconds);
            double t = (posMs - startMs) / durMs;
            byte step = t <= 0 ? (byte)0 : (t >= 1 ? (byte)16 : (byte)Math.Round(t * 16));
            if (steps[i] == step && !(step == 0 && runs[i].Foreground != WordActiveBrushes[0])) continue;
            // Force the initial dim state once, then only update when the quantised step changes.
            if (step == 0 && steps[i] == 0 && runs[i].Foreground == WordActiveBrushes[0]) continue;
            steps[i] = step;
            runs[i].Foreground = WordActiveBrushes[step];
        }
    }

    private void UpdateSpectrumFrame()
    {
        if (_spectrum == null) return;
        bool hasFft = _player.TryGetSpectrum(_fftBuffer);
        _spectrum.Update(_fftBuffer, hasFft);
    }

    private Control BuildCoverFocusBody()
    {
        var t = AppTheme.Current;
        var track = _currentTrack;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var coverWrap = new Grid();
        var coverUrl = track?.CoverUrl ?? string.Empty;
        var aura = new Ellipse
        {
            Width = 420, Height = 420, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Fill = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative), RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(AppTheme.WithAlpha(AppTheme.FromRgb(AppTheme.Palette.Accent), 0.30), 0),
                    new GradientStop(AppTheme.WithAlpha(AppTheme.FromRgb(AppTheme.Palette.Primary), 0.0), 1)
                }
            },
            IsHitTestVisible = false
        };
        coverWrap.Children.Add(aura);
        var cover = Ui.Cover(coverUrl, 330, 26, Icons.Note);
        cover.HorizontalAlignment = HorizontalAlignment.Center;
        cover.VerticalAlignment = VerticalAlignment.Center;
        cover.Cursor = new Cursor(StandardCursorType.Hand);
        cover.BoxShadow = Ui.Shadow(170, 50, 24);
        ToolTip.SetTip(cover, "点击返回歌词");
        cover.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(cover).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed && _isLyricsOpen && _isCoverFocus)
                ToggleCoverFocus();
        };
        coverWrap.Children.Add(cover);
        stack.Children.Add(coverWrap);

        _focusTitleText = Ui.Text(track?.Name ?? "还没有播放歌曲", 25, FontWeight.Bold, Brushes.White, align: TextAlignment.Center, wrap: true, maxLines: 1);
        _focusTitleText.HorizontalAlignment = HorizontalAlignment.Center;
        _focusTitleText.Margin = new Thickness(0, 18, 0, 0);
        _focusTitleText.MaxWidth = 560;
        _focusArtistText = Ui.Text(track == null ? "选择一首歌曲开始聆听" : $"{track.Artists}" + (string.IsNullOrWhiteSpace(track.Album) ? string.Empty : $" — {track.Album}"),
            13.5, FontWeight.Medium, AppTheme.Brush(AppTheme.C("#BFFFFFFF")), align: TextAlignment.Center, wrap: true, maxLines: 1);
        _focusArtistText.HorizontalAlignment = HorizontalAlignment.Center;
        _focusArtistText.Margin = new Thickness(0, 7, 0, 0);
        _focusArtistText.MaxWidth = 560;
        stack.Children.Add(_focusTitleText);
        stack.Children.Add(_focusArtistText);

        // Progress
        double dur = Math.Max(1, EffectiveDuration().TotalSeconds);
        double pos = Math.Clamp(_player.Position.TotalSeconds, 0, dur);
        _immCurText = Ui.Text(Ui.FormatDuration(TimeSpan.FromSeconds(pos)), 11.5, fg: AppTheme.Brush(AppTheme.C("#BFFFFFFF")));
        _immTotalText = Ui.Text(Ui.FormatDuration(TimeSpan.FromSeconds(dur)), 11.5, fg: AppTheme.Brush(AppTheme.C("#BFFFFFFF")));
        _immProgress = new Slider { Minimum = 0, Maximum = dur, Value = pos, Width = 430, Height = 18, VerticalAlignment = VerticalAlignment.Center };
        _immProgress.Classes.Add("compact");
        StyleDarkSlider(_immProgress, Colors.White);
        _immProgress.PointerPressed += (_, _) => _draggingProgress = true;
        _immProgress.PointerReleased += (_, _) =>
        {
            if (_draggingProgress)
            {
                _draggingProgress = false;
                _player.Seek(TimeSpan.FromSeconds(_immProgress.Value));
            }
        };
        _immProgress.ValueChanged += (_, e) =>
        {
            if (_immSyncingProgress) return;
            if (_immCurText != null) _immCurText.Text = Ui.FormatDuration(TimeSpan.FromSeconds(e.NewValue));
            if (!_draggingProgress) _player.Seek(TimeSpan.FromSeconds(e.NewValue));
        };
        var progress = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10, Width = 520, Margin = new Thickness(0, 22, 0, 0) };
        progress.Children.Add(_immCurText);
        Grid.SetColumn(_immProgress, 1);
        progress.Children.Add(_immProgress);
        Grid.SetColumn(_immTotalText, 2);
        progress.Children.Add(_immTotalText);
        stack.Children.Add(progress);

        // Controls
        _immLikeBtn = GlassIcon(IsTrackLiked(track ?? new TrackItem()) ? Icons.Heart : Icons.HeartOutline, "喜欢", () => _ = ToggleLikeCurrentAsync(), size: 42, iconSize: 21);
        _immLikeBtn.Background = TrackLikeBg(track);
        _immPlayBtn = Ui.Btn(Ui.Icon(_player.IsPlaying ? Icons.Pause : Icons.Play, 25, Ui.B(t.OnAccent)), () => _ = TogglePlayPauseAsync(),
            "pill", width: 60, height: 60, bg: AppTheme.Brush(t.Accent), radius: 30, padding: new Thickness(0));
        var controls = Ui.Row(16,
            GlassIcon(Icons.Prev, "上一首", () => _ = PreviousTrackAsync(), size: 44, iconSize: 24),
            _immPlayBtn,
            GlassIcon(Icons.Next, "下一首", () => _ = NextTrackAsync(), size: 44, iconSize: 24));
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        controls.Margin = new Thickness(0, 16, 0, 0);
        stack.Children.Add(controls);

        // Volume
        _immMuteBtn = GlassIcon(_player.IsMuted ? Icons.Mute : Icons.Volume, _player.IsMuted ? "取消静音" : "静音", ToggleMute, size: 32, iconSize: 17);
        _immVolume = new Slider { Minimum = 0, Maximum = 1, Value = _player.IsMuted ? 0 : _player.Volume, Width = 140, Height = 18, VerticalAlignment = VerticalAlignment.Center };
        _immVolume.Classes.Add("compact");
        StyleDarkSlider(_immVolume, Colors.White);
        _immVolume.ValueChanged += (_, e) =>
        {
            if (_player.IsMuted && e.NewValue > 0.001)
            {
                _player.IsMuted = false;
                _immMuteBtn.Content = Ui.Icon(Icons.Volume, 17, Brushes.White);
            }
            _player.Volume = e.NewValue;
            if (_volumeSlider != null)
            {
                _syncingVolume = true; _volumeSlider.Value = e.NewValue; _syncingVolume = false;
            }
            SaveSettings();
        };
        var volumeRow = Ui.Row(8, _immMuteBtn, _immVolume);
        volumeRow.HorizontalAlignment = HorizontalAlignment.Center;
        volumeRow.Margin = new Thickness(0, 14, 0, 0);
        stack.Children.Add(volumeRow);
        return stack;
    }

    private IBrush TrackLikeBg(TrackItem? track)
    {
        if (track != null && IsTrackLiked(track)) return AppTheme.Brush(AppTheme.C("#38FF5C7A"));
        return AppTheme.Brush(AppTheme.C("#24FFFFFF"));
    }
}
