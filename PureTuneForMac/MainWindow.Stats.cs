using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    private async Task OpenStatsAsync(bool pushHistory)
    {
        if (!IsLoggedIn(_activeSource))
        {
            ShowToast(_activeSource == MusicSource.QQ ? "请先登录 QQ 音乐查看听歌统计" : "请先登录网易云音乐查看听歌统计");
            ShowLoginOverlay(_activeSource);
            return;
        }
        if (pushHistory) PushHistory();
        _activeViewKey = "stats";
        _viewTitle = "听歌统计";
        _viewSubtitle = _activeSource == MusicSource.QQ ? "QQ 音乐" : "网易云音乐";
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _searchKeyword = string.Empty;
        UpdateTopBar();
        ShowLoadingPage("正在统计你的听歌足迹…");
        try
        {
            if (_activeSource == MusicSource.QQ)
            {
                var stat = await _qq.GetListeningStatAsync();
                var rank = await _qq.GetListenRankAsync(30);
                var friends = await _qq.GetFriendRankAsync(10);
                _qqStats = stat is { } s ? new QqStatData(s.TodaySeconds, s.Level, string.IsNullOrWhiteSpace(s.LevelName) ? "音响力" : s.LevelName) : null;
                _neteaseStats = null;
                _statsTracks = rank;
                _statsFriends = friends.Select(f =>
                {
                    int total = f.Seconds;
                    string val = total >= 3600 ? $"{total / 3600} 小时 {total % 3600 / 60} 分钟" : $"{total / 60} 分钟";
                    return (f.Nickname, (string?)f.AvatarUrl, val);
                }).ToList();
            }
            else
            {
                var (level, listenSongs) = await _api.GetListenStatsAsync();
                var rank = await _api.GetListenRankAsync(30, _statsWeek);
                _neteaseStats = new NeteaseStatData(level, listenSongs);
                _qqStats = null;
                _statsTracks = rank.Select(r => (r.Track, r.PlayCount)).ToList();
                _statsFriends = new List<(string Name, string? Avatar, string Value)>();
            }
            _allTracksInView = _statsTracks.Select(x => x.Track).ToList();
            _currentTracks = _allTracksInView.ToList();
            _currentQueueName = "听歌排行";
            RenderStatsView();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Stats", "Load stats failed", ex);
            ShowToast("听歌统计加载失败，请稍后重试");
            RenderStatsView();
        }
    }

    private void RenderStatsView()
    {
        var t = AppTheme.Current;
        _activeViewKey = "stats";
        _viewTitle = "听歌统计";
        UpdateTopBar();

        var root = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8, Margin = new Thickness(2, 6, 2, 124) };
        root.Children.Add(Ui.Text("听歌统计", 28, FontWeight.Bold));
        root.Children.Add(Ui.Muted($"{(_activeSource == MusicSource.QQ ? "QQ 音乐" : "网易云音乐")} · 你的专属听歌足迹", 12.5));

        // Summary cards
        var cards = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 14, Margin = new Thickness(0, 10, 0, 6) };
        string displayName = _activeSource == MusicSource.QQ
            ? (string.IsNullOrWhiteSpace(_qq.Nickname) ? "QQ 音乐用户" : _qq.Nickname)
            : (string.IsNullOrWhiteSpace(_api.CurrentUser.Nickname) ? "网易云用户" : _api.CurrentUser.Nickname);
        if (_activeSource == MusicSource.QQ)
        {
            cards.Children.Add(StatCard("今日听歌", _qqStats != null ? FormatListenTime(_qqStats.TodaySeconds) : "—", displayName, Icons.Calendar, t.Accent, 0));
            var levelCard = StatCard("音响力等级", _qqStats != null ? $"Lv.{_qqStats.Level}" : "—", _qqStats?.LevelName ?? "继续听歌提升等级", Icons.Stats, t.Swatch2, 1);
            cards.Children.Add(levelCard);
            cards.Children.Add(StatCard("累计播放", $"{_statsTracks.Sum(x => (long)x.Count)} 次", $"榜单共 {_statsTracks.Count} 首歌曲", Icons.Library, t.Swatch1, 2));
        }
        else
        {
            cards.Children.Add(StatCard("账号等级", _neteaseStats != null ? $"Lv.{_neteaseStats.Level}" : "—", displayName, Icons.Person, t.Accent, 0));
            cards.Children.Add(StatCard("累计听歌", _neteaseStats != null ? $"{_neteaseStats.ListenSongs:N0} 首" : "—", "自注册以来累计播放", Icons.Library, t.Swatch2, 1));
            cards.Children.Add(StatCard(_statsWeek ? "本周播放" : "累计榜单播放", $"{_statsTracks.Sum(x => (long)x.Count):N0} 次", $"上榜 {_statsTracks.Count} 首歌曲", Icons.Stats, t.Swatch1, 2));
        }
        root.Children.Add(cards);

        // Period switch (NetEase) + heading
        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 10, 0, 2) };
        heading.Children.Add(Ui.Text(_activeSource == MusicSource.QQ ? "最常听的歌曲" : "听歌排行", 19, FontWeight.Bold));
        if (_activeSource == MusicSource.Netease)
        {
            var seg = new Border
            {
                Background = Ui.B(t.Surface), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(3)
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
            row.Children.Add(SegButton("全部时间", !_statsWeek, () => { _statsWeek = false; _ = OpenStatsAsync(pushHistory: false); }));
            row.Children.Add(SegButton("最近一周", _statsWeek, () => { _statsWeek = true; _ = OpenStatsAsync(pushHistory: false); }));
            seg.Child = row;
            Grid.SetColumn(seg, 1);
            heading.Children.Add(seg);
        }
        root.Children.Add(heading);

        if (_statsTracks.Count == 0)
        {
            root.Children.Add(Ui.Card(Ui.Col(6,
                Ui.Text("还没有足够的听歌记录", 15, FontWeight.SemiBold),
                Ui.Muted("多听几首歌，这里就会出现你的专属排行。", 12.5)), padding: new Thickness(22), radius: 18));
        }
        else
        {
            _allTracksInView = _statsTracks.Select(x => x.Track).ToList();
            _currentTracks = _allTracksInView.ToList();
            _currentQueueName = "听歌排行";
            var rows = _statsTracks.Select(x => new StatRowData(x.Track, x.Count)).ToList();
            var list = new ListBox
            {
                Classes = { "plain" },
                ItemsSource = rows,
                ItemTemplate = new FuncDataTemplate<StatRowData>((entry, _) => BuildStatTrackRow(entry, rows)),
                MaxHeight = 560
            };
            root.Children.Add(list);
        }

        if (_activeSource == MusicSource.QQ && _statsFriends.Count > 0)
        {
            root.Children.Add(Ui.SectionTitle("好友听歌日榜", "看看好友今天听了多久"));
            var friendCard = Ui.Card(null, padding: new Thickness(8, 6), radius: 16, bg: Ui.B(t.Card));
            var fstack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 0 };
            for (int i = 0; i < _statsFriends.Count; i++)
            {
                var f = _statsFriends[i];
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("32,Auto,*,Auto"), ColumnSpacing = 10, Height = 46 };
                row.Children.Add(Ui.Text((i + 1).ToString("00"), 12, FontWeight.SemiBold, Ui.B(i < 3 ? t.Accent : t.TextMuted)));
                var av = Ui.Cover(f.Avatar, 30, 15, Icons.Person);
                Grid.SetColumn(av, 1);
                row.Children.Add(av);
                var nm = Ui.Text(f.Name, 13, FontWeight.Medium, Ui.B(t.TextPrimary));
                Grid.SetColumn(nm, 2);
                row.Children.Add(nm);
                var val = Ui.Text(f.Value, 12, fg: Ui.B(t.TextSecondary));
                Grid.SetColumn(val, 3);
                row.Children.Add(val);
                fstack.Children.Add(new Border { Padding = new Thickness(8, 0), Child = row });
            }
            friendCard.Child = fstack;
            root.Children.Add(friendCard);
        }

        SetContent(root);
    }

    private static string FormatListenTime(int seconds)
    {
        if (seconds >= 3600) return $"{seconds / 3600} 小时 {seconds % 3600 / 60} 分钟";
        return $"{seconds / 60} 分钟";
    }

    private Button SegButton(string label, bool active, Action click)
    {
        var t = AppTheme.Current;
        return Ui.Btn(Ui.Text(label, 12, FontWeight.SemiBold, Ui.B(active ? Colors.White : t.TextSecondary)), click, "chip",
            bg: active ? Ui.B(t.Accent) : Brushes.Transparent, radius: 9, padding: new Thickness(12, 4), height: 26);
    }

    private Control StatCard(string label, string value, string hint, string icon, Color color, int col)
    {
        var t = AppTheme.Current;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var text = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };
        text.Children.Add(Ui.Text(label, 12, FontWeight.Medium, Ui.B(t.TextSecondary)));
        text.Children.Add(Ui.Text(value, 25, FontWeight.Bold, Ui.B(t.TextPrimary)));
        text.Children.Add(Ui.Text(hint, 11, fg: Ui.B(t.TextMuted)));
        grid.Children.Add(text);
        var iconBox = new Border
        {
            Width = 42, Height = 42, CornerRadius = new CornerRadius(14), Background = Ui.B(AppTheme.WithAlpha(color, 0.16)),
            Child = Ui.Icon(icon, 21, Ui.B(color)), VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(iconBox, 1);
        grid.Children.Add(iconBox);
        var card = Ui.Card(grid, padding: new Thickness(18, 16), radius: 18, bg: Ui.B(t.Card));
        Grid.SetColumn(card, col);
        return card;
    }

    private sealed record StatRowData(TrackItem Track, int Count);

    private Control BuildStatTrackRow(StatRowData? entry, List<StatRowData> rows)
    {
        // Null-safe for the same virtualized ListBox container-recycling reason as BuildTrackRow.
        if (entry?.Track is not { } track) return new Border { Height = 58, IsHitTestVisible = false };
        var t = AppTheme.Current;
        int idx = rows.IndexOf(entry);
        bool isCurrent = _currentTrack != null && _currentTrack.Source == track.Source && _currentTrack.Id == track.Id;
        var border = new Border
        {
            Height = 58, CornerRadius = new CornerRadius(11), Padding = new Thickness(8, 0, 10, 0),
            Background = isCurrent ? Ui.B(t.AccentSoft) : Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        Ui.OnHover(border, hover => border.Background = hover ? Ui.B(t.Hover) : Ui.B(isCurrent ? t.AccentSoft : Colors.Transparent));
        border.DoubleTapped += (_, _) => _ = PlayStatTrackAsync(track);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("44,Auto,*,Auto"), ColumnSpacing = 10 };
        var rank = Ui.Text((Math.Max(0, idx) + 1).ToString("00"), 14, FontWeight.Bold, Ui.B(idx < 3 ? t.Accent : t.TextMuted));
        rank.HorizontalAlignment = HorizontalAlignment.Center;
        grid.Children.Add(rank);
        var cover = Ui.Cover(track.ThumbCoverUrl, 40, 9);
        Grid.SetColumn(cover, 1);
        grid.Children.Add(cover);
        var col = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        col.Children.Add(Ui.Text(track.Name, 13.5, FontWeight.SemiBold));
        col.Children.Add(Ui.Muted(track.Artists, 11.5));
        Grid.SetColumn(col, 2);
        grid.Children.Add(col);
        var badge = Ui.Pill(_activeSource == MusicSource.QQ ? $"播放 {entry.Count} 次" : $"{entry.Count} 次", AppTheme.WithAlpha(t.Accent, 0.14), t.Accent, 11, 24, 10);
        Grid.SetColumn(badge, 3);
        grid.Children.Add(badge);

        var playBtn = Ui.IconButton(Icons.Play, "播放", () => _ = PlayStatTrackAsync(track), 30, 14, t.Accent, t.AccentSoft, 15);
        var wrap = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        wrap.Children.Add(grid);
        Grid.SetColumn(playBtn, 1);
        wrap.Children.Add(playBtn);
        border.Child = wrap;
        return border;
    }

    private async Task PlayStatTrackAsync(TrackItem track)
    {
        var list = _statsTracks.Select(x => x.Track).ToList();
        int idx = list.IndexOf(track);
        if (idx < 0) idx = 0;
        await PlayTracksAsync(list, "听歌排行", idx);
    }
}

