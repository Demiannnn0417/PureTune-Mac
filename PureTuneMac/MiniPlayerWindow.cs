using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;

namespace PureTune.Mac;

/// <summary>Compact always-on-top mini player: cover, title/artist/current lyric, transport and progress.</summary>
public sealed class MiniPlayerWindow : Window
{
    private readonly MainWindow _owner;
    private Border? _shell;
    private Button? _playBtn;
    private TextBlock? _titleText, _artistText, _lyricText, _timeText;
    private Slider? _progress;
    private bool _draggingProgress;
    private bool _syncingProgress;
    private string? _builtKey;
    private bool _allowClose;

    public MiniPlayerWindow(MainWindow owner)
    {
        _owner = owner;
        Title = "PureTune Mac 迷你播放器";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        CanResize = false;
        Topmost = true;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 424;
        Height = 136;

        var s = owner.Settings;
        var area = Screens.Primary?.WorkingArea ?? new PixelRect(0, 0, 1440, 900);
        if (s.MiniPlayerLeft is { } left && s.MiniPlayerTop is { } top)
            Position = new PixelPoint((int)left, (int)top);
        else
            Position = new PixelPoint(area.X + Math.Max(0, area.Width - (int)Width - 26), area.Y + Math.Max(0, area.Height - (int)Height - 74));

        Closing += (_, e) => { if (!_allowClose) { e.Cancel = true; Hide(); } };
        Opened += (_, _) => { ClampToScreens(); Refresh(force: true); };
        Refresh(force: true);
    }

    public void ForceClose() { _allowClose = true; Close(); }

    private void ClampToScreens()
    {
        try
        {
            var screens = Screens?.All;
            if (screens == null || screens.Count == 0) return;
            var pos = Position;
            bool visible = screens.Any(sc =>
                pos.X + Width > sc.Bounds.X + 60 && pos.X < sc.Bounds.Right - 60 &&
                pos.Y + Height > sc.Bounds.Y + 30 && pos.Y < sc.Bounds.Bottom - 40);
            if (visible) return;
            var area = Screens?.Primary?.WorkingArea ?? screens[0].WorkingArea;
            Position = new PixelPoint(area.X + Math.Max(0, area.Width - (int)Width - 26), area.Y + Math.Max(0, area.Height - (int)Height - 74));
        }
        catch { }
    }

    public void Refresh(bool force = false)
    {
        var t = AppTheme.Current;
        string key = $"{t.Key}|{_owner.CurrentTrack?.Source}|{_owner.CurrentTrack?.Id}|{_owner.CurrentTrack?.CoverUrl}";
        if (force || _shell == null || key != _builtKey)
        {
            _builtKey = key;
            BuildUi(t);
        }
        if (_titleText == null || _artistText == null || _lyricText == null || _timeText == null || _playBtn == null || _progress == null) return;
        var track = _owner.CurrentTrack;
        _titleText.Text = string.IsNullOrWhiteSpace(track?.Name) ? "还没有播放歌曲" : track!.Name;
        _artistText.Text = string.IsNullOrWhiteSpace(track?.Artists) ? "选择一首歌开始聆听" : track!.Artists;
        var lyricLine = string.Empty;
        int idx = _owner.CurrentLyricIndex;
        var lyric = _owner.Lyrics;
        if (idx >= 0 && idx < lyric.Count) lyricLine = lyric[idx].Text;
        _lyricText.Text = lyricLine;
        _lyricText.IsVisible = !string.IsNullOrWhiteSpace(lyricLine);
        _playBtn.Content = Ui.Icon(_owner.Player.IsPlaying ? Icons.Pause : Icons.Play, 17, Ui.B(t.OnAccent));
        double duration = _owner.Player.Duration.TotalSeconds > 0.1 ? _owner.Player.Duration.TotalSeconds : Math.Max(1, (track?.DurationMs ?? 0) / 1000.0);
        double pos = _owner.Player.Position.TotalSeconds;
        if (!_draggingProgress)
        {
            _syncingProgress = true;
            if (Math.Abs(_progress.Maximum - Math.Max(1, duration)) > 0.05) _progress.Maximum = Math.Max(1, duration);
            _progress.Value = Math.Clamp(pos, 0, Math.Max(1, duration));
            _timeText.Text = $"{Ui.FormatDuration(TimeSpan.FromSeconds(Math.Clamp(pos, 0, duration)))} / {Ui.FormatDuration(TimeSpan.FromSeconds(duration))}";
            _syncingProgress = false;
        }
    }

    private static Color Opaque(Color c) => Color.FromArgb(255, c.R, c.G, c.B);

