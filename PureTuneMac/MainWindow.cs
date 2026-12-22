using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media.Transformation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;
using PureTune.Mac.Services;
using PureTune.Mac.Controls;

namespace PureTune.Mac;

public sealed partial class MainWindow : Window
{
    // ---- Core services -------------------------------------------------
    private readonly NeteaseApiClient _api = new();
    private readonly QQMusicApiClient _qq = new();
    private readonly AudioPlayerService _player = new();
    private readonly LocalMusicService _localMusic = new();
    private AppSettings _settings = new();

    // ---- Active source & library state ---------------------------------
    private MusicSource _activeSource = MusicSource.Netease;
    private bool _libraryLoadedForSource;
    private readonly ObservableCollection<PlaylistItem> _createdPlaylists = new();
    private readonly ObservableCollection<PlaylistItem> _favPlaylists = new();
    private readonly ObservableCollection<AlbumItem> _favAlbums = new();
    private bool _libraryLoading;
    private string _libraryLoadingLabel = string.Empty;

    // ---- View state -----------------------------------------------------
    private string _activeViewKey = "discover";
    private string _viewTitle = "发现音乐";
    private string _viewSubtitle = string.Empty;
    private List<TrackItem> _allTracksInView = new();
    private List<TrackItem> _currentTracks = new();
    private readonly Dictionary<string, List<TrackItem>> _playlistCache = new();
    private readonly List<ViewSnapshot> _navHistory = new();
    private bool _navigatingBack;
    private string _searchKeyword = string.Empty;

    // View-specific cached payloads
    private List<PlaylistItem> _discoverPlaylists = new();
    private List<PlaylistItem> _discoverRow2 = new();
    private List<PlaylistItem> _topLists = new();
    private List<TrackItem> _newSongs = new();
    private List<TrackItem> _dailyPreview = new();
    private int _discoverOffset;
    private string _homeGreeting = "下午好，音乐探索者";
    private string _homeDate = string.Empty;
    private PlaylistItem? _currentPlaylist;
    private AlbumItem? _currentAlbum;
    private string? _currentAlbumArtist;
    private ArtistInfo? _currentArtist;
    private List<ArtistSuggestion> _searchArtists = new();
    private bool _statsWeek;
    private NeteaseStatData? _neteaseStats;
    private QqStatData? _qqStats;
    private List<(TrackItem Track, int Count)> _statsTracks = new();
    private List<(string Name, string? Avatar, string Value)> _statsFriends = new();

    // ---- Playback state -------------------------------------------------
    private TrackItem? _currentTrack;
    private List<LyricLine> _lyrics = new();
    private int _activeLyric = -1;
    private bool _lyricsLoading;
    private CancellationTokenSource? _trackLoadCts;
    private CancellationTokenSource? _playCts;
    private CancellationTokenSource? _prefetchCts;
    private readonly HashSet<string> _likedKeys = new();
    private HashSet<string> _qqLikedIds = new();
    private AudioQuality _currentActualQuality = AudioQuality.ExHigh;
    private string _currentQueueName = string.Empty;
    private bool _scrobbleSent;
    private DateTime _lastPositionSave = DateTime.MinValue;
    private bool _isReallyQuitting;

    // ---- UI state -------------------------------------------------------
    private bool _isLyricsOpen;
    private bool _isCoverFocus;
    private bool _isQueueOpen;
    private bool _isSidebarCollapsed;
    private bool _isSettingsOpen;
    private string _settingsTab = "appearance";
    private bool _isAccountDialogOpen;
    private bool _isCreatePlaylistOpen;
    private readonly Stack<WindowState> _fullscreenState = new();

    // ---- Control references ---------------------------------------------
    private Grid _root = null!;
    private Grid _bodyGrid = null!;
    private Grid _mainGrid = null!;
    private Border _sidebarHost = null!;
    private Border _topBarHost = null!;
    private TextBlock _topTitleText = null!;
    private Button _backBtn = null!;
    private TextBox _searchBox = null!;
    private Grid _contentArea = null!;
    private ScrollViewer _contentScroll = null!;
    private ContentControl _fixedHost = null!;
    private StackPanel _contentPanel = null!;
    private Border _playerHost = null!;
    private Grid _immersiveHost = null!;
    private Grid _queueHost = null!;
    private Grid _dialogHost = null!;
    private Grid _toastHost = null!;
    private Grid? _searchDropdownHost;
    private Border? _searchDropdown;
    private Border? _searchWrap;
    private StackPanel? _searchDropdownPanel;
    private CancellationTokenSource? _searchSuggestCts;
    private Ellipse?[] _blobs = new Ellipse?[4];

    private AsyncImage? _miniCover;
    private TextBlock? _miniTitle;
    private TextBlock? _miniArtist;
    private Button? _miniLikeBtn;
    private Button? _playPauseBtn;
    private Button? _modeBtn;
    private Button? _lyricsBtn;
    private Button? _queueBtn;
    private Button? _desktopLyricsBtn;
    private TextBlock? _timeCurrentText;
    private TextBlock? _timeTotalText;
    private Slider? _progressSlider;
    private Slider? _volumeSlider;
    private Button? _muteBtn;
    private TextBlock? _qualityText;
    private TextBlock? _exclusiveStatusText;
    private DispatcherTimer? _exclusiveReleaseTimer;

    private LiquidGlassPanel? _playerGlass;
    private Border? _playerGlassTint;
    private DispatcherTimer? _glassCaptureTimer;
    private float _glassTime;
    private int _glassCapturing;
    private volatile bool _glassDirty = true;

    private bool _syncingProgress;
    private bool _draggingProgress;
    private bool _syncingVolume;
    private CancellationTokenSource? _toastCts;
    private readonly List<ScrollViewer> _scrollers = new();

    public event Action? PlaybackStateChanged;

    // Test/diagnostic hooks used by the headless screenshot harness.
    internal void DebugShowSettings(string tab) { OpenSettings(); _settingsTab = tab; RenderSettingsDialog(); }
    internal void DebugSetGlass(string intensity) { _settings.GlassIntensity = intensity; _settings.GlassQualityUserCustomized = true; SaveSettings(); RebuildUi(); }
    internal void DebugSetTheme(string key, AmbientPalette? palette = null) { _settings.ThemeFollowSystem = false; _settings.ThemePreset = key; SaveSettings(); AppTheme.Apply(key, palette ?? AppTheme.Palette, _settings.CustomAccent); RebuildUi(); RefreshMiniPlayer(); }
    internal void DebugSetFollowSystem(bool follow, string family = "AppleMusic") { _settings.ThemeFollowSystem = follow; _settings.ThemeAutoFamily = AppTheme.NormalizeAutoFamily(family); SaveSettings(); ApplyThemeFromSettings(); }
    internal string DebugEffectiveThemeKey() => EffectiveThemeKey();

    private bool CurrentSystemIsDark()
    {
        try { return (PlatformSettings ?? Application.Current?.PlatformSettings)?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark; }
        catch { return false; }
    }

    internal string EffectiveThemeKey() =>
        _settings.ThemeFollowSystem
            ? AppTheme.ResolveAutoTheme(_settings.ThemeAutoFamily, CurrentSystemIsDark())
            : AppTheme.NormalizeKey(_settings.ThemePreset);

    internal void ApplyThemeFromSettings()
    {
        AppTheme.Apply(EffectiveThemeKey(), AppTheme.Palette, _settings.CustomAccent);
        RebuildUi();
        _desktopLyrics?.ApplyStyleFromSettings();
        RefreshMiniPlayer();
    }
    internal void DebugInvoke(string method) => GetType().GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(this, null);
    internal void DebugShowLogin(MusicSource source) => ShowLoginOverlay(source);
    internal void DebugCloseDialog() => CloseDialog();
    internal void DebugShowLyrics() => OpenLyricsView();
    internal void DebugShowDesktopLyrics() => ShowDesktopLyricsWindow();
    internal void DebugWordPreview(int lineIndex, double intoSeconds)
    {
        if (lineIndex < 0 || lineIndex >= _lyrics.Count) return;
        _activeLyric = lineIndex;
        var line = _lyrics[lineIndex];
        var pos = line.Time + TimeSpan.FromSeconds(intoSeconds);
        SetActiveLyricVisual(lineIndex, true, false);
        UpdateActiveWordProgress(pos);
    }
    internal void DebugFakeSpectrum()
    {
        if (_spectrum == null) return;
        var fft = new float[128];
        for (int i = 1; i < 120; i++) fft[i] = (float)(0.02 + 0.06 * Math.Abs(Math.Sin(i * 0.37)) * Math.Exp(-i / 160.0));
        for (int k = 0; k < 16; k++) _spectrum.Update(fft, true);
    }
    internal void DebugShowCoverFocus() { if (!_isLyricsOpen) OpenLyricsView(); _isCoverFocus = true; RenderImmersive(); }
    internal void DebugShowQueue() { if (!_isQueueOpen) ToggleQueue(); }
    internal void DebugShowAccount() { _isAccountDialogOpen = true; RenderAccountDialog(); }
    internal void DebugShowCreatePlaylist() => OpenCreatePlaylistDialog();
    internal void DebugLoadFakeTrack(bool openLyrics)
    {
        _currentTrack = new TrackItem
        {
            Id = 186016, Source = MusicSource.Netease, Name = "晴天", Artists = "周杰伦", Album = "叶惠美",
            CoverUrl = "https://p1.music.126.net/2JvM1F0y1tYy0i1x5a8y4w==/109951163606453641.jpg", DurationMs = 269000
        };
        _lyrics = LrcParser.Parse("[00:00.00]晴天 - 周杰伦\n[00:12.00]故事的小黄花\n[00:17.50]从出生那年就飘着\n[00:23.00]童年的荡秋千\n[00:28.50]随记忆一直晃到现在\n[00:34.00]吹着前奏望着天空\n[00:39.50]我想起花瓣试着掉落\n[00:45.00]为你翘课的那一天\n[00:50.50]花落的那一天\n[00:56.00]教室的那一间\n[01:01.50]我怎么看不见\n[01:07.00]消失的下雨天\n[01:12.50]我好想再淋一遍\n[01:18.00]没想到失去的勇气我还留着\n[01:24.00]好想再问一遍\n[01:29.00]你会等待还是离开");
        _activeLyric = 5;
        UpdatePlayerBarVisuals();
        if (openLyrics) { _isLyricsOpen = true; RenderImmersive(); }
    }

