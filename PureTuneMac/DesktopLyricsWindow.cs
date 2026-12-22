using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;

namespace PureTune.Mac;

/// <summary>Floating, always-on-top desktop lyrics strip (macOS replacement for the WPF WS_EX_TOOLWINDOW layer).</summary>
public sealed class DesktopLyricsWindow : Window
{
    private readonly MainWindow _owner;
    private readonly Border _panel;
    private readonly Grid _root;
    private TextBlock? _prevText, _currentText, _nextText, _transText, _romaText, _titleText;
    private bool _clickThrough;
    private bool _allowClose;
    private bool _positionInitialized;

    public DesktopLyricsWindow(MainWindow owner)
    {
        _owner = owner;
        Title = "PureTune Mac 桌面歌词";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        CanResize = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = owner.Settings.DesktopLyricsTopmost;

        _root = new Grid();
        _panel = new Border
        {
            CornerRadius = new CornerRadius(22),
            Padding = new Thickness(22, 12, 22, 14),
            ClipToBounds = true
        };
        _root.Children.Add(_panel);
        Content = _root;

        Closing += (_, e) =>
        {
            if (!_allowClose) { e.Cancel = true; Hide(); }
        };
        Opened += (_, _) => ApplyStyleFromSettings();
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    public void SetClickThrough(bool clickThrough)
    {
        _clickThrough = clickThrough;
        ApplyStyleFromSettings();
    }

    public void ResetPosition()
    {
        var area = Screens.Primary?.WorkingArea ?? new PixelRect(0, 0, 1440, 900);
        Position = new PixelPoint(area.X + Math.Max(0, (area.Width - (int)Width) / 2), area.Y + area.Height - (int)Height - 120);
    }

    public void ApplyStyleFromSettings()
    {
        var s = _owner.Settings;
        _clickThrough = s.DesktopLyricsClickThrough;
        bool immersive = !string.Equals(s.DesktopLyricsStyle, "Classic", StringComparison.OrdinalIgnoreCase);
        bool clickThrough = _clickThrough;
        double width = clickThrough ? 640 : (immersive ? Math.Max(360, s.DesktopLyricsImmersiveWidth) : Math.Max(520, s.DesktopLyricsWidth));
        double height = clickThrough ? 150 : (immersive ? Math.Max(170, s.DesktopLyricsImmersiveHeight) : 108);
        Width = width;
        Height = height;
        Topmost = s.DesktopLyricsTopmost;
        double opacity = Math.Clamp(s.DesktopLyricsOpacity, 0.25, 1.0);
        string colorScheme = string.Equals(s.DesktopLyricsColorTheme, "Light", StringComparison.OrdinalIgnoreCase) ? "Light"
            : string.Equals(s.DesktopLyricsColorTheme, "Theme", StringComparison.OrdinalIgnoreCase) ? "Theme" : "Dark";
        var appTheme = AppTheme.Current;
        bool lightCard = colorScheme == "Light" || (colorScheme == "Theme" && !appTheme.IsDark);
        Color textPrimary = lightCard ? AppTheme.C("#F01C1C1E") : Colors.White;
        Color titleColor = lightCard ? AppTheme.C("#991C1C1E") : AppTheme.C("#99FFFFFF");
        Color panelBg = colorScheme == "Light" ? AppTheme.C("#EBFFFFFF")
            : colorScheme == "Theme" ? (appTheme.IsDark ? AppTheme.Mix(appTheme.Card, AppTheme.C("#111114"), 0.25) : AppTheme.C("#F2FFFFFF"))
            : AppTheme.C("#D914141C");
        Color panelBorder = colorScheme == "Light" ? AppTheme.C("#26000000")
            : colorScheme == "Theme" ? AppTheme.WithAlpha(appTheme.Accent, 0.45)
            : AppTheme.C("#2EFFFFFF");

        if (!_positionInitialized)
        {
            _positionInitialized = true;
            if (s.DesktopLyricsLeft is { } left && s.DesktopLyricsTop is { } top)
            {
                Position = new PixelPoint((int)left, (int)top);
            }
            else
            {
                var area = Screens.Primary?.WorkingArea ?? new PixelRect(0, 0, 1440, 900);
                Position = new PixelPoint(area.X + Math.Max(0, (area.Width - (int)width) / 2), area.Y + area.Height - (int)height - 110);
            }
        }
        ClampPositionToScreens();

        _panel.Child = null;
        _prevText = _currentText = _nextText = _transText = _romaText = _titleText = null;

        if (clickThrough)
        {
            // Pure presentation: no background chrome or hit testing, only large translucent lyric lines.
            IsHitTestVisible = false;
            _panel.Background = Brushes.Transparent;
            _panel.BorderBrush = Brushes.Transparent;
            _panel.BorderThickness = new Thickness(0);
            _panel.Padding = new Thickness(8);
            _panel.Opacity = opacity;
            var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            _prevText = MakeLine(immersive ? 17 : 0, 0.36, Colors.White);
            _currentText = MakeLine(immersive ? s.DesktopLyricsImmersiveFontSize : s.DesktopLyricsFontSize, 1.0, Colors.White, bold: true, shadow: true);
            _romaText = MakeLine(immersive ? 12.5 : 0, 0.68, Colors.White, shadow: true);
            _transText = MakeLine(immersive ? 13 : 0, 0.8, Colors.White, shadow: true);
            _nextText = MakeLine(immersive ? 17 : 0, 0.4, Colors.White, shadow: true);
            if (immersive) stack.Children.Add(_prevText);
            stack.Children.Add(_currentText);
            if (immersive) stack.Children.Add(_romaText);
            if (immersive) stack.Children.Add(_transText);
            if (immersive) stack.Children.Add(_nextText);
            _panel.Child = stack;
        }
        else
        {
            IsHitTestVisible = true;
            _panel.Opacity = 1;
            _panel.Background = AppTheme.Brush(panelBg);
            _panel.BorderBrush = AppTheme.Brush(panelBorder);
            _panel.BorderThickness = new Thickness(1);
            _panel.Padding = new Thickness(20, 8, 16, 12);
            _panel.BoxShadow = Ui.Shadow(lightCard ? (byte)70 : (byte)140, 36, 12);
            bool positionLocked = s.DesktopLyricsPositionLocked;

            var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
            // Drag bar / chrome
            var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Height = 26 };
            _titleText = Ui.Text("桌面歌词 · 拖动可移动", 11, FontWeight.Medium, AppTheme.Brush(titleColor));
            bar.Children.Add(_titleText);
            var lockBtn = Ui.IconButton(_clickThrough ? Icons.Lock : Icons.Unlock, _clickThrough ? "已锁定（鼠标穿透）" : "锁定并启用鼠标穿透",
                () => { _clickThrough = !_clickThrough; _owner.Settings.DesktopLyricsClickThrough = _clickThrough; _owner.PersistDesktopLyricsSetting(); SetClickThrough(_clickThrough); }, 26, 14, AppTheme.WithAlpha(textPrimary, 0.8), AppTheme.C("#24FFFFFF"), 8);
            Grid.SetColumn(lockBtn, 1);
            bar.Children.Add(lockBtn);
            var closeBtn = Ui.IconButton(Icons.Close, "关闭桌面歌词", () => _owner.HideDesktopLyricsFromWindow(), 26, 14, AppTheme.WithAlpha(textPrimary, 0.8), AppTheme.C("#24FFFFFF"), 8);
            Grid.SetColumn(closeBtn, 2);
            bar.Children.Add(closeBtn);
            bar.PointerPressed += (_, e) =>
            {
                if (!_owner.Settings.DesktopLyricsPositionLocked && e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
            };
            bar.Cursor = new Cursor(positionLocked ? StandardCursorType.Arrow : StandardCursorType.SizeAll);
            layout.Children.Add(bar);

            var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            _prevText = MakeLine(immersive ? 15 : 0, 0.42, textPrimary);
            _currentText = MakeLine(immersive ? s.DesktopLyricsImmersiveFontSize : s.DesktopLyricsFontSize, 1.0, textPrimary, bold: immersive, center: !immersive);
            _romaText = MakeLine(immersive ? 12.5 : 0, 0.7, textPrimary);
            _transText = MakeLine(immersive ? 12.5 : 13, 0.78, textPrimary, center: !immersive);
            _nextText = MakeLine(immersive ? 15 : 0, 0.48, textPrimary);
            if (immersive)
            {
                _prevText.MaxLines = 1;
                _nextText.MaxLines = 1;
                stack.Children.Add(_prevText);
                stack.Children.Add(_currentText);
                stack.Children.Add(_romaText);
                stack.Children.Add(_transText);
                stack.Children.Add(_nextText);
            }
            else
            {
                stack.Children.Add(_currentText);
                stack.Children.Add(_transText);
            }
            Grid.SetRow(stack, 1);
            layout.Children.Add(stack);
            layout.HorizontalAlignment = HorizontalAlignment.Stretch;
            _panel.Child = layout;
            _panel.PointerPressed += (_, e) =>
            {
                if (!_owner.Settings.DesktopLyricsPositionLocked && e.GetCurrentPoint(_panel).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
            };
            _panel.Cursor = new Cursor(positionLocked ? StandardCursorType.Arrow : StandardCursorType.SizeAll);
        }

        UpdateContent();
        ApplyNativeClickThrough(clickThrough);
    }

    private void ClampPositionToScreens()
    {
        try
        {
            var screens = Screens?.All;
            if (screens == null || screens.Count == 0) return;
            var pos = Position;
            int w = (int)Math.Max(120, Width);
            int h = (int)Math.Max(60, Height);
            bool visible = screens.Any(sc =>
                pos.X + w > sc.Bounds.X + 40 && pos.X < sc.Bounds.Right - 40 &&
                pos.Y + h > sc.Bounds.Y + 20 && pos.Y < sc.Bounds.Bottom - 20);
            if (visible) return;
            var area = Screens?.Primary?.WorkingArea ?? screens[0].WorkingArea;
            Position = new PixelPoint(area.X + Math.Max(0, (area.Width - w) / 2), area.Y + Math.Max(0, area.Height - h - 110));
        }
        catch { }
    }

    private void ApplyNativeClickThrough(bool enabled)
    {
        if (Environment.GetEnvironmentVariable("PURETUNE_HEADLESS") == "1") return;
        try
        {
            var handle = TryGetPlatformHandle();
            if (handle == null) return;
            MacNative.SetClickThrough(handle.Handle, enabled);
            int kind = MacNative.DescribePlatformHandle(handle.Handle);
            DiagnosticLogger.Info("DesktopLyrics", $"Native click-through={(enabled ? 1 : 0)} handleKind={kind} descriptor={handle.HandleDescriptor}");
        }
        catch (Exception ex) { DiagnosticLogger.Warn("DesktopLyrics", ex.Message); }
    }

    private static TextBlock MakeLine(double fontSize, double opacity, Color color, bool bold = false, bool center = false, bool shadow = false)
    {
        var tb = new TextBlock
        {
            FontSize = fontSize > 0 ? fontSize : 1,
            FontWeight = bold ? FontWeight.Bold : FontWeight.Medium,
            Foreground = AppTheme.Brush(AppTheme.WithAlpha(color, opacity)),
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsVisible = fontSize > 0,
            LineHeight = fontSize > 0 ? fontSize * 1.32 : 1
        };
        if (shadow)
        {
            // A soft drop shadow keeps pure-display lyrics readable over any wallpaper.
            tb.Effect = new Avalonia.Media.DropShadowEffect { BlurRadius = 12, OffsetX = 0, OffsetY = 2, Color = Colors.Black, Opacity = 0.85 };
        }
        return tb;
    }

    public void UpdateContent()
    {
        if (_currentText == null) return;
        var lines = _owner.Lyrics;
        int idx = _owner.CurrentLyricIndex;
        bool immersive = !string.Equals(_owner.Settings.DesktopLyricsStyle, "Classic", StringComparison.OrdinalIgnoreCase);
        bool showTrans = _owner.Settings.ShowLyricsTranslation;
        bool showRoma = _owner.Settings.ShowLyricsRomaji;

        if (_owner.CurrentTrack == null)
        {
            if (_titleText != null) _titleText.Text = "桌面歌词 · 拖动可移动";
            _currentText.Text = "PureTune Mac · 播放一首歌开始显示歌词";
            if (_prevText != null) _prevText.Text = string.Empty;
            if (_nextText != null) _nextText.Text = string.Empty;
            if (_transText != null) _transText.Text = string.Empty;
            if (_romaText != null) _romaText.Text = string.Empty;
            return;
        }
        if (_titleText != null) _titleText.Text = $"桌面歌词 · {_owner.CurrentTrack.Name}";
        if (lines.Count == 0)
        {
            _currentText.Text = _owner.LyricsLoading ? "正在加载歌词…" : "纯音乐 / 暂无歌词";
            if (_prevText != null) _prevText.Text = string.Empty;
            if (_nextText != null) _nextText.Text = string.Empty;
            if (_transText != null) _transText.Text = string.Empty;
            if (_romaText != null) _romaText.Text = string.Empty;
            return;
        }
        idx = Math.Clamp(idx, 0, lines.Count - 1);
        var cur = lines[idx];
        _currentText.Text = string.IsNullOrWhiteSpace(cur.Text) ? "♪" : cur.Text;
        if (_prevText != null) _prevText.Text = idx > 0 ? lines[idx - 1].Text : string.Empty;
        if (_nextText != null) _nextText.Text = idx + 1 < lines.Count ? lines[idx + 1].Text : string.Empty;
        string trans = showTrans && cur.HasTranslation ? cur.Translation : string.Empty;
        if (string.IsNullOrEmpty(trans) && immersive && idx + 1 < lines.Count && showTrans && lines[idx + 1].HasTranslation)
            trans = lines[idx + 1].Translation;
        string roma = showRoma && cur.HasRomaji ? cur.Romaji : string.Empty;
        if (string.IsNullOrEmpty(roma) && immersive && idx + 1 < lines.Count && showRoma && lines[idx + 1].HasRomaji)
            roma = lines[idx + 1].Romaji;
        if (immersive)
        {
            if (_romaText != null) { _romaText.Text = roma; _romaText.IsVisible = !string.IsNullOrEmpty(roma); }
            if (_transText != null) { _transText.Text = trans; _transText.IsVisible = !string.IsNullOrEmpty(trans); }
        }
        else
        {
            if (_romaText != null) _romaText.IsVisible = false;
            string combined = string.Join("  ·  ", new[] { roma, trans }.Where(x => !string.IsNullOrEmpty(x)));
            if (_transText != null) { _transText.Text = combined; _transText.IsVisible = !string.IsNullOrEmpty(combined); }
        }
    }
}