    private void BuildUi(ThemePalette t)
    {
        var track = _owner.CurrentTrack;
        var accent = t.Accent;
        var shell = new Border
        {
            Margin = new Thickness(8),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(12, 10, 12, 10),
            Background = Ui.B(Opaque(AppTheme.Mix(t.IsDark ? t.Card : t.Card, t.IsDark ? AppTheme.C("#17171C") : Colors.White, t.IsDark ? 0.25 : 0.15))),
            BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            BoxShadow = Ui.Shadow(t.IsDark ? (byte)150 : (byte)72, 30, 10),
            ClipToBounds = true
        };
        shell.Resources["SliderTrackValueFill"] = Ui.B(accent);
        shell.Resources["SliderTrackValueFillPointerOver"] = Ui.B(accent);
        shell.Resources["SliderTrackValueFillPressed"] = Ui.B(accent);
        shell.Resources["SliderTrackFill"] = Ui.B(t.Track);
        shell.Resources["SliderTrackFillPointerOver"] = Ui.B(t.Track);
        shell.Resources["SliderTrackFillPressed"] = Ui.B(t.Track);
        shell.Resources["SliderThumbBackground"] = Ui.B(t.TextPrimary);
        shell.Resources["SliderThumbBackgroundPointerOver"] = Ui.B(accent);
        shell.Resources["SliderThumbBackgroundPressed"] = Ui.B(accent);
        _shell = shell;

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, RowSpacing = 5 };
        var cover = Ui.Cover(track?.ThumbCoverUrl ?? string.Empty, 60, 14, track?.Source == MusicSource.Local ? Icons.FolderMusic : Icons.Note);
        cover.VerticalAlignment = VerticalAlignment.Center;
        cover.Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(cover, "返回主窗口");
        cover.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(cover).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                _owner.RestoreMainFromMini();
        };
        Grid.SetRowSpan(cover, 2);
        grid.Children.Add(cover);

        _titleText = Ui.Text(string.Empty, 13.5, FontWeight.SemiBold, Ui.B(t.TextPrimary));
        _artistText = Ui.Text(string.Empty, 11.5, fg: Ui.B(t.TextSecondary));
        _lyricText = Ui.Text(string.Empty, 11.5, FontWeight.Medium, Ui.B(accent));
        var info = Ui.Col(1, _titleText, _artistText, _lyricText);
        info.VerticalAlignment = VerticalAlignment.Center;
        info.Cursor = new Cursor(StandardCursorType.SizeAll);
        info.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(info).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        ToolTip.SetTip(info, "拖动歌曲信息可移动迷你播放器");
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(info);
        var topActions = Ui.Row(1,
            Ui.IconButton(Icons.PictureInPicture, "返回主窗口", _owner.RestoreMainFromMini, 24, 13, t.TextSecondary, t.Hover, 8),
            Ui.IconButton(Icons.Close, "隐藏迷你播放器", () => _owner.HideMiniPlayerFromWindow(), 24, 13, t.TextSecondary, t.Hover, 8));
        topActions.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(topActions, 1);
        header.Children.Add(topActions);
        Grid.SetColumn(header, 1);
        grid.Children.Add(header);

        var prev = Ui.IconButton(Icons.Prev, "上一首", _owner.MiniPrevious, 26, 15, t.TextPrimary, t.Hover, 8);
        _playBtn = Ui.Btn(Ui.Icon(_owner.Player.IsPlaying ? Icons.Pause : Icons.Play, 17, Ui.B(t.OnAccent)), _owner.MiniTogglePlayPause,
            "primary", width: 32, height: 32, bg: Ui.B(accent), radius: 16, padding: new Thickness(0), tip: "播放 / 暂停");
        var next = Ui.IconButton(Icons.Next, "下一首", _owner.MiniNext, 26, 15, t.TextPrimary, t.Hover, 8);
        _progress = new Slider { Minimum = 0, Maximum = 1, Value = 0, Height = 16, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center };
        _progress.Classes.Add("compact");
        _progress.PointerPressed += (_, _) => _draggingProgress = true;
        _progress.PointerReleased += (_, _) =>
        {
            if (_draggingProgress)
            {
                _draggingProgress = false;
                _owner.MiniSeek(TimeSpan.FromSeconds(Math.Max(0, _progress.Value)));
            }
        };
        _progress.ValueChanged += (_, e) =>
        {
            if (_syncingProgress || !_draggingProgress) return;
            double dur = Math.Max(1, _progress.Maximum);
            if (_timeText != null)
                _timeText.Text = $"{Ui.FormatDuration(TimeSpan.FromSeconds(Math.Clamp(e.NewValue, 0, dur)))} / {Ui.FormatDuration(TimeSpan.FromSeconds(dur))}";
        };
        _timeText = Ui.Text("00:00 / 00:00", 10.5, FontWeight.Medium, Ui.B(t.TextMuted));
        _timeText.Width = 78;
        _timeText.TextAlignment = TextAlignment.Right;
        var transport = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,*,Auto"), ColumnSpacing = 4, VerticalAlignment = VerticalAlignment.Center };
        transport.Children.Add(prev);
        Grid.SetColumn(_playBtn, 1);
        transport.Children.Add(_playBtn);
        Grid.SetColumn(next, 2);
        transport.Children.Add(next);
        Grid.SetColumn(_progress, 3);
        transport.Children.Add(_progress);
        Grid.SetColumn(_timeText, 4);
        transport.Children.Add(_timeText);
        Grid.SetColumn(transport, 1);
        Grid.SetRow(transport, 1);
        grid.Children.Add(transport);

        shell.Child = grid;
        Content = shell;
    }
}