    public MainWindow()
    {
        AppPaths.EnsureDirectories();
        _settings = AppSettingsService.Load();
        _settings.ThemePreset = AppTheme.NormalizeKey(_settings.ThemePreset);
        _settings.ThemeAutoFamily = AppTheme.NormalizeAutoFamily(_settings.ThemeAutoFamily);
        _isSidebarCollapsed = _settings.IsSidebarCollapsed;
        _activeSource = ResolveInitialSource(_settings);
        AppTheme.Apply(EffectiveThemeKey(), null, _settings.CustomAccent);
        _currentActualQuality = GetPreferredQuality(_activeSource);

        Title = "PureTune Mac";
        MinWidth = 1040;
        MinHeight = 680;
        Width = Math.Clamp(_settings.WindowWidth > 0 ? _settings.WindowWidth : 1260, MinWidth, 3200);
        Height = Math.Clamp(_settings.WindowHeight > 0 ? _settings.WindowHeight : 800, MinHeight, 2200);
        bool hasSavedWindowPosition = _settings.WindowLeft.HasValue && _settings.WindowTop.HasValue;
        WindowStartupLocation = hasSavedWindowPosition ? WindowStartupLocation.Manual : WindowStartupLocation.CenterScreen;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = 38;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.PreferSystemChrome;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        try { Icon = new WindowIcon(AssetLocator.Open("app-icon.png")); } catch { }

        ConfigurePlayerFromSettings();
        HookPlayerEvents();
        _glassCaptureTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
        _glassCaptureTimer.Tick += (_, _) =>
        {
            // Refresh while playing, or lazily when content/theme/cover/scroll changed. Idle paused windows do no work.
            if (_glassDirty || _player.IsPlaying) CaptureGlassBackdrop();
        };

        BuildShell();
        Closing += OnWindowClosing;
        Opened += OnWindowOpened;
        KeyDown += OnWindowKeyDown;
        AddHandler(InputElement.PointerMovedEvent, (_, _) => NotifyImmersiveChromeActivity(), RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(InputElement.PointerPressedEvent, (_, _) => NotifyImmersiveChromeActivity(), RoutingStrategies.Tunnel, handledEventsToo: true);
        EnsureImmersiveChromeTimer();
        SizeChanged += (_, _) =>
        {
            // Re-run width constraints after the layout pass has committed the new window bounds.
            Dispatcher.UIThread.Post(() =>
            {
                foreach (var sv in _scrollers.ToList()) ConstrainScroller(sv);
                _glassDirty = true;
            }, DispatcherPriority.Background);
        };

        _ = LoadStartupLibraryAndHomeAsync();
    }

    private static MusicSource ResolveInitialSource(AppSettings settings)
    {
        if (string.Equals(settings.LastMusicSource, "QQ", StringComparison.OrdinalIgnoreCase))
            return MusicSource.QQ;
        return MusicSource.Netease;
    }

    private void ConfigurePlayerFromSettings()
    {
        _player.Volume = Math.Clamp(_settings.Volume, 0, 1);
        _player.IsMuted = _settings.IsMuted;
        _player.Quality = GetPreferredQuality(_activeSource);
        _player.PauseFadeMs = _settings.PauseFadeMs;
        _player.Mode = (PlayMode)Math.Clamp(_settings.LastPlayMode, 0, 3);
        _player.SetPreferredOutputDevice(string.IsNullOrWhiteSpace(_settings.PreferredAudioDeviceName) ? null : _settings.PreferredAudioDeviceName);
        _player.SetEqualizer(EqualizerPresets.GetGains(_settings.EqualizerPreset, _settings.EqualizerGains));
        AppSettingsService.SetActiveAudioTempCacheDir(_settings.CustomTempCacheDir);
    }

    private AudioQuality GetPreferredQuality(MusicSource source) =>
        source == MusicSource.QQ ? _settings.QQQuality : _settings.Quality;

    private void RememberWindowBounds()
    {
        if (!IsVisible || WindowState != WindowState.Normal) return;
        if (Bounds.Width < MinWidth - 1 || Bounds.Height < MinHeight - 1) return;
        _settings.WindowWidth = Math.Round(Bounds.Width);
        _settings.WindowHeight = Math.Round(Bounds.Height);
        var pos = Position;
        _settings.WindowLeft = pos.X;
        _settings.WindowTop = pos.Y;
    }

    private void RestoreAndClampWindowBounds()
    {
        if (Screens?.Primary is not { } screen) return;
        var area = screen.WorkingArea;
        double scale = RenderScaling > 0 ? RenderScaling : 1.0;
        double maxW = Math.Max(MinWidth, area.Width / scale - 20);
        double maxH = Math.Max(MinHeight, area.Height / scale - 20);
        Width = Math.Min(Width, maxW);
        Height = Math.Min(Height, maxH);
        if (_settings.WindowLeft is not { } left || _settings.WindowTop is not { } top) return;
        int minX = area.X - 100;
        int maxX = Math.Max(minX, area.Right - 240);
        int maxY = Math.Max(area.Y, area.Bottom - 160);
        Position = new PixelPoint(
            (int)Math.Clamp(left, minX, maxX),
            (int)Math.Clamp(top, area.Y, maxY));
    }

    private void SaveSettings(bool sync = false)
    {
        RememberWindowBounds();
        _settings.IsSidebarCollapsed = _isSidebarCollapsed;
        _settings.Volume = _player.Volume;
        _settings.IsMuted = _player.IsMuted;
        _settings.LastPlayMode = (int)_player.Mode;
        _settings.LastMusicSource = _activeSource.ToString();
        if (_activeSource == MusicSource.QQ) _settings.QQQuality = _player.Quality;
        else _settings.Quality = _player.Quality;
        if (sync) AppSettingsService.Save(_settings);
        else AppSettingsService.SaveAsync(_settings);
    }

    // =====================================================================
    // Shell
    // =====================================================================
    private void BuildShell()
    {
        var t = AppTheme.Current;
        ApplyWindowResources();

        _blobs = new Ellipse?[4];
        _miniCover = null; _miniTitle = null; _miniArtist = null; _miniLikeBtn = null;
        _playPauseBtn = null; _modeBtn = null; _lyricsBtn = null; _queueBtn = null; _desktopLyricsBtn = null;
        _timeCurrentText = null; _timeTotalText = null; _progressSlider = null; _volumeSlider = null; _muteBtn = null; _qualityText = null;
        _playerGlass = null; _playerGlassTint = null;
        _sleepIndicatorTopBtn = null; _sleepIndicatorText = null; _sleepStatusText = null;
        _searchDropdownHost = null; _searchDropdown = null; _searchDropdownPanel = null; _searchWrap = null;

        _root = new Grid
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(t.Bg1, 0), new GradientStop(t.Bg2, 1) }
            },
            ClipToBounds = true
        };

        _bodyGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions($"{(_isSidebarCollapsed ? 78 : 256)},*")
        };
        _bodyGrid.AddHandler(InputElement.PointerWheelChangedEvent, (_, _) => _glassDirty = true, RoutingStrategies.Tunnel, handledEventsToo: true);
        _bodyGrid.PointerPressed += (_, _) => _glassDirty = true;
        _glassDirty = true;
        _sidebarHost = BuildSidebar();
        Grid.SetColumn(_sidebarHost, 0);
        _bodyGrid.Children.Add(_sidebarHost);

        _mainGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            Margin = new Thickness(0)
        };
        _topBarHost = BuildTopBar();
        _mainGrid.Children.Add(_topBarHost);

        _contentPanel = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };
        _contentScroll = new ScrollViewer
        {
            Content = _contentPanel,
            Padding = new Thickness(28, 4, 28, 122),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        _contentArea = new Grid();
        _contentArea.SizeChanged += (_, _) =>
        {
            foreach (var sv in _scrollers.ToList()) ConstrainScroller(sv);
            _glassDirty = true;
        };
        _fixedHost = new ContentControl { IsVisible = false };
        _contentScroll.IsVisible = true;
        _contentArea.Children.Add(_contentScroll);
        _contentArea.Children.Add(_fixedHost);
        Grid.SetRow(_contentArea, 1);
        _mainGrid.Children.Add(_contentArea);
        Grid.SetColumn(_mainGrid, 1);
        _bodyGrid.Children.Add(_mainGrid);

        _playerHost = BuildPlayerBar();
        _playerHost.HorizontalAlignment = HorizontalAlignment.Stretch;
        _playerHost.VerticalAlignment = VerticalAlignment.Bottom;
        _playerHost.Margin = new Thickness((_isSidebarCollapsed ? 78 : 256) + 8, 0, 16, 14);
        _playerHost.Height = 92;

        _immersiveHost = new Grid { IsVisible = _isLyricsOpen, ClipToBounds = true };
        _queueHost = new Grid { IsVisible = _isQueueOpen };
        _dialogHost = new Grid { IsVisible = false };
        _toastHost = new Grid { IsHitTestVisible = false };

        _searchDropdownHost = BuildSearchDropdownOverlay();
        _root.Children.Add(BuildAmbientLayer());
        _root.Children.Add(_bodyGrid);
        _root.Children.Add(_playerHost);
        _root.Children.Add(_searchDropdownHost);
        _root.Children.Add(_immersiveHost);
        _root.Children.Add(_queueHost);
        _root.Children.Add(_dialogHost);
        _root.Children.Add(_toastHost);
        Content = _root;

        UpdateTopBar();
        UpdatePlayerBarVisuals();
        if (_isLyricsOpen) RenderImmersive();
        if (_isQueueOpen) RenderQueue();
        if (_isSettingsOpen) RenderSettingsDialog();
        else if (_isAccountDialogOpen) RenderAccountDialog();
        else if (_isCreatePlaylistOpen) RenderCreatePlaylistDialog();

        UpdateGlassTimers();
        if (_playerGlass != null)
            Dispatcher.UIThread.Post(() => CaptureGlassBackdrop(), DispatcherPriority.Background);
    }

    private void ApplyWindowResources()
    {
        var t = AppTheme.Current;
        var accent = AppTheme.Brush(t.Accent);
        Resources["SliderTrackValueFill"] = accent;
        Resources["SliderTrackValueFillPointerOver"] = accent;
        Resources["SliderTrackValueFillPressed"] = accent;
        Resources["SliderTrackFill"] = AppTheme.Brush(t.Track);
        Resources["SliderTrackFillPointerOver"] = AppTheme.Brush(t.Track);
        Resources["SliderTrackFillPressed"] = AppTheme.Brush(t.Track);
        Resources["SliderThumbBackground"] = AppTheme.Brush(t.TextPrimary);
        Resources["SliderThumbBackgroundPointerOver"] = AppTheme.Brush(t.Accent);
        Resources["SliderThumbBackgroundPressed"] = AppTheme.Brush(t.AccentHover);
        Resources["SliderTrackThemeHeight"] = 4.0;
        Resources["SliderThumbCornerRadius"] = new CornerRadius(6);
        Resources["SliderHorizontalThumbWidth"] = 12.0;
        Resources["SliderHorizontalThumbHeight"] = 12.0;
        Resources["SliderVerticalThumbWidth"] = 12.0;
        Resources["SliderVerticalThumbHeight"] = 12.0;
    }

    private void RebuildUi(bool keepView = true)
    {
        BuildShell();
        if (keepView) RenderCachedView();
    }

    private void RenderCachedView()
    {
        // Re-renders the current page after a theme/sidebar rebuild.
        switch (_activeViewKey)
        {
            case "discover": RenderDiscover(); break;
            case "tracks":
            case "cloud":
                RenderCurrentTrackPage();
                break;
            case "search": RenderSearchView(); break;
            case "local": RenderLocalView(); break;
            case "stats": RenderStatsView(); break;
            case "artist": RenderArtistView(); break;
            default: RenderDiscoveryHomeIfEmpty(); break;
        }
    }

    // =====================================================================
    // Ambient background blobs
    // =====================================================================
    private Control BuildAmbientLayer()
    {
        var grid = new Grid { ClipToBounds = true, IsHitTestVisible = false };
        _blobs = new Ellipse?[4];
        if (!_settings.EnableAmbientMotion && _settings.CoverAmbientOnHome) { /* still draw static */ }
        Color c1, c2, c3, c4;
        var t = AppTheme.Current;
        if (_settings.CoverAmbientOnHome && (t.Key == "Dynamic" || _currentTrack != null))
        {
            c1 = AppTheme.FromRgb(AppTheme.Palette.Primary);
            c2 = AppTheme.FromRgb(AppTheme.Palette.Secondary);
            c3 = AppTheme.FromRgb(AppTheme.Palette.Accent);
            c4 = AppTheme.Lighten(c1, 0.25);
        }
        else
        {
            // Theme-native atmosphere keeps Spotify green / Apple Music red / neutral surfaces recognisable before playback.
            c1 = t.Accent; c2 = t.Swatch2; c3 = t.AccentHover;
            c4 = t.IsDark ? AppTheme.Lighten(t.Swatch2, 0.18) : AppTheme.Lighten(t.Accent, 0.24);
        }
        double strength = t.Key switch
        {
            "AppleMusic" => 0.18,
            "AppleMusicDark" => 0.34,
            "Spotify" => 0.42,
            "SpotifyLight" => 0.22,
            "Dynamic" => 0.55,
            _ => t.IsDark ? 0.55 : 0.30
        };
        var defs = new (Color c, double size, double x, double y, HorizontalAlignment h, VerticalAlignment v)[]
        {
            (c1, 620, -140, -150, HorizontalAlignment.Left, VerticalAlignment.Top),
            (c2, 560, 40, 120, HorizontalAlignment.Right, VerticalAlignment.Bottom),
            (c3, 430, 70, -90, HorizontalAlignment.Right, VerticalAlignment.Top),
            (c4, 500, 260, -200, HorizontalAlignment.Left, VerticalAlignment.Bottom)
        };
        for (int i = 0; i < 4; i++)
        {
            var d = defs[i];
            var col = AppTheme.WithAlpha(d.c, strength);
            var brush = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(col, 0),
                    new GradientStop(AppTheme.WithAlpha(d.c, strength * 0.55), 0.45),
                    new GradientStop(AppTheme.WithAlpha(d.c, 0), 1)
                }
            };
            var ellipse = new Ellipse
            {
                Width = d.size, Height = d.size, Fill = brush,
                HorizontalAlignment = d.h, VerticalAlignment = d.v,
                Margin = new Thickness(i == 0 || i == 3 ? d.x : 0, i < 2 ? d.y : 0, i is 1 or 2 ? -d.x : 0, i >= 2 ? -d.y * 0.3 : 0),
                IsHitTestVisible = false,
                Opacity = _settings.EnableAmbientMotion ? 0.92 : 0.7
            };
            _blobs[i] = ellipse;
            grid.Children.Add(ellipse);
        }
        return grid;
    }

    private void RefreshAmbientLayer()
    {
        if (_root.Children.Count == 0) return;
        _root.Children[0] = BuildAmbientLayer();
        _glassDirty = true;
    }

    // =====================================================================
    // Sidebar
    // =====================================================================
    private Border BuildSidebar()
    {
        var t = AppTheme.Current;
        bool collapsed = _isSidebarCollapsed;
        double width = collapsed ? 78 : 256;

        var panel = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
            Margin = new Thickness(collapsed ? 12 : 14, 44, collapsed ? 12 : 14, 14)
        };

        // Brand
        var logo = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(11),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(t.Accent, 0), new GradientStop(t.AccentHover, 1) }
            },
            Child = Ui.Icon(Icons.Note, 19, Ui.B(t.OnAccent)),
            VerticalAlignment = VerticalAlignment.Center
        };
        var brandRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = 38 };
        brandRow.Children.Add(logo);
        if (!collapsed)
        {
            var brandText = Ui.Text("PureTune Mac", 17, FontWeight.Bold, Ui.B(t.TextPrimary));
            brandText.Margin = new Thickness(8, 0, 0, 0);
            brandText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(brandText, 1);
            brandRow.Children.Add(brandText);
        }
        var collapseBtn = Ui.IconButton(collapsed ? Icons.Right : Icons.Left, collapsed ? "展开侧边栏" : "收起侧边栏",
            ToggleSidebar, 30, 17, t.TextSecondary, t.Hover);
        Grid.SetColumn(collapseBtn, 2);
        collapseBtn.HorizontalAlignment = HorizontalAlignment.Right;
        brandRow.Children.Add(collapseBtn);
        panel.Children.Add(brandRow);

        // Source switch
        Control sourceSwitcher;
        if (collapsed)
        {
            var activeLabel = _activeSource == MusicSource.Netease ? "网" : "Q";
            sourceSwitcher = Ui.Btn(Ui.Text(activeLabel, 12, FontWeight.Bold, Ui.B(t.Accent)), ToggleSourceQuick, "icon",
                width: 46, height: 34, bg: Ui.B(t.AccentSoft), radius: 11, tip: _activeSource == MusicSource.Netease ? "当前：网易云音乐（点击切换）" : "当前：QQ 音乐（点击切换）");
            ((Button)sourceSwitcher).HorizontalAlignment = HorizontalAlignment.Center;
        }
        else
        {
            var seg = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Height = 34 };
            seg.Children.Add(SourceTab("网易云", MusicSource.Netease, 0));
            var qqTab = SourceTab("QQ 音乐", MusicSource.QQ, 1);
            Grid.SetColumn(qqTab, 1);
            seg.Children.Add(qqTab);
            sourceSwitcher = new Border
            {
                Background = Ui.B(t.Surface), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(3), Child = seg,
                Margin = new Thickness(0, 12, 0, 6)
            };
        }
        if (collapsed) sourceSwitcher.Margin = new Thickness(0, 12, 0, 6);
        Grid.SetRow(sourceSwitcher, 1);
        panel.Children.Add(sourceSwitcher);

        // Nav + library
        var scrollContent = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2, Margin = new Thickness(0, 8, 0, 8) };
        scrollContent.Children.Add(NavRow("discover", Icons.Explore, "发现音乐", collapsed));
        scrollContent.Children.Add(NavRow("daily", Icons.Calendar, "每日推荐", collapsed));
        scrollContent.Children.Add(NavRow("roam", Icons.Radio, "私人漫游", collapsed));
        if (_activeSource == MusicSource.Netease)
            scrollContent.Children.Add(NavRow("cloud", Icons.Cloud, "音乐云盘", collapsed));
        scrollContent.Children.Add(NavRow("recent", Icons.History, "最近播放", collapsed));
        scrollContent.Children.Add(NavRow("local", Icons.FolderMusic, "本地音乐", collapsed));
        scrollContent.Children.Add(NavRow("stats", Icons.Stats, "听歌统计", collapsed));

        if (!collapsed)
        {
            scrollContent.Children.Add(SidebarSectionHeader("创建的歌单", _createdPlaylists.Count, showAdd: true));
            if (_createdPlaylists.Count == 0)
            {
                var hint = _libraryLoading && _libraryLoadingLabel.Contains("歌单")
                    ? _libraryLoadingLabel
                    : (_activeSource == MusicSource.QQ && !_qq.HasCookie) || (_activeSource == MusicSource.Netease && !_api.CurrentUser.IsLoggedIn)
                        ? "登录后同步你的歌单"
                        : "暂无歌单";
                var h = Ui.Text(hint, 11.5, fg: Ui.B(t.TextMuted), wrap: true);
                h.Margin = new Thickness(12, 4, 8, 8);
                scrollContent.Children.Add(h);
            }
            foreach (var pl in _createdPlaylists) scrollContent.Children.Add(PlaylistRow(pl));
            if (_favPlaylists.Count > 0)
            {
                scrollContent.Children.Add(SidebarSectionHeader("收藏的歌单", _favPlaylists.Count));
                foreach (var pl in _favPlaylists) scrollContent.Children.Add(PlaylistRow(pl));
            }
            if (_favAlbums.Count > 0)
            {
                scrollContent.Children.Add(SidebarSectionHeader("收藏的专辑", _favAlbums.Count));
                foreach (var al in _favAlbums) scrollContent.Children.Add(AlbumRow(al));
            }
        }
        else
        {
            foreach (var pl in _createdPlaylists.Take(8))
            {
                var b = Ui.Btn(Ui.Cover(pl.ThumbCoverUrl, 38, 10), () => _ = OpenPlaylistAsync(pl, pushHistory: true), "icon",
                    width: 46, height: 46, padding: new Thickness(4), tip: pl.Name);
                b.HorizontalAlignment = HorizontalAlignment.Center;
                b.Margin = new Thickness(0, 2);
                scrollContent.Children.Add(b);
            }
        }

        var scroll = new ScrollViewer
        {
            Content = scrollContent,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(collapsed ? -4 : -6, 0, collapsed ? -4 : -8, 0)
        };
        scrollContent.Margin = new Thickness(collapsed ? 4 : 6, 8, collapsed ? 4 : 8, 8);
        Grid.SetRow(scroll, 2);
        panel.Children.Add(scroll);

        // User card
        var userCard = BuildUserCard(collapsed);
        Grid.SetRow(userCard, 3);
        panel.Children.Add(userCard);

        return new Border
        {
            Width = width,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(AppTheme.WithAlpha(t.Sidebar1, 0.93), 0), new GradientStop(AppTheme.WithAlpha(t.Sidebar2, 0.88), 1) }
            },
            BorderBrush = Ui.B(t.Border),
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = panel
        };
    }

    private Button SourceTab(string label, MusicSource source, int col)
    {
        var t = AppTheme.Current;
        bool active = _activeSource == source;
        var btn = Ui.Btn(Ui.Text(label, 12.5, FontWeight.SemiBold, active ? Ui.B(t.OnAccent) : Ui.B(t.TextSecondary)),
            () => _ = SwitchSourceAsync(source), "chip",
            bg: active ? Ui.B(t.Accent) : Brushes.Transparent, radius: 9,
            padding: new Thickness(0), height: 28);
        // Fill the entire Grid column so NetEase and QQ Music always occupy exactly 50% / 50%.
        btn.HorizontalAlignment = HorizontalAlignment.Stretch;
        btn.VerticalAlignment = VerticalAlignment.Stretch;
        btn.HorizontalContentAlignment = HorizontalAlignment.Center;
        return btn;
    }

    private void ToggleSidebar()
    {
        _isSidebarCollapsed = !_isSidebarCollapsed;
        _settings.IsSidebarCollapsed = _isSidebarCollapsed;
        SaveSettings();
        RebuildUi();
    }

    private void ToggleSourceQuick()
    {
        _ = SwitchSourceAsync(_activeSource == MusicSource.Netease ? MusicSource.QQ : MusicSource.Netease);
    }

    private Button NavRow(string key, string icon, string label, bool collapsed)
    {
        var t = AppTheme.Current;
        bool active = _activeViewKey == key || (key == "discover" && _activeViewKey == "home-pending");
        Color fg = active ? t.Accent : t.TextSecondary;
        if (collapsed)
        {
            var compactBtn = Ui.Btn(Ui.Icon(icon, 19, Ui.B(fg)), () => _ = NavigateNavAsync(key), "nav",
                width: 46, height: 40, bg: active ? Ui.B(t.AccentSoft) : Brushes.Transparent, radius: 12, tip: label);
            compactBtn.HorizontalAlignment = HorizontalAlignment.Center;
            return compactBtn;
        }
        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Height = 24 };
        var ic = Ui.Icon(icon, 18, Ui.B(fg));
        ic.Margin = new Thickness(2, 0, 0, 0);
        content.Children.Add(ic);
        var txt = Ui.Text(label, 13.5, active ? FontWeight.SemiBold : FontWeight.Medium, Ui.B(active ? t.TextPrimary : t.TextSecondary));
        txt.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(txt, 1);
        content.Children.Add(txt);
        var btn = Ui.Btn(content, () => _ = NavigateNavAsync(key), "nav",
            bg: active ? Ui.B(t.AccentSoft) : Brushes.Transparent, radius: 11,
            padding: new Thickness(12, 0), height: 40, tip: null);
        btn.HorizontalAlignment = HorizontalAlignment.Stretch;
        btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        btn.Margin = new Thickness(0, 1);
        return btn;
    }

    private Control SidebarSectionHeader(string title, int count, bool showAdd = false)
    {
        var t = AppTheme.Current;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(10, 16, 4, 5) };
        grid.Children.Add(Ui.Text($"{title} · {count}", 11.5, FontWeight.SemiBold, Ui.B(t.TextMuted)));
        if (showAdd)
        {
            var add = Ui.IconButton(Icons.Add, "新建歌单", () => OpenCreatePlaylistDialog(), 24, 15, t.TextSecondary, t.Hover, 7);
            Grid.SetColumn(add, 2);
            grid.Children.Add(add);
        }
        return grid;
    }

    private Button PlaylistRow(PlaylistItem pl)
    {
        var t = AppTheme.Current;
        bool active = _currentPlaylist != null && _currentPlaylist.Id == pl.Id && _currentPlaylist.Source == pl.Source && _activeViewKey == "tracks";
        var cover = Ui.Cover(pl.ThumbCoverUrl, 38, 9, Icons.Library);
        var title = Ui.Text(pl.Name, 13, active ? FontWeight.SemiBold : FontWeight.Medium, Ui.B(t.TextPrimary));
        string sub = pl.Source == MusicSource.QQ
            ? (pl.ExternalId == "liked" ? "我喜欢的音乐" : $"{pl.TrackCount} 首")
            : pl.IsMine && pl.TrackCount > 0 ? $"{pl.TrackCount} 首" : string.IsNullOrEmpty(pl.CreatorName) ? $"{pl.TrackCount} 首" : pl.CreatorName;
        if (active && pl.TrackCount == 0 && _allTracksInView.Count > 0) sub = $"{_allTracksInView.Count} 首";
        var subText = Ui.Text(sub, 11, fg: Ui.B(t.TextMuted));
        var col = Ui.Col(1, title, subText);
        col.Margin = new Thickness(10, 0, 0, 0);
        col.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Height = 42 };
        grid.Children.Add(cover);
        Grid.SetColumn(col, 1);
        grid.Children.Add(col);
        var btn = Ui.Btn(grid, () => _ = OpenPlaylistAsync(pl, pushHistory: true), "row",
            bg: active ? Ui.B(t.AccentSoft) : Brushes.Transparent, radius: 11,
            padding: new Thickness(6, 0), height: 48, width: double.NaN, tip: pl.Name);
        btn.HorizontalAlignment = HorizontalAlignment.Stretch;
        btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        btn.Margin = new Thickness(0, 1);
        Ui.OnHover(btn, hover =>
        {
            if (!active) btn.Background = hover ? Ui.B(t.Hover) : Brushes.Transparent;
        });
        return btn;
    }

    private Button AlbumRow(AlbumItem al)
    {
        var t = AppTheme.Current;
        var cover = Ui.Cover(al.CoverUrl, 38, 9, Icons.Album);
        var title = Ui.Text(al.Name, 13, FontWeight.Medium, Ui.B(t.TextPrimary));
        var col = Ui.Col(1, title, Ui.Text(al.ArtistName, 11, fg: Ui.B(t.TextMuted)));
        col.Margin = new Thickness(10, 0, 0, 0);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Height = 48 };
        grid.Children.Add(cover);
        Grid.SetColumn(col, 1);
        grid.Children.Add(col);
        var btn = Ui.Btn(grid, () => _ = OpenAlbumAsync(al, pushHistory: true), "row",
            radius: 11, padding: new Thickness(6, 0), height: 48, tip: al.Name);
        btn.HorizontalAlignment = HorizontalAlignment.Stretch;
        btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Ui.OnHover(btn, hover => btn.Background = hover ? Ui.B(t.Hover) : Brushes.Transparent);
        return btn;
    }

    private Border BuildUserCard(bool collapsed)
    {
        var t = AppTheme.Current;
        bool loggedIn = IsLoggedIn(_activeSource);
        string name = _activeSource == MusicSource.QQ
            ? (string.IsNullOrWhiteSpace(_qq.Nickname) ? "QQ 音乐" : _qq.Nickname)
            : (string.IsNullOrWhiteSpace(_api.CurrentUser.Nickname) ? "网易云音乐" : _api.CurrentUser.Nickname);
        string avatar = _activeSource == MusicSource.QQ ? _qq.AvatarUrl : _api.CurrentUser.AvatarUrl;
        string sub = loggedIn
            ? (_activeSource == MusicSource.QQ ? (string.IsNullOrWhiteSpace(_qq.VipLabel) ? "已登录" : _qq.VipLabel) : (_api.CurrentUser.VipType > 0 ? "黑胶会员" : "已登录"))
            : "点击登录账号";
        if (!loggedIn) name = _activeSource == MusicSource.QQ ? "登录 QQ 音乐" : "登录网易云音乐";

        var avatarView = Ui.Cover(avatar, 38, 19, Icons.Person);
        var nameText = Ui.Text(name, 13, FontWeight.SemiBold, Ui.B(t.TextPrimary));
        var subText = Ui.Text(sub, 11, fg: Ui.B(loggedIn ? t.TextSecondary : t.Accent));
        var info = Ui.Col(1, nameText, subText);
        info.Margin = new Thickness(10, 0, 0, 0);
        info.VerticalAlignment = VerticalAlignment.Center;

        var row = new Grid { ColumnDefinitions = collapsed ? new ColumnDefinitions("Auto") : new ColumnDefinitions("Auto,*,Auto") };
        row.Children.Add(avatarView);
        if (!collapsed)
        {
            Grid.SetColumn(info, 1);
            row.Children.Add(info);
            if (loggedIn)
            {
                var logout = Ui.IconButton(Icons.Logout, "退出登录", () => _ = LogoutAsync(), 28, 16, t.TextSecondary, t.Hover, 8);
                Grid.SetColumn(logout, 2);
                row.Children.Add(logout);
            }
        }
        var card = new Border
        {
            Background = Ui.B(t.Surface), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(15), Padding = new Thickness(collapsed ? 7 : 10, 8),
            Child = row, Cursor = new Cursor(StandardCursorType.Hand),
            Margin = new Thickness(0, 6, 0, 0)
        };
        if (collapsed) card.HorizontalAlignment = HorizontalAlignment.Center;
        card.PointerPressed += (_, _) => OpenAccountOrLogin();
        Ui.OnHover(card, hover => card.Background = Ui.B(hover ? t.CardHover : t.Surface));
        ToolTip.SetTip(card, loggedIn ? $"{name} · {sub}" : "点击扫码登录");
        return card;
    }

    private bool IsLoggedIn(MusicSource source) =>
        source == MusicSource.QQ ? _qq.HasCookie : _api.CurrentUser.IsLoggedIn;

    // =====================================================================
    // Top bar
    // =====================================================================
    private Border BuildTopBar()
    {
        var t = AppTheme.Current;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Height = 70, Margin = new Thickness(18, 8, 20, 0) };

        _backBtn = Ui.IconButton(Icons.Left, "返回", NavigateBack, 34, 20, t.TextPrimary, t.Hover, 10);
        _backBtn.IsVisible = _navHistory.Count > 0;
        _backBtn.Margin = new Thickness(0, 0, 2, 0);

        _topTitleText = Ui.Text(_viewTitle, 15, FontWeight.SemiBold, Ui.B(t.TextPrimary));
        _topTitleText.Margin = new Thickness(4, 0, 0, 0);
        _topTitleText.MaxWidth = 360;
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(_backBtn);
        titleRow.Children.Add(_topTitleText);
        Grid.SetColumn(titleRow, 1);
        grid.Children.Add(titleRow);

        // Search box
        var searchWrap = new Border
        {
            Background = Ui.B(t.InputBg), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(19), Height = 38, Width = 292, Padding = new Thickness(12, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _searchWrap = searchWrap;
        var searchGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var searchIcon = Ui.Icon(Icons.Search, 16, Ui.B(t.TextMuted));
        searchGrid.Children.Add(searchIcon);
        _searchBox = new TextBox
        {
            Watermark = "搜索歌曲、歌手、专辑",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Ui.B(t.TextPrimary),
            CaretBrush = Ui.B(t.Accent),
            FontSize = 13,
            Padding = new Thickness(7, 6, 4, 6),
            Margin = new Thickness(0),
            MinHeight = 30,
            VerticalContentAlignment = VerticalAlignment.Center,
            Text = _searchKeyword
        };
        Grid.SetColumn(_searchBox, 1);
        searchGrid.Children.Add(_searchBox);
        var clearBtn = Ui.IconButton(Icons.Close, "清除", () => { _searchBox.Text = string.Empty; _searchBox.Focus(); }, 24, 13, t.TextMuted, t.Hover, 12);
        clearBtn.IsVisible = !string.IsNullOrEmpty(_searchKeyword);
        Grid.SetColumn(clearBtn, 2);
        searchGrid.Children.Add(clearBtn);
        searchWrap.Child = searchGrid;
        Grid.SetColumn(searchWrap, 2);
        grid.Children.Add(searchWrap);

        _searchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                HideSearchSuggest();
                _ = ExecuteSearchAsync(_searchBox.Text ?? string.Empty);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (_searchDropdownHost?.IsVisible == true) HideSearchSuggest();
                else _searchBox.Text = string.Empty;
            }
        };
        _searchBox.TextChanged += (_, _) =>
        {
            var kw = _searchBox.Text ?? string.Empty;
            clearBtn.IsVisible = kw.Length > 0;
            if (_searchBox.IsFocused)
            {
                ShowSearchDropdown();
                _ = TriggerSearchSuggestAsync(kw);
            }
        };
        _searchBox.GotFocus += (_, _) =>
        {
            searchWrap.BorderBrush = Ui.B(t.Accent);
            ShowSearchDropdown();
        };
        _searchBox.LostFocus += (_, _) => { searchWrap.BorderBrush = Ui.B(t.Border); HideSearchSuggest(); };

        _updateTopBtn = Ui.Btn(Ui.Row(5, Ui.Icon(Icons.Download, 14, Ui.B(t.OnAccent)), Ui.Text("发现新版本", 12, FontWeight.SemiBold, Ui.B(t.OnAccent))),
            OpenUpdateDetails, "chip", bg: Ui.B(t.Accent), radius: 17, padding: new Thickness(11, 0), height: 34,
            tip: "发现新版本，点击查看更新详情");
        _updateTopBtn.IsVisible = _updateAvailable;
        _updateTopBtn.Margin = new Thickness(0, 0, 2, 0);
        _sleepIndicatorText = Ui.Text(string.Empty, 11.5, FontWeight.SemiBold, Ui.B(t.Accent));
        _sleepIndicatorTopBtn = Ui.Btn(Ui.Row(5, Ui.Icon(Icons.Timer, 13, Ui.B(t.Accent)), _sleepIndicatorText),
            CancelSleepTimer, "chip", bg: Ui.B(t.AccentSoft), radius: 17, padding: new Thickness(10, 0), height: 34,
            tip: "定时关闭进行中，点击取消");
        _sleepIndicatorTopBtn.IsVisible = false;
        UpdateSleepIndicator();
        var actions = Ui.Row(6,
            _sleepIndicatorTopBtn,
            _updateTopBtn,
            BuildDesktopLyricsButton(),
            BuildQueueButton(),
            Ui.IconButton(Icons.Settings, "设置 (⌘,)", () => OpenSettings(), 36, 19, t.TextSecondary, t.Hover, 11));
        actions.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(actions, 3);
        grid.Children.Add(actions);

        return new Border
        {
            Background = Brushes.Transparent,
            Child = grid
        };
    }

    private Button BuildDesktopLyricsButton()
    {
        var t = AppTheme.Current;
        bool enabled = _desktopLyrics?.IsVisible == true;
        _desktopLyricsBtn = Ui.IconButton(Icons.Desktop, enabled ? "关闭桌面歌词" : "显示桌面歌词", ToggleDesktopLyrics, 36, 18,
            enabled ? t.Accent : t.TextSecondary, enabled ? t.AccentSoft : t.Hover, 11);
        return _desktopLyricsBtn;
    }

    private Button BuildQueueButton()
    {
        var t = AppTheme.Current;
        _queueBtn = Ui.IconButton(Icons.Queue, "播放队列", ToggleQueue, 36, 19,
            _isQueueOpen ? t.Accent : t.TextSecondary, _isQueueOpen ? t.AccentSoft : t.Hover, 11);
        return _queueBtn;
    }

    private void UpdateTopBar()
    {
        if (_topTitleText == null) return;
        _topTitleText.Text = _viewTitle;
        if (_backBtn != null) _backBtn.IsVisible = _navHistory.Count > 0;
    }

    private void RegisterScroller(ScrollViewer sv)
    {
        _scrollers.Add(sv);
        ConstrainScroller(sv);
    }

    private void ConstrainScroller(ScrollViewer sv)
    {
        // Derive from the window width so the value is already correct inside SizeChanged before the
        // child layout pass has updated _contentArea.Bounds (otherwise carousels overflow after resizing).
        double available = Bounds.Width - (_isSidebarCollapsed ? 78 : 256);
        if (available < 200) available = _contentArea.Bounds.Width > 100 ? _contentArea.Bounds.Width : 1004;
        if (available > 100) sv.Width = Math.Max(200, available - 56 - 12);
    }

    // =====================================================================
    // Player bar
    // =====================================================================
    private Border BuildPlayerBar()
    {
        var t = AppTheme.Current;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("244,*,244"), ColumnSpacing = 10 };

        // Left: cover + title + artist + like — the whole column is vertically centred like the other two.
        var left = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var coverUrl = _currentTrack?.CoverUrl ?? string.Empty;
        var cover = Ui.Cover(coverUrl, 58, 13);
        cover.VerticalAlignment = VerticalAlignment.Center;
        // Replace with a live AsyncImage reference so cover updates don't need rebuilds
        _miniCover = FindAsyncImage(cover);
        // Clicking the album cover enters the immersive lyrics page (same action as the lyrics button).
        var coverHover = new Border
        {
            Background = AppTheme.Brush(AppTheme.C("#66000000")), CornerRadius = new CornerRadius(13), Opacity = 0,
            IsHitTestVisible = false, Child = Ui.Icon(Icons.Lyrics, 21, Brushes.White)
        };
        coverHover.Transitions = new Transitions { new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(140) } };
        var coverContent = new Grid { Width = 58, Height = 58 };
        coverContent.Children.Add(cover);
        coverContent.Children.Add(coverHover);
        var coverBtn = Ui.Btn(coverContent, OpenLyricsView, "icon", width: 58, height: 58, padding: new Thickness(0), radius: 13, tip: "点击专辑封面进入歌词页");
        coverBtn.VerticalAlignment = VerticalAlignment.Center;
        coverBtn.PointerEntered += (_, _) => coverHover.Opacity = 1;
        coverBtn.PointerExited += (_, _) => coverHover.Opacity = 0;
        left.Children.Add(coverBtn);

        _miniTitle = Ui.Text(_currentTrack?.Name ?? "还没有播放歌曲", 14, FontWeight.SemiBold, Ui.B(t.TextPrimary));
        _miniTitle.MaxWidth = 128;
        _miniArtist = Ui.Text(_currentTrack?.Artists ?? "选择一首歌开始聆听", 11.5, fg: Ui.B(t.TextSecondary));
        _miniArtist.MaxWidth = 128;
        var info = Ui.Col(3, _miniTitle, _miniArtist);
        info.VerticalAlignment = VerticalAlignment.Center;
        info.Margin = new Thickness(2, 0, 0, 0);
        Grid.SetColumn(info, 1);
        left.Children.Add(info);

        bool liked = _currentTrack != null && IsTrackLiked(_currentTrack);
        _miniLikeBtn = Ui.IconButton(liked ? Icons.Heart : Icons.HeartOutline, "喜欢", () => _ = ToggleLikeCurrentAsync(), 32, 19,
            liked ? t.Accent : t.TextSecondary, t.Hover, 9);
        _miniLikeBtn.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_miniLikeBtn, 2);
        left.Children.Add(_miniLikeBtn);
        grid.Children.Add(left);

        // Center: controls + progress — explicitly centred vertically so both rows sit on the pill's mid-line.
        var center = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 5, Margin = new Thickness(2, 0), VerticalAlignment = VerticalAlignment.Center };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _modeBtn = Ui.IconButton(PlayModeIcon(_player.Mode), PlayModeTip(_player.Mode), CyclePlayMode, 32, 18, t.TextSecondary, t.Hover, 9);
        var prev = Ui.IconButton(Icons.Prev, "上一首", () => _ = PreviousTrackAsync(), 34, 21, t.TextPrimary, t.Hover, 10);
        _playPauseBtn = Ui.Btn(Ui.Icon(_player.IsPlaying ? Icons.Pause : Icons.Play, 20, Ui.B(t.OnAccent)), () => _ = TogglePlayPauseAsync(),
            "primary", width: 42, height: 42, bg: Ui.B(t.Accent), radius: 21, padding: new Thickness(0), tip: _player.IsPlaying ? "暂停" : "播放");
        var next = Ui.IconButton(Icons.Next, "下一首", () => _ = NextTrackAsync(), 34, 21, t.TextPrimary, t.Hover, 10);
        _lyricsBtn = Ui.IconButton(Icons.Lyrics, "歌词页", ToggleLyricsView, 32, 19,
            _isLyricsOpen ? t.Accent : t.TextSecondary, _isLyricsOpen ? t.AccentSoft : t.Hover, 9);
        _modeBtn.VerticalAlignment = VerticalAlignment.Center;
        prev.VerticalAlignment = VerticalAlignment.Center;
        _playPauseBtn.VerticalAlignment = VerticalAlignment.Center;
        next.VerticalAlignment = VerticalAlignment.Center;
        _lyricsBtn.VerticalAlignment = VerticalAlignment.Center;
        controls.Children.Add(_modeBtn);
        controls.Children.Add(prev);
        controls.Children.Add(_playPauseBtn);
        controls.Children.Add(next);
        controls.Children.Add(_lyricsBtn);
        center.Children.Add(controls);

        var progressRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 9, Margin = new Thickness(0, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        _timeCurrentText = Ui.Text("00:00", 11, fg: Ui.B(t.TextMuted));
        _timeCurrentText.Width = 36;
        _timeCurrentText.TextAlignment = TextAlignment.Right;
        progressRow.Children.Add(_timeCurrentText);
        _progressSlider = new Slider
        {
            Minimum = 0, Maximum = 1, Value = 0,
            Height = 16, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0)
        };
        _progressSlider.Classes.Add("compact");
        _progressSlider.PointerPressed += (_, _) => { _draggingProgress = true; };
        _progressSlider.PointerReleased += (_, _) =>
        {
            if (_draggingProgress && _currentTrack != null)
            {
                _draggingProgress = false;
                var dur = EffectiveDuration();
                if (dur.TotalSeconds > 0) _player.Seek(TimeSpan.FromSeconds(Math.Clamp(_progressSlider.Value, 0, dur.TotalSeconds)));
            }
        };
        _progressSlider.ValueChanged += (_, e) =>
        {
            if (_syncingProgress) return;
            if (_timeCurrentText != null) _timeCurrentText.Text = Ui.FormatDuration(TimeSpan.FromSeconds(e.NewValue));
        };
        Grid.SetColumn(_progressSlider, 1);
        progressRow.Children.Add(_progressSlider);
        _timeTotalText = Ui.Text("00:00", 11, fg: Ui.B(t.TextMuted));
        _timeTotalText.Width = 36;
        Grid.SetColumn(_timeTotalText, 2);
        progressRow.Children.Add(_timeTotalText);
        Grid.SetRow(progressRow, 1);
        center.Children.Add(progressRow);
        Grid.SetColumn(center, 1);
        grid.Children.Add(center);

        // Right: quality, volume, queue
        var right = Ui.Row(5);
        right.HorizontalAlignment = HorizontalAlignment.Right;
        right.VerticalAlignment = VerticalAlignment.Center;
        _qualityText = Ui.Text(CurrentQualityLabel(), 11, FontWeight.SemiBold, Ui.B(t.Accent));
        var qualityBtn = Ui.Btn(_qualityText, ShowQualityMenu, "chip", bg: Ui.B(t.AccentSoft), radius: 9,
            padding: new Thickness(8, 5), tip: "切换播放音质");
        qualityBtn.VerticalAlignment = VerticalAlignment.Center;
        right.Children.Add(qualityBtn);

        _muteBtn = Ui.IconButton(_player.IsMuted ? Icons.Mute : Icons.Volume, _player.IsMuted ? "取消静音" : "静音",
            ToggleMute, 30, 18, t.TextSecondary, t.Hover, 8);
        _muteBtn.VerticalAlignment = VerticalAlignment.Center;
        right.Children.Add(_muteBtn);
        _volumeSlider = new Slider
        {
            Minimum = 0, Maximum = 1, Value = _player.IsMuted ? 0 : _player.Volume, Width = 62,
            Height = 16, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center
        };
        _volumeSlider.Classes.Add("compact");
        _syncingVolume = true;
        _volumeSlider.ValueChanged += (_, e) =>
        {
            if (_syncingVolume) return;
            _player.Volume = e.NewValue;
            if (_player.IsMuted && e.NewValue > 0.001)
            {
                _player.IsMuted = false;
                if (_muteBtn != null) _muteBtn.Content = Ui.Icon(Icons.Volume, 18, Ui.B(t.TextSecondary));
            }
            SaveSettings();
        };
        _syncingVolume = false;
        right.Children.Add(_volumeSlider);
        _queueBtn = Ui.IconButton(Icons.Queue, "播放队列", ToggleQueue, 30, 19,
            _isQueueOpen ? t.Accent : t.TextSecondary, _isQueueOpen ? t.AccentSoft : t.Hover, 9);
        _queueBtn.VerticalAlignment = VerticalAlignment.Center;
        right.Children.Add(_queueBtn);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);

        var layers = new Grid { ClipToBounds = true };
        var intensity = NormalizeGlassIntensity(_settings.GlassIntensity);
        if (intensity != "Off")
        {
            _playerGlass = new LiquidGlassPanel
            {
                Strength = intensity == "High" ? 2 : 1,
                Radius = 24,
                IsHitTestVisible = false
            };
            layers.Children.Add(_playerGlass);
            _playerGlassTint = new Border
            {
                IsHitTestVisible = false,
                Background = Ui.B(AppTheme.WithAlpha(t.PlayerBg, GlassTintAlpha()))
            };
            layers.Children.Add(_playerGlassTint);
        }
        else
        {
            layers.Children.Add(new Border
            {
                IsHitTestVisible = false,
                Background = Ui.B(AppTheme.WithAlpha(t.PlayerBg, t.IsDark ? 0.88 : 0.93))
            });
        }
        grid.Margin = new Thickness(16, 0);
        layers.Children.Add(grid);

        return new Border
        {
            Background = Brushes.Transparent,
            BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(24),
            BoxShadow = Ui.Shadow(t.IsDark ? (byte)80 : (byte)36, 30, 10),
            ClipToBounds = true,
            Child = layers
        };
    }

    private static string NormalizeGlassIntensity(string? value) =>
        value != null && value.Equals("High", StringComparison.OrdinalIgnoreCase) || value != null && value.Equals("Strong", StringComparison.OrdinalIgnoreCase)
            ? "High"
            : value != null && value.Equals("Off", StringComparison.OrdinalIgnoreCase) ? "Off" : "Standard";

    private double GlassTintAlpha()
    {
        string intensity = NormalizeGlassIntensity(_settings.GlassIntensity);
        double opacity = Math.Clamp(_settings.GlassOpacity, 0.2, 1.0);
        return intensity == "High" ? 0.27 + 0.31 * opacity : 0.43 + 0.29 * opacity;
    }

    private bool GlassVisible => !_isLyricsOpen && _playerGlass != null && NormalizeGlassIntensity(_settings.GlassIntensity) != "Off";

    private void UpdateGlassTimers()
    {
        if (_glassCaptureTimer == null) return;
        if (GlassVisible)
        {
            _glassCaptureTimer.Start();
        }
        else
        {
            _glassCaptureTimer.Stop();
        }
    }

    private void ApplyGlassOpacityLive()
    {
        if (_playerGlassTint != null)
            _playerGlassTint.Background = Ui.B(AppTheme.WithAlpha(AppTheme.Current.PlayerBg, GlassTintAlpha()));
    }

    /// <summary>Captures the content behind the floating player pill for the liquid-glass refraction shader.</summary>
    private void CaptureGlassBackdrop()
    {
        if (!GlassVisible || _playerGlass == null) return;
        if (Interlocked.Exchange(ref _glassCapturing, 1) == 1) return;
        _glassDirty = false;
        try
        {
            double w = _bodyGrid.Bounds.Width, h = _bodyGrid.Bounds.Height;
            if (w < 40 || h < 40) return;
            const double scale = 0.6;
            int pw = Math.Max(2, (int)Math.Round(w * scale)), ph = Math.Max(2, (int)Math.Round(h * scale));
            using var rtb = new RenderTargetBitmap(new PixelSize(pw, ph), new Vector(96 * scale, 96 * scale));
            rtb.Render(_bodyGrid);
            byte[] pixels = new byte[pw * ph * 4];
            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                rtb.CopyPixels(new PixelRect(0, 0, pw, ph), handle.AddrOfPinnedObject(), pixels.Length, pw * 4);
            }
            finally { handle.Free(); }
            var pos = _playerHost.TranslatePoint(new Point(0, 0), _bodyGrid) ?? new Point(0, 0);
            double snapScale = (double)pw / w;
            _playerGlass.SetBackdrop(pixels, pw, ph, (float)(pos.X * snapScale), (float)(pos.Y * snapScale), (float)snapScale);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("LiquidGlass", ex.Message);
        }
        finally { Interlocked.Exchange(ref _glassCapturing, 0); }
    }

    private static AsyncImage? FindAsyncImage(Control root)
    {
        if (root is AsyncImage img) return img;
        if (root is Border b && b.Child != null)
        {
            var found = FindAsyncImage(b.Child);
            if (found != null) return found;
        }
        if (root is Panel p)
        {
            foreach (var c in p.Children)
            {
                var found = FindAsyncImage(c);
                if (found != null) return found;
            }
        }
        if (root is ContentControl cc && cc.Content is Control child)
            return FindAsyncImage(child);
        return null;
    }

    private string ExclusiveStatusString()
    {
        if (MacNative.IsExclusiveAudioActive())
        {
            string name = MacNative.ExclusiveAudioDeviceName();
            return $"当前状态：已独占「{(string.IsNullOrWhiteSpace(name) ? "CoreAudio 输出设备" : name)}」——其他应用暂时无法向该设备发声";
        }
        if (!_settings.EnableExclusiveOutput) return "当前状态：未启用（使用 CoreAudio 共享输出）";
        if (_player.IsPlaying) return "当前状态：独占请求未成功（设备可能被占用），已回退到共享输出";
        return "当前状态：已开启，将在播放时自动独占当前输出设备";
    }

    private void UpdateExclusiveStatusText()
    {
        if (_exclusiveStatusText != null)
        {
            var t = AppTheme.Current;
            _exclusiveStatusText.Text = ExclusiveStatusString();
            _exclusiveStatusText.Foreground = Ui.B(MacNative.IsExclusiveAudioActive() ? t.Good : t.TextSecondary);
        }
    }

    private void SyncExclusiveOutputToPlayback()
    {
        if (_exclusiveReleaseTimer == null)
        {
            _exclusiveReleaseTimer = new DispatcherTimer();
            _exclusiveReleaseTimer.Tick += (_, _) =>
            {
                _exclusiveReleaseTimer.Stop();
                if (!_player.IsPlaying) ReleaseExclusiveAudio();
                UpdateExclusiveStatusText();
            };
        }
        bool want = _settings.EnableExclusiveOutput && _player.IsPlaying && !_isReallyQuitting;
        if (want)
        {
            _exclusiveReleaseTimer.Stop();
            AcquireExclusiveAudio(announce: false);
        }
        else
        {
            // Releasing Hog Mode makes CoreAudio reset its shared stream. Delay the release until the
            // pause fade-out has finished, so the fade stays audible; resuming before then keeps the lock.
            _exclusiveReleaseTimer.Stop();
            _exclusiveReleaseTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(0, _settings.PauseFadeMs) + 260);
            _exclusiveReleaseTimer.Start();
        }
        UpdateExclusiveStatusText();
    }

    private bool AcquireExclusiveAudio(bool announce)
    {
        if (!_settings.EnableExclusiveOutput) return false;
        if (MacNative.IsExclusiveAudioActive())
        {
            UpdateExclusiveStatusText();
            return true;
        }
        string? preferred = string.IsNullOrWhiteSpace(_settings.PreferredAudioDeviceName) ? null : _settings.PreferredAudioDeviceName;
        var (ok, message) = MacNative.AcquireExclusiveAudio(preferred);
        DiagnosticLogger.Info("ExclusiveAudio", message);
        if (ok)
        {
            if (announce) ShowToast("独占输出已启用：" + MacNative.ExclusiveAudioDeviceName(), 2.4);
        }
        else if (announce)
        {
            ShowToast($"独占输出不可用：{message}，已使用共享输出", 3.2);
        }
        UpdateExclusiveStatusText();
        return ok;
    }

    private void ReleaseExclusiveAudio()
    {
        if (MacNative.IsExclusiveAudioActive())
        {
            MacNative.ReleaseExclusiveAudio();
            DiagnosticLogger.Info("ExclusiveAudio", "独占输出已释放，恢复共享输出");
        }
        UpdateExclusiveStatusText();
    }

    private string CurrentQualityLabel()
    {
        if (_activeViewKey == "local" || _currentTrack?.Source == MusicSource.Local) return "本地";
        var src = _currentTrack?.Source ?? _activeSource;
        if (src == MusicSource.Local) return "本地";
        return _currentActualQuality.ToBadgeText(src);
    }

    private static string PlayModeIcon(PlayMode mode) => mode switch
    {
        PlayMode.SingleLoop => Icons.RepeatOne,
        PlayMode.Shuffle => Icons.Shuffle,
        PlayMode.Heartbeat => Icons.Heartbeat,
        _ => Icons.Repeat
    };

    private static string PlayModeTip(PlayMode mode) => mode switch
    {
        PlayMode.SingleLoop => "单曲循环",
        PlayMode.Shuffle => "随机播放",
        PlayMode.Heartbeat => "心动模式",
        _ => "列表循环"
    };

    private void UpdatePlayerBarVisuals()
    {
        if (_miniTitle == null) return;
        var t = AppTheme.Current;
        if (_currentTrack != null)
        {
            _miniTitle.Text = _currentTrack.Name;
            _miniArtist!.Text = string.IsNullOrWhiteSpace(_currentTrack.Artists) ? "未知歌手" : _currentTrack.Artists;
            if (_miniCover != null && _miniCover.SourceUrl != _currentTrack.CoverUrl) _miniCover.SourceUrl = _currentTrack.CoverUrl;
            bool liked = IsTrackLiked(_currentTrack);
            if (_miniLikeBtn != null)
            {
                _miniLikeBtn.Content = Ui.Icon(liked ? Icons.Heart : Icons.HeartOutline, 19, Ui.B(liked ? t.Accent : t.TextSecondary));
                ToolTip.SetTip(_miniLikeBtn, liked ? "取消喜欢" : "喜欢");
            }
            if (_timeTotalText != null) _timeTotalText.Text = Ui.FormatDuration(EffectiveDuration());
        }
        else
        {
            _miniTitle.Text = "还没有播放歌曲";
            _miniArtist!.Text = "选择一首歌开始聆听";
            if (_miniLikeBtn != null) _miniLikeBtn.Content = Ui.Icon(Icons.HeartOutline, 19, Ui.B(t.TextSecondary));
        }
        if (_playPauseBtn != null)
        {
            _playPauseBtn.Content = Ui.Icon(_player.IsPlaying ? Icons.Pause : Icons.Play, 20, Ui.B(AppTheme.Current.OnAccent));
            ToolTip.SetTip(_playPauseBtn, _player.IsPlaying ? "暂停" : "播放");
        }
        if (_modeBtn != null)
        {
            _modeBtn.Content = Ui.Icon(PlayModeIcon(_player.Mode), 18, Ui.B(t.TextSecondary));
            ToolTip.SetTip(_modeBtn, PlayModeTip(_player.Mode));
        }
        if (_qualityText != null) _qualityText.Text = CurrentQualityLabel();
        if (_lyricsBtn != null)
        {
            bool on = _isLyricsOpen;
            _lyricsBtn.Content = Ui.Icon(Icons.Lyrics, 19, Ui.B(on ? t.Accent : t.TextSecondary));
            _lyricsBtn.Background = on ? Ui.B(t.AccentSoft) : Brushes.Transparent;
        }
    }

    private void UpdatePlayButton()
    {
        if (_playPauseBtn == null) return;
        _playPauseBtn.Content = Ui.Icon(_player.IsPlaying ? Icons.Pause : Icons.Play, 20, Ui.B(AppTheme.Current.OnAccent));
        ToolTip.SetTip(_playPauseBtn, _player.IsPlaying ? "暂停" : "播放");
    }

    // =====================================================================
    // Toast & dialogs
    // =====================================================================
    private DateTime _lastUiErrorToastUtc = DateTime.MinValue;

    public void NotifyUnhandledUiError()
    {
        try
        {
            if ((DateTime.UtcNow - _lastUiErrorToastUtc).TotalSeconds < 8) return;
            _lastUiErrorToastUtc = DateTime.UtcNow;
            ShowToast("界面刚刚遇到一个小异常，已自动恢复；播放不受影响", 2.6);
        }
        catch { }
    }

    private void ShowToast(string message, double seconds = 2.8)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        _toastCts?.Cancel();
        var cts = new CancellationTokenSource();
        _toastCts = cts;
        _toastHost.Children.Clear();
        var text = new TextBlock
        {
            Text = message, FontSize = 13, FontWeight = FontWeight.Medium,
            Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxWidth = 520,
            TextAlignment = TextAlignment.Center
        };
        var pill = new Border
        {
            Background = AppTheme.Brush(AppTheme.C("#EB1E1D24")),
            CornerRadius = new CornerRadius(18), Padding = new Thickness(20, 10),
            Child = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 124),
            BoxShadow = Ui.Shadow(70, 22, 8), MaxWidth = 600
        };
        _toastHost.Children.Add(pill);
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), cts.Token);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (!cts.IsCancellationRequested && _toastHost.Children.Contains(pill)) _toastHost.Children.Remove(pill);
                });
            }
            catch (OperationCanceledException) { }
        });
    }

    private void ShowDialogCard(Control card, bool dim = true, bool closeOnBackdrop = true)
    {
        _dialogHost.Children.Clear();
        _dialogHost.IsVisible = true;
        _dialogHost.IsHitTestVisible = true;
        var layer = new Grid();
        if (dim)
        {
            var backdrop = new Border { Background = AppTheme.Brush(AppTheme.C("#73000000")) };
            if (closeOnBackdrop) backdrop.PointerPressed += (_, _) => CloseDialog();
            layer.Children.Add(backdrop);
        }
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        layer.Children.Add(card);
        _dialogHost.Children.Add(layer);
    }

    private void CloseDialog()
    {
        _loginCts?.Cancel();
        _loginGeneration++;
        _dialogHost.Children.Clear();
        _dialogHost.IsVisible = false;
        bool refresh = _isSettingsOpen || _isAccountDialogOpen || _isCreatePlaylistOpen;
        _isSettingsOpen = false;
        _isAccountDialogOpen = false;
        _isCreatePlaylistOpen = false;
        if (refresh)
        {
            RefreshSidebar();
            RefreshTopBarButtons();
            UpdatePlayerBarVisuals();
        }
    }

    private void OpenAccountOrLogin()
    {
        if (IsLoggedIn(_activeSource)) RenderAccountDialog();
        else ShowLoginOverlay(_activeSource);
    }

    private void RefreshSidebar()
    {
        _glassDirty = true;
        var old = _sidebarHost;
        _sidebarHost = BuildSidebar();
        Grid.SetColumn(_sidebarHost, 0);
        int idx = _bodyGrid.Children.IndexOf(old);
        if (idx >= 0) _bodyGrid.Children[idx] = _sidebarHost;
    }

    private void RefreshTopBarButtons()
    {
        var t = AppTheme.Current;
        bool enabled = _desktopLyrics?.IsVisible == true;
        if (_desktopLyricsBtn != null)
        {
            _desktopLyricsBtn.Content = Ui.Icon(Icons.Desktop, 18, Ui.B(enabled ? t.Accent : t.TextSecondary));
            _desktopLyricsBtn.Background = enabled ? Ui.B(t.AccentSoft) : Brushes.Transparent;
        }
        if (_queueBtn != null)
        {
            _queueBtn.Content = Ui.Icon(Icons.Queue, 19, Ui.B(_isQueueOpen ? t.Accent : t.TextSecondary));
            _queueBtn.Background = _isQueueOpen ? Ui.B(t.AccentSoft) : Brushes.Transparent;
        }
        if (_updateTopBtn != null) _updateTopBtn.IsVisible = _updateAvailable;
    }

    private void OpenUpdateDetails()
    {
        OpenSettings("about");
    }
}
