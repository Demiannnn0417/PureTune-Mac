using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;
using PureTune.Mac.Services;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    private string _homeError = string.Empty;

    private void UpdateGreeting()
    {
        var now = DateTime.Now;
        string[] week = ["星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六"];
        _homeDate = $"{now.Month}月{now.Day}日 {week[(int)now.DayOfWeek]}";
        string hello = now.Hour switch
        {
            < 6 => "夜深了",
            < 11 => "早上好",
            < 14 => "中午好",
            < 18 => "下午好",
            _ => "晚上好"
        };
        string name = _activeSource == MusicSource.QQ
            ? (_qq.HasCookie && !string.IsNullOrWhiteSpace(_qq.Nickname) ? _qq.Nickname : "音乐探索者")
            : (_api.CurrentUser.IsLoggedIn && !string.IsNullOrWhiteSpace(_api.CurrentUser.Nickname) ? _api.CurrentUser.Nickname : "音乐探索者");
        _homeGreeting = $"{hello}，{name}";
    }

    // =====================================================================
    // Startup & source switching
    // =====================================================================
    private async Task LoadStartupLibraryAndHomeAsync()
    {
        UpdateGreeting();
        _discoverOffset = (DateTime.Now.DayOfYear * 12) % 84;
        RestoreLastSession();
        _viewTitle = "发现音乐";
        UpdateTopBar();
        RenderDiscoverLoading();

        try
        {
            await LoadSourceDataAsync(_activeSource, initial: true);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Startup", "Initial load failed", ex);
            _homeError = "加载失败，请检查网络后重试";
            if (_activeViewKey == "discover") RenderDiscover();
        }
    }

    private async Task LoadSourceDataAsync(MusicSource source, bool initial = false)
    {
        _libraryLoading = true;
        _libraryLoadingLabel = "正在同步歌单...";
        _libraryLoadedForSource = false;
        _homeError = string.Empty;
        if (!initial) RefreshSidebar();

        try
        {
            if (source == MusicSource.Netease)
            {
                try
                {
                    await _api.RefreshUserProfileAsync();
                }
                catch (Exception ex) { DiagnosticLogger.Warn("Netease", ex.Message); }
                UpdateGreeting();
                await Task.WhenAll(LoadNeteaseLibraryAsync(), LoadNeteaseDiscoverAsync());
            }
            else
            {
                if (_qq.HasCookie)
                {
                    try { await _qq.LoadProfileAsync(); } catch (Exception ex) { DiagnosticLogger.Warn("QQ", ex.Message); }
                }
                UpdateGreeting();
                await Task.WhenAll(LoadQQLibraryAsync(), LoadQQDiscoverAsync());
            }
            _libraryLoadedForSource = true;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Startup", $"Load source {source} failed", ex);
            _homeError = "加载失败，请检查网络或代理设置后重试";
        }
        finally
        {
            _libraryLoading = false;
            _libraryLoadingLabel = string.Empty;
            RefreshSidebar();
            UpdateTopBar();
            if (_activeViewKey == "discover" && _activeSource == source) RenderDiscover();
            if (initial) _ = RefreshCoverPaletteFromCurrentAsync();
        }
    }

    private async Task LoadNeteaseLibraryAsync()
    {
        var user = _api.CurrentUser;
        _createdPlaylists.Clear();
        _favPlaylists.Clear();
        _favAlbums.Clear();
        RemoveLikedKeys(k => k.StartsWith("NE:", StringComparison.Ordinal));

        if (user.IsLoggedIn)
        {
            try
            {
                var lists = await _api.GetUserPlaylistsAsync(user.UserId);
                foreach (var pl in lists)
                {
                    if (pl.IsMine) _createdPlaylists.Add(pl);
                    else _favPlaylists.Add(pl);
                }
                // Sort liked playlist ("我喜欢的音乐") to the top
                var liked = _createdPlaylists.FirstOrDefault(p => p.Name.Contains("喜欢", StringComparison.Ordinal));
                if (liked != null && _createdPlaylists.IndexOf(liked) > 0)
                {
                    _createdPlaylists.Remove(liked);
                    _createdPlaylists.Insert(0, liked);
                }
            }
            catch (Exception ex) { DiagnosticLogger.Warn("NeteaseLibrary", ex.Message); }

            try
            {
                var ids = await _api.GetLikedSongIdsAsync(user.UserId);
                foreach (var id in ids) _likedKeys.Add($"NE:{id}");
            }
            catch (Exception ex) { DiagnosticLogger.Warn("NeteaseLiked", ex.Message); }

            try
            {
                var albums = await _api.GetCollectedAlbumsAsync(40);
                foreach (var al in albums) _favAlbums.Add(al);
            }
            catch (Exception ex) { DiagnosticLogger.Warn("NeteaseAlbums", ex.Message); }
        }
    }

    private async Task LoadQQLibraryAsync()
    {
        _createdPlaylists.Clear();
        _favPlaylists.Clear();
        _favAlbums.Clear();
        RemoveLikedKeys(k => k.StartsWith("QQ:", StringComparison.Ordinal));
        if (!_qq.HasCookie) return;

        try
        {
            var lists = await _qq.GetUserPlaylistsAsync();
            var liked = lists.FirstOrDefault(p => string.Equals(p.ExternalId, "liked", StringComparison.OrdinalIgnoreCase));
            foreach (var pl in lists)
            {
                if (ReferenceEquals(pl, liked) || pl.ExternalId == "liked") _createdPlaylists.Add(pl);
                else if (pl.IsMine) _createdPlaylists.Add(pl);
                else _favPlaylists.Add(pl);
            }
            if (liked != null && _createdPlaylists.IndexOf(liked) > 0)
            {
                _createdPlaylists.Remove(liked);
                _createdPlaylists.Insert(0, liked);
            }
        }
        catch (Exception ex) { DiagnosticLogger.Warn("QQLibrary", ex.Message); }

        try
        {
            var albums = await _qq.GetCollectedAlbumsAsync(40);
            foreach (var al in albums) _favAlbums.Add(al);
        }
        catch (Exception ex) { DiagnosticLogger.Warn("QQAlbums", ex.Message); }

        // Liked song IDs light up hearts across QQ lists. Failure is non-fatal.
        try
        {
            var liked = await _qq.GetPlaylistSongsAsync("liked", 201, requireComplete: false);
            _qqLikedIds = liked.Select(t => t.ExternalId).Where(x => !string.IsNullOrEmpty(x)).ToHashSet(StringComparer.Ordinal);
            foreach (var id in _qqLikedIds) _likedKeys.Add($"QQ:{id}");
        }
        catch (Exception ex) { DiagnosticLogger.Warn("QQLiked", ex.Message); }
    }

    private async Task LoadNeteaseDiscoverAsync()
    {
        var personalizedTask = SafeAsync(() => _api.GetPersonalizedPlaylistsAsync(14));
        var topTask = SafeAsync(() => _api.GetTopPlaylistsAsync(14, _discoverOffset));
        var chartsTask = SafeAsync(() => _api.GetTopListsAsync(6));
        var newSongsTask = SafeAsync(() => _api.GetPersonalizedNewSongsAsync(10));
        var dailyTask = _api.CurrentUser.IsLoggedIn ? SafeAsync(() => _api.GetDailyRecommendSongsAsync()) : Task.FromResult(new List<TrackItem>());

        await Task.WhenAll(personalizedTask, topTask, chartsTask, newSongsTask, dailyTask);
        _discoverPlaylists = personalizedTask.Result;
        _discoverRow2 = topTask.Result;
        _topLists = chartsTask.Result;
        _newSongs = newSongsTask.Result;
        _dailyPreview = dailyTask.Result;
        PruneLikedForNewSource();

        if (_discoverPlaylists.Count == 0 && _discoverRow2.Count == 0 && _newSongs.Count == 0)
            _homeError = "没有获取到推荐内容，请检查网络后重试";
    }

    private async Task LoadQQDiscoverAsync()
    {
        var row1 = SafeAsync(() => _qq.GetRecommendPlaylistsAsync(14, _discoverOffset));
        var row2 = SafeAsync(() => _qq.GetRecommendPlaylistsAsync(14, _discoverOffset + 14));
        var newSongs = SafeAsync(() => _qq.GetNewSongsAsync(5));
        var radar = SafeAsync(() => _qq.GetRadarSongsAsync(1));
        var daily = _qq.HasCookie ? SafeAsync(() => _qq.GetDailyRecommendAsync()) : Task.FromResult(new List<TrackItem>());
        await Task.WhenAll(row1, row2, newSongs, radar, daily);
        _discoverPlaylists = row1.Result;
        _discoverRow2 = row2.Result;
        _newSongs = newSongs.Result;
        _dailyPreview = daily.Result.Count > 0 ? daily.Result : radar.Result;
        _topLists = new List<PlaylistItem>();
        if (_discoverPlaylists.Count == 0 && _newSongs.Count == 0)
            _homeError = "没有获取到 QQ 音乐推荐内容，请检查网络后重试";
    }

    private static async Task<List<T>> SafeAsync<T>(Func<Task<List<T>>> action)
    {
        try { return await action(); }
        catch (Exception ex) { DiagnosticLogger.Warn("Home", ex.Message); return new List<T>(); }
    }

    private void PruneLikedForNewSource()
    {
        string prefix = _activeSource == MusicSource.QQ ? "QQ:" : "NE:";
        // Keep heart state for both sources; nothing to prune. Present for symmetry with future cache limits.
        _ = prefix;
    }

    private async Task SwitchSourceAsync(MusicSource source)
    {
        if (_activeSource == source) return;
        _activeSource = source;
        _settings.LastMusicSource = source.ToString();
        _player.Quality = GetPreferredQuality(source);
        _currentActualQuality = _player.Quality;
        SaveSettings();

        // Sources are isolated; stop playback and clear the visible queue.
        try
        {
            _player.StopImmediatelyForSwitch();
            _player.SetQueueAndSelect(Array.Empty<TrackItem>(), new TrackItem());
        }
        catch { }
        _currentTrack = null;
        _currentQueueName = string.Empty;
        _lyrics = new List<LyricLine>();
        _activeLyric = -1;
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _searchKeyword = string.Empty;
        _navHistory.Clear();
        _libraryLoadedForSource = false;
        _createdPlaylists.Clear();
        _favPlaylists.Clear();
        _favAlbums.Clear();
        _discoverPlaylists = new List<PlaylistItem>();
        _discoverRow2 = new List<PlaylistItem>();
        _topLists = new List<PlaylistItem>();
        _newSongs = new List<TrackItem>();
        _dailyPreview = new List<TrackItem>();

        _activeViewKey = "discover";
        _viewTitle = "发现音乐";
        _viewSubtitle = string.Empty;
        if (_searchBox != null) _searchBox.Text = string.Empty;
        UpdateTopBar();
        UpdatePlayerBarVisuals();
        RefreshSidebar();
        RestoreLastSession(onlyRestoreMatchingSource: true);
        RenderDiscoverLoading();
        await LoadSourceDataAsync(source, initial: false);
        if (_isLyricsOpen) RenderImmersive();
    }

    // Used by RestoreLastSession (Player partial) to restore the persisted queue when it belongs to the active source.
    private void SetRestoredQueue(IEnumerable<TrackItem> tracks, TrackItem? selected, string queueName, double positionSeconds)
    {
        var list = tracks.ToList();
        _currentQueueName = queueName;
        if (selected != null)
        {
            _currentTrack = selected;
            _player.SetQueueAndSelect(list, selected);
            _player.PauseFadeMs = _settings.PauseFadeMs;
            // Seed the resume position through the public seek API before audio is attached.
            if (positionSeconds > 0.5) _player.Seek(TimeSpan.FromSeconds(positionSeconds));
        }
        UpdatePlayerBarVisuals();
        if (_isLyricsOpen) RenderImmersive();
    }


    // =====================================================================
    // Discover rendering
    // =====================================================================
    private void RenderDiscoveryHomeIfEmpty()
    {
        if (_activeViewKey == "discover")
        {
            if (_contentPanel.Children.Count == 0) RenderDiscover();
        }
        else
        {
            _activeViewKey = "discover";
            _viewTitle = "发现音乐";
            RenderDiscover();
        }
    }

    private void SetContent(Control content)
    {
        _filterTimer?.Stop();
        _filterTimer = null;
        _glassDirty = true;
        _fixedHost.Content = null;
        _fixedHost.IsVisible = false;
        _contentScroll.IsVisible = true;
        _contentScroll.Content = _contentPanel;
        _contentScroll.Padding = new Thickness(28, 4, 28, 122);
        _contentPanel.Children.Clear();
        _contentPanel.Children.Add(content);
        _contentScroll.Offset = new Vector(0, 0);
    }

    private void RenderDiscoverLoading()
    {
        if (_activeViewKey != "discover") return;
        UpdateGreeting();
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 14, Margin = new Thickness(0, 8, 0, 0) };
        stack.Children.Add(Ui.Muted(_homeDate, 12));
        stack.Children.Add(Ui.Text(_homeGreeting, 28, FontWeight.Bold));
        var card = Ui.Card(new StackPanel
        {
            Orientation = Orientation.Vertical, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new ProgressBar { IsIndeterminate = true, Width = 180, Height = 4, Foreground = Ui.B(AppTheme.Current.Accent) },
                Ui.Muted("正在为你准备音乐…", 13)
            }
        }, padding: new Thickness(24, 64), radius: 22, bg: Ui.B(AppTheme.Current.Card));
        card.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(card);
        SetContent(stack);
    }

    private void RenderDiscover()
    {
        _scrollers.Clear();
        _activeViewKey = "discover";
        _viewTitle = "发现音乐";
        _viewSubtitle = string.Empty;
        UpdateGreeting();
        UpdateTopBar();

        var t = AppTheme.Current;
        var root = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };

        // Greeting
        var greet = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2, Margin = new Thickness(0, 4, 0, 10) };
        greet.Children.Add(Ui.Text(_homeDate, 12, FontWeight.Medium, Ui.B(t.TextSecondary)));
        greet.Children.Add(Ui.Text(_homeGreeting, 28, FontWeight.Bold, Ui.B(t.TextPrimary)));
        root.Children.Add(greet);

        root.Children.Add(BuildDailyBanner());

        if (_homeError.Length > 0 && _discoverPlaylists.Count == 0 && _newSongs.Count == 0)
        {
            var retry = Ui.LabeledButton("重新加载", Icons.Refresh, () => _ = LoadSourceDataAsync(_activeSource));
            root.Children.Add(Ui.Card(Ui.Col(12,
                Ui.Text("推荐内容暂时没有加载出来", 16, FontWeight.SemiBold),
                Ui.Muted(_homeError, 12.5, wrap: true),
                retry), padding: new Thickness(22), radius: 18));
            SetContent(root);
            return;
        }

        if (_libraryLoading && _discoverPlaylists.Count == 0)
        {
            var loadingCard = Ui.Card(Ui.Row(12,
                new ProgressBar { IsIndeterminate = true, Width = 90, Foreground = Ui.B(t.Accent) },
                Ui.Muted("正在同步推荐内容…", 13)), padding: new Thickness(20), radius: 16);
            loadingCard.Margin = new Thickness(0, 14, 0, 0);
            root.Children.Add(loadingCard);
            SetContent(root);
            return;
        }

        if (_discoverPlaylists.Count > 0)
        {
            root.Children.Add(CardSection("今日为你推荐", "根据你的口味实时更新", _discoverPlaylists.Select(pl => PlaylistCard(pl)).ToList()));
        }

        if (_discoverRow2.Count > 0)
        {
            var shuffle = Ui.LabeledButton("换一批", Icons.Refresh, () => _ = ShuffleDiscoverAsync(), height: 32);
            root.Children.Add(CardSection("精选歌单", _activeSource == MusicSource.QQ ? "QQ 音乐精选推荐" : "网易云音乐热门精选",
                _discoverRow2.Select(pl => PlaylistCard(pl)).ToList(), shuffle));
        }

        if (_topLists.Count > 0)
        {
            root.Children.Add(CardSection("官方排行榜", "网易云音乐权威榜单", _topLists.Select(pl => ChartCard(pl)).ToList()));
        }

        if (_newSongs.Count > 0)
        {
            root.Children.Add(Ui.SectionTitle("新歌速递", _activeSource == MusicSource.QQ ? "刚刚发布的热门新歌" : "为你精选的新鲜发行"));
            // WrapPanel wraps to 4 cards on narrow windows and up to 6 on wide windows instead of a fixed
            // 5-column grid that used to force horizontal overflow at the minimum window width.
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            foreach (var song in _newSongs.Take(10))
            {
                var card = TrackCard(song, _newSongs, "新歌速递");
                card.Margin = new Thickness(0, 0, 12, 16);
                wrap.Children.Add(card);
            }
            root.Children.Add(wrap);
        }

        var footer = Ui.Muted($"数据来自{(_activeSource == MusicSource.QQ ? " QQ 音乐" : "网易云音乐")} · 仅用于个人学习与音乐播放 · 在 macOS 上使用 BASS 无缝音频引擎", 11);
        footer.HorizontalAlignment = HorizontalAlignment.Center;
        footer.Margin = new Thickness(0, 18, 0, 6);
        root.Children.Add(footer);

        SetContent(root);
    }

    private Border BuildDailyBanner()
    {
        var t = AppTheme.Current;
        Color bg1 = t.IsDark ? AppTheme.Mix(t.Card, t.Accent, t.Key == "Spotify" ? 0.12 : 0.16) : AppTheme.Mix(Colors.White, t.Accent, 0.035);
        Color bg2 = t.IsDark ? AppTheme.Mix(t.Card, t.Swatch2, t.Key == "Spotify" ? 0.08 : 0.12) : AppTheme.Mix(Colors.White, t.Swatch2, 0.075);
        var card = new Border
        {
            CornerRadius = new CornerRadius(24),
            BorderBrush = Ui.B(t.Border),
            BorderThickness = new Thickness(1),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(bg1, 0), new GradientStop(bg2, 1) }
            },
            BoxShadow = Ui.Shadow(t.IsDark ? (byte)70 : (byte)26, 30, 10),
            ClipToBounds = true,
            Height = 158
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("1.05*,1.2*,Auto"), Margin = new Thickness(26, 18, 24, 18) };
        var watermark = new TextBlock
        {
            Text = $"{DateTime.Now.Month:00}\n{DateTime.Now.Day:00}",
            FontSize = 96, FontWeight = FontWeight.Bold, Foreground = Ui.B(AppTheme.WithAlpha(t.TextPrimary, 0.055)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            LineHeight = 80, Margin = new Thickness(10, 0, 0, 0), IsHitTestVisible = false
        };
        grid.Children.Add(watermark);

        var left = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var dateLabel = _dailyPreview.Count > 0
            ? $"{_homeDate} · 每天 6:00 更新"
            : _homeDate;
        left.Children.Add(Ui.Text(dateLabel, 11.5, FontWeight.SemiBold, Ui.B(_activeSource == MusicSource.QQ ? t.Swatch2 : t.Accent)));
        left.Children.Add(Ui.Text("每日推荐", 23, FontWeight.Bold, Ui.B(t.TextPrimary)));
        string artists = _dailyPreview.Count > 0
            ? string.Join(" · ", _dailyPreview.Take(3).Select(x => string.IsNullOrWhiteSpace(x.PrimaryArtistName) ? x.Artists : x.PrimaryArtistName))
            : (_activeSource == MusicSource.QQ ? "登录 QQ 音乐后获取每日 30 首私人推荐" : "登录网易云音乐后获取每日专属推荐");
        var sub = Ui.Text(artists, 12, fg: Ui.B(t.TextSecondary));
        sub.MaxWidth = 310;
        left.Children.Add(sub);
        var buttons = Ui.Row(10,
            Ui.LabeledButton("播放", Icons.Play, () => _ = PlayDailyAsync(), primary: true, height: 34, width: 92),
            Ui.LabeledButton("查看全部", null, () => _ = OpenDailyAsync(pushHistory: true), height: 34));
        buttons.Margin = new Thickness(0, 5, 0, 0);
        left.Children.Add(buttons);
        grid.Children.Add(left);

        // Preview list
        var preview = new StackPanel { Orientation = Orientation.Vertical, Spacing = 7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        if (_dailyPreview.Count == 0)
        {
            preview.Children.Add(Ui.Muted("每日推荐会在登录后根据你的听歌偏好生成。\n点击左侧「查看全部」登录或刷新。", 12, wrap: true));
        }
        else
        {
            int idx = 1;
            foreach (var tr in _dailyPreview.Take(4))
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("26,*"), ColumnSpacing = 4 };
                row.Children.Add(Ui.Text($"{idx++:00}", 11, FontWeight.SemiBold, Ui.B(t.TextMuted)));
                var line = Ui.Text($"{tr.Name} - {tr.Artists}", 12, fg: Ui.B(t.TextPrimary));
                Grid.SetColumn(line, 1);
                row.Children.Add(line);
                preview.Children.Add(row);
            }
        }
        Grid.SetColumn(preview, 1);
        grid.Children.Add(preview);

        // Cover stack
        var coverStack = new Grid { Width = 132, Height = 112, VerticalAlignment = VerticalAlignment.Center };
        var c1 = Ui.Cover(_dailyPreview.ElementAtOrDefault(2)?.CoverUrl ?? _discoverPlaylists.ElementAtOrDefault(1)?.CoverUrl ?? _newSongs.ElementAtOrDefault(1)?.CoverUrl, 86, 14);
        c1.RenderTransform = new RotateTransform(-8);
        c1.Opacity = 0.72;
        c1.Margin = new Thickness(30, 12, 0, 0);
        var c3 = Ui.Cover(_dailyPreview.ElementAtOrDefault(1)?.CoverUrl ?? _discoverPlaylists.ElementAtOrDefault(0)?.CoverUrl ?? _newSongs.ElementAtOrDefault(0)?.CoverUrl, 92, 14);
        c3.RenderTransform = new RotateTransform(5);
        c3.Opacity = 0.86;
        c3.Margin = new Thickness(12, 6, 0, 0);
        var c2 = Ui.Cover(_dailyPreview.FirstOrDefault()?.CoverUrl ?? _discoverPlaylists.FirstOrDefault()?.CoverUrl ?? _newSongs.FirstOrDefault()?.CoverUrl, 102, 16);
        c2.Margin = new Thickness(0, 2, 0, 0);
        coverStack.Children.Add(c1);
        coverStack.Children.Add(c3);
        coverStack.Children.Add(c2);
        coverStack.Children.Add(new Border
        {
            Width = 102, Height = 102, CornerRadius = new CornerRadius(16),
            BorderBrush = AppTheme.Brush(AppTheme.WithAlpha(Colors.White, 0.55)), BorderThickness = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0),
            IsHitTestVisible = false
        });
        Grid.SetColumn(coverStack, 2);
        grid.Children.Add(coverStack);

        card.Child = grid;
        return card;
    }

    private async Task ShuffleDiscoverAsync()
    {
        if (_activeSource == MusicSource.QQ)
        {
            _discoverOffset = (_discoverOffset + 14) % 84;
            _discoverRow2 = await SafeAsync(() => _qq.GetRecommendPlaylistsAsync(14, _discoverOffset + 14));
        }
        else
        {
            _discoverOffset = (_discoverOffset + 14) % 200;
            _discoverRow2 = await SafeAsync(() => _api.GetTopPlaylistsAsync(14, _discoverOffset));
        }
        if (_activeViewKey == "discover") RenderDiscover();
    }

    private ScrollViewer HorizontalCardScroll(IReadOnlyList<Control> cards)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        foreach (var c in cards)
        {
            c.Margin = new Thickness(0, 0, 0, 4);
            panel.Children.Add(c);
        }
        var sv = new ScrollViewer
        {
            Content = panel,
            // Trackpad horizontal swipes still work, while the noisy permanent scrollbar strip is hidden;
            // section headers provide explicit left/right buttons instead.
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 0, 2)
        };
        RegisterScroller(sv);
        return sv;
    }

    /// <summary>Left/right paging buttons bound to a horizontal ScrollViewer (disabled at either end).</summary>
    private StackPanel ScrollButtons(ScrollViewer sv)
    {
        var t = AppTheme.Current;
        void ScrollBy(double delta)
        {
            double max = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
            double target = Math.Clamp(sv.Offset.X + delta, 0, max);
            sv.Offset = new Vector(target, 0);
        }
        var prev = Ui.IconButton(Icons.Left, "向左滑动", () => ScrollBy(-Math.Max(260, sv.Viewport.Width * 0.85)), 30, 15, t.TextSecondary, t.Surface, 15);
        var next = Ui.IconButton(Icons.Right, "向右滑动", () => ScrollBy(Math.Max(260, sv.Viewport.Width * 0.85)), 30, 15, t.TextSecondary, t.Surface, 15);
        void Update()
        {
            double max = Math.Max(0, sv.Extent.Width - sv.Viewport.Width);
            prev.IsEnabled = sv.Offset.X > 1;
            next.IsEnabled = max > 1 && sv.Offset.X < max - 1;
        }
        sv.ScrollChanged += (_, _) => Update();
        sv.LayoutUpdated += (_, _) => Update();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { prev, next } };
        DispatcherTimer.RunOnce(Update, TimeSpan.FromMilliseconds(100));
        return row;
    }

    /// <summary>Section title + arrow controls + horizontally scrollable card strip.</summary>
    private Control CardSection(string title, string subtitle, IReadOnlyList<Control> cards, Control? trailing = null)
    {
        var sv = HorizontalCardScroll(cards);
        var buttons = ScrollButtons(sv);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        if (trailing != null) controls.Children.Add(trailing);
        controls.Children.Add(buttons);
        var wrap = new StackPanel { Orientation = Orientation.Vertical, Spacing = 0 };
        wrap.Children.Add(Ui.SectionTitle(title, subtitle, controls));
        wrap.Children.Add(sv);
        return wrap;
    }

    private Control PlaylistCard(PlaylistItem pl)
    {
        var t = AppTheme.Current;
        double coverSize = 168;
        var cover = Ui.Cover(pl.ThumbCoverUrl, coverSize, 16, pl.Source == MusicSource.QQ ? Icons.Library : Icons.Library);
        var overlay = new Grid();
        overlay.Children.Add(cover);
        if (pl.PlayCount > 0)
        {
            var countRow = Ui.Row(4, Ui.Icon(Icons.Play, 10, Brushes.White), Ui.Text(Ui.FormatCount(pl.PlayCount), 10.5, FontWeight.SemiBold, Brushes.White));
            var countBox = new Border
            {
                Child = countRow,
                Background = AppTheme.Brush(AppTheme.C("#55000000")),
                Padding = new Thickness(7, 2, 7, 2),
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(8, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            overlay.Children.Add(countBox);
        }
        var playBtn = new Button
        {
            Content = Ui.Icon(Icons.Play, 16, Ui.B(t.OnAccent)),
            Background = Ui.B(t.Accent), Width = 34, Height = 34,
            CornerRadius = new CornerRadius(17), Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 8, 8), Cursor = new Cursor(StandardCursorType.Hand)
        };
        ToolTip.SetTip(playBtn, "播放歌单");
        playBtn.Click += (_, e) => { e.Handled = true; _ = PlayPlaylistAsync(pl); };
        overlay.Children.Add(playBtn);
        overlay.Cursor = new Cursor(StandardCursorType.Hand);
        overlay.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(overlay).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                _ = OpenPlaylistAsync(pl, pushHistory: true);
        };

        var title = Ui.Text(pl.Name, 13.5, FontWeight.SemiBold, Ui.B(t.TextPrimary));
        title.MaxWidth = coverSize;
        title.Margin = new Thickness(1, 8, 0, 0);
        string sub = pl.TrackCount > 0 ? $"{pl.TrackCount} 首" : (string.IsNullOrEmpty(pl.CreatorName) ? "精选歌单" : pl.CreatorName);
        if (!string.IsNullOrEmpty(pl.CreatorName) && pl.TrackCount > 0 && pl.Source == MusicSource.QQ) sub = $"{pl.CreatorName} · {pl.TrackCount} 首";
        var subTitle = Ui.Text(sub, 11.5, fg: Ui.B(t.TextSecondary));
        subTitle.MaxWidth = coverSize;
        return new StackPanel { Orientation = Orientation.Vertical, Width = coverSize, Children = { overlay, title, subTitle } };
    }

    private Control ChartCard(PlaylistItem pl)
    {
        var t = AppTheme.Current;
        double size = 168;
        var cover = Ui.Cover(pl.ThumbCoverUrl, size, 16, Icons.Stats);
        cover.Cursor = new Cursor(StandardCursorType.Hand);
        cover.PointerPressed += (_, _) => _ = OpenPlaylistAsync(pl, pushHistory: true);
        var badge = Ui.Pill(string.IsNullOrWhiteSpace(pl.UpdateFrequency) ? "榜单" : pl.UpdateFrequency, AppTheme.WithAlpha(t.Accent, 0.92), t.OnAccent, 10, 20, 8);
        badge.HorizontalAlignment = HorizontalAlignment.Left;
        badge.VerticalAlignment = VerticalAlignment.Top;
        badge.Margin = new Thickness(8, 8, 0, 0);
        var overlay = new Grid { Children = { cover, badge } };
        var title = Ui.Text(pl.Name, 13.5, FontWeight.SemiBold, Ui.B(t.TextPrimary));
        title.MaxWidth = size;
        title.Margin = new Thickness(1, 8, 0, 0);
        return new StackPanel { Orientation = Orientation.Vertical, Width = size, Children = { overlay, title } };
    }

    private Control TrackCard(TrackItem tr, IReadOnlyList<TrackItem> queue, string queueName)
    {
        var t = AppTheme.Current;
        double size = 132;
        var cover = Ui.Cover(tr.ThumbCoverUrl, size, 14);
        var overlay = new Grid { Width = size, Height = size };
        overlay.Children.Add(cover);
        var playBtn = new Button
        {
            Content = Ui.Icon(Icons.Play, 14, Brushes.White), Background = Ui.B(AppTheme.WithAlpha(Colors.Black, 0.5)),
            Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 7, 7), Cursor = new Cursor(StandardCursorType.Hand)
        };
        playBtn.Click += (_, e) =>
        {
            e.Handled = true;
            _ = PlayTracksAsync(queue.ToList(), queueName, queue.ToList().IndexOf(tr));
        };
        overlay.Children.Add(playBtn);
        overlay.Cursor = new Cursor(StandardCursorType.Hand);
        overlay.PointerPressed += (_, _) => _ = PlayTracksAsync(queue.ToList(), queueName, queue.ToList().IndexOf(tr));
        var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 5, Width = size };
        titleRow.Children.Add(Ui.Text(tr.Name, 13, FontWeight.SemiBold, Ui.B(t.TextPrimary)));
        if (tr.Fee == 1)
        {
            var vip = Ui.Pill("VIP", AppTheme.WithAlpha(t.Accent, 0.16), t.Accent, 9, 17, 5);
            Grid.SetColumn(vip, 1);
            vip.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(vip);
        }
        var artist = Ui.Text(string.IsNullOrWhiteSpace(tr.Artists) ? "未知歌手" : tr.Artists, 11.5, fg: Ui.B(t.TextSecondary));
        artist.MaxWidth = size;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 3, Width = size, Children = { overlay, titleRow, artist } };
        return stack;
    }

    private async Task PlayDailyAsync()
    {
        if (_dailyPreview.Count == 0)
        {
            if (!IsLoggedIn(_activeSource))
            {
                ShowToast("请先登录账号以获取每日推荐");
                ShowLoginOverlay(_activeSource);
                return;
            }
            try
            {
                _dailyPreview = _activeSource == MusicSource.QQ
                    ? await _qq.GetDailyRecommendAsync()
                    : await _api.GetDailyRecommendSongsAsync();
            }
            catch (Exception ex) { DiagnosticLogger.Warn("Daily", ex.Message); }
        }
        if (_dailyPreview.Count == 0)
        {
            ShowToast("每日推荐暂时为空，请稍后再试");
            return;
        }
        _allTracksInView = _dailyPreview.ToList();
        _currentTracks = _dailyPreview.ToList();
        await PlayTracksAsync(_dailyPreview.ToList(), "每日推荐", 0);
    }

    // =====================================================================
    // Cover palette / dynamic theme integration
    // =====================================================================
    private async Task RefreshCoverPaletteFromCurrentAsync()
    {
        var url = _currentTrack?.CoverUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            if (AppTheme.Current.Key == "Dynamic") ApplyDynamicPalette(new AmbientPalette(), rebuild: true);
            return;
        }
        var bmp = await CoverService.Shared.GetAsync(url, 500);
        if (bmp == null) return;
        var palette = CoverService.ExtractPalette(bmp);
        ApplyDynamicPalette(palette, rebuild: AppTheme.Current.Key == "Dynamic");
        UpdateNowPlaying();
    }

    private void ApplyDynamicPalette(AmbientPalette palette, bool rebuild)
    {
        bool dynamicChanged = AppTheme.Current.Key == "Dynamic";
        AppTheme.Apply(EffectiveThemeKey(), palette, _settings.CustomAccent);
        if (rebuild && dynamicChanged)
        {
            RebuildUi();
        }
        else
        {
            RefreshAmbientLayer();
        }
    }
}

