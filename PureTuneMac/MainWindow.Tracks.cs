using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    // ---- View history ---------------------------------------------------
    private sealed record ViewSnapshot(
        string ViewKey, string Title, string Subtitle, List<TrackItem> Tracks, string? HeroCover,
        PlaylistItem? Playlist, AlbumItem? Album, string? AlbumArtist, ArtistInfo? Artist,
        string SearchKeyword, List<ArtistSuggestion> SearchArtists, string QueueName,
        bool StatsWeek, NeteaseStatData? Ns, QqStatData? Qs,
        List<(TrackItem Track, int Count)> StatsTracks, List<(string Name, string? Avatar, string Value)> StatsFriends);

    private sealed record ArtistInfo(
        bool IsQq, long Id, string ExternalId, string Name, string AvatarUrl, string Brief,
        bool Followed, List<TrackItem> HotSongs, List<AlbumItem> Albums, long Fans, int SongCount, int AlbumCount);

    private sealed record NeteaseStatData(int Level, int ListenSongs);
    private sealed record QqStatData(int TodaySeconds, int Level, string LevelName);

    private string? _viewHeroCover;

    private void PushHistory()
    {
        if (_navigatingBack) return;
        if (_navHistory.Count > 24) _navHistory.RemoveAt(0);
        _navHistory.Add(CaptureSnapshot());
        UpdateTopBar();
    }

    private ViewSnapshot CaptureSnapshot() => new(
        _activeViewKey, _viewTitle, _viewSubtitle, _allTracksInView.ToList(), _viewHeroCover,
        _currentPlaylist, _currentAlbum, _currentAlbumArtist, _currentArtist,
        _searchKeyword, _searchArtists.ToList(), _currentQueueName,
        _statsWeek, _neteaseStats, _qqStats, _statsTracks.ToList(), _statsFriends.ToList());

    private void RestoreSnapshot(ViewSnapshot s)
    {
        _activeViewKey = s.ViewKey;
        _viewTitle = s.Title;
        _viewSubtitle = s.Subtitle;
        _allTracksInView = s.Tracks.ToList();
        _currentTracks = _allTracksInView.ToList();
        _viewHeroCover = s.HeroCover;
        _currentPlaylist = s.Playlist;
        _currentAlbum = s.Album;
        _currentAlbumArtist = s.AlbumArtist;
        _currentArtist = s.Artist;
        _searchKeyword = s.SearchKeyword;
        _searchArtists = s.SearchArtists.ToList();
        _currentQueueName = s.QueueName;
        _statsWeek = s.StatsWeek;
        _neteaseStats = s.Ns;
        _qqStats = s.Qs;
        _statsTracks = s.StatsTracks.ToList();
        _statsFriends = s.StatsFriends.ToList();
        _filterText = string.Empty;
        UpdateTopBar();
        switch (_activeViewKey)
        {
            case "discover":
                RenderDiscover();
                break;
            case "stats":
                RenderStatsView();
                break;
            case "artist":
                RenderArtistView();
                break;
            case "local":
                RenderLocalView();
                break;
            case "recent":
                RenderRecentView();
                break;
            case "search":
                RenderSearchView();
                break;
            default:
                RenderCurrentTrackPage();
                break;
        }
        RefreshSidebar();
    }

    private void NavigateBack()
    {
        if (_navHistory.Count == 0) return;
        var snapshot = _navHistory[^1];
        _navHistory.RemoveAt(_navHistory.Count - 1);
        _navigatingBack = true;
        try { RestoreSnapshot(snapshot); }
        finally { _navigatingBack = false; }
        UpdateTopBar();
    }

    // =====================================================================
    // Sidebar navigation
    // =====================================================================
    private async Task NavigateNavAsync(string key)
    {
        switch (key)
        {
            case "discover":
                if (_activeViewKey != "discover") PushHistory();
                _activeViewKey = "discover";
                _viewTitle = "发现音乐";
                _viewSubtitle = string.Empty;
                _currentPlaylist = null;
                _currentAlbum = null;
                _currentArtist = null;
                UpdateTopBar();
                RenderDiscover();
                RefreshSidebar();
                if (!_libraryLoadedForSource && !_libraryLoading) _ = LoadSourceDataAsync(_activeSource);
                else if (_discoverPlaylists.Count == 0 && _discoverRow2.Count == 0) _ = LoadSourceDataAsync(_activeSource);
                break;
            case "daily":
                await OpenDailyAsync(pushHistory: true);
                break;
            case "roam":
                await OpenRoamAsync(pushHistory: true);
                break;
            case "cloud":
                await OpenCloudAsync(pushHistory: true);
                break;
            case "local":
                OpenLocalView(pushHistory: true);
                break;
            case "recent":
                OpenRecentView(pushHistory: true);
                break;
            case "stats":
                await OpenStatsAsync(pushHistory: true);
                break;
        }
    }

    private void ShowLoadingPage(string message)
    {
        var card = Ui.Card(new StackPanel
        {
            Orientation = Orientation.Vertical, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new ProgressBar { IsIndeterminate = true, Width = 160, Height = 4, Foreground = Ui.B(AppTheme.Current.Accent) },
                Ui.Muted(message, 13)
            }
        }, padding: new Thickness(30, 70), radius: 22, bg: Ui.B(AppTheme.Current.Card));
        card.Margin = new Thickness(0, 60, 0, 0);
        card.HorizontalAlignment = HorizontalAlignment.Stretch;
        card.MaxWidth = 680;
        SetContent(card);
    }

    private async Task OpenDailyAsync(bool pushHistory)
    {
        if (!IsLoggedIn(_activeSource))
        {
            ShowToast(_activeSource == MusicSource.QQ ? "请先登录 QQ 音乐查看每日推荐" : "请先登录网易云音乐查看每日推荐");
            ShowLoginOverlay(_activeSource);
            return;
        }
        if (pushHistory) PushHistory();
        _activeViewKey = "tracks";
        _viewTitle = "每日推荐";
        _viewSubtitle = "根据你的音乐口味生成";
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _currentAlbumArtist = null;
        _searchKeyword = string.Empty;
        _filterText = string.Empty;
        UpdateTopBar();
        ShowLoadingPage("正在加载每日推荐…");
        try
        {
            List<TrackItem> tracks;
            if (_activeSource == MusicSource.QQ)
            {
                tracks = await _qq.GetDailyRecommendAsync();
                if (tracks.Count == 0) tracks = await _qq.GetRadarSongsAsync(1);
            }
            else
            {
                tracks = await _api.GetDailyRecommendSongsAsync();
            }
            if (tracks.Count == 0)
            {
                ShowToast("每日推荐暂时为空，请稍后再试");
                if (_activeViewKey == "tracks" && _viewTitle == "每日推荐") { NavigateBackInternal(); }
                return;
            }
            _dailyPreview = tracks;
            _allTracksInView = tracks.ToList();
            _currentTracks = tracks.ToList();
            _viewHeroCover = tracks.FirstOrDefault()?.CoverUrl;
            _viewSubtitle = $"{_homeDate} · 共 {tracks.Count} 首 · {Ui.FormatTotalDuration(tracks)}";
            _currentQueueName = "每日推荐";
            RenderDailyPage();
            RefreshSidebar();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Daily", "Open daily failed", ex);
            ShowToast("每日推荐加载失败，请检查网络");
            RenderCurrentTrackPage();
        }
    }

    private void NavigateBackInternal()
    {
        _navigatingBack = true;
        try { NavigateBack(); }
        finally { _navigatingBack = false; }
    }

    private async Task OpenRoamAsync(bool pushHistory)
    {
        if (pushHistory) PushHistory();
        _activeViewKey = "tracks";
        _viewTitle = "私人漫游";
        _viewSubtitle = "为你实时挑选的漫游电台";
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _currentAlbumArtist = null;
        _searchKeyword = string.Empty;
        _filterText = string.Empty;
        UpdateTopBar();
        ShowLoadingPage("正在为你开启私人漫游…");
        try
        {
            List<TrackItem> tracks;
            if (_activeSource == MusicSource.QQ)
            {
                _roamPage = _roamPage % 20 + 1;
                tracks = await _qq.GetRadarSongsAsync(_roamPage);
            }
            else
            {
                tracks = await _api.GetPersonalFmAsync();
            }
            if (tracks.Count == 0)
            {
                ShowToast("暂时没有获取到漫游歌曲，请稍后再试");
                RenderCurrentTrackPage();
                return;
            }
            _allTracksInView = tracks.ToList();
            _currentTracks = tracks.ToList();
            _viewHeroCover = tracks.FirstOrDefault()?.CoverUrl;
            _viewSubtitle = $"私人电台 · 共 {tracks.Count} 首 · {Ui.FormatTotalDuration(tracks)}";
            _currentQueueName = "私人漫游";
            RenderRoamPage();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Roam", "Open roam failed", ex);
            ShowToast("私人漫游加载失败，请稍后重试");
        }
    }

    private int _roamPage;

    private async Task OpenCloudAsync(bool pushHistory)
    {
        if (!IsLoggedIn(MusicSource.Netease))
        {
            ShowToast("登录网易云音乐后可查看音乐云盘");
            ShowLoginOverlay(MusicSource.Netease);
            return;
        }
        if (pushHistory) PushHistory();
        _activeViewKey = "cloud";
        _viewTitle = "音乐云盘";
        _viewSubtitle = "我的音乐云盘";
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _currentAlbumArtist = null;
        _searchKeyword = string.Empty;
        _filterText = string.Empty;
        UpdateTopBar();
        ShowLoadingPage("正在读取音乐云盘…");
        try
        {
            var (tracks, total, used, max) = await _api.GetCloudDiskTracksAsync();
            _allTracksInView = tracks.ToList();
            _currentTracks = tracks.ToList();
            _viewHeroCover = tracks.FirstOrDefault()?.CoverUrl;
            string usage = max > 0 ? $" · 已用 {FormatBytes(used)} / {FormatBytes(max)}" : (used > 0 ? $" · 已用 {FormatBytes(used)}" : string.Empty);
            _viewSubtitle = $"共 {Math.Max(total, tracks.Count)} 首{usage}";
            _currentQueueName = "音乐云盘";
            RenderCloudPage();
            RefreshSidebar();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Cloud", "Open cloud failed", ex);
            ShowToast("音乐云盘加载失败，请稍后重试");
            RenderCurrentTrackPage();
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 MB";
        if (bytes >= 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024 * 1024):0.##} GB";
        return $"{bytes / (1024.0 * 1024):0.#} MB";
    }

    // =====================================================================
    // Local music
    // =====================================================================
    private void OpenLocalView(bool pushHistory)
    {
        if (pushHistory) PushHistory();
        _activeViewKey = "local";
        _viewTitle = "本地音乐";
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _currentAlbumArtist = null;
        _searchKeyword = string.Empty;
        _filterText = string.Empty;
        var tracks = _localMusic.BuildTrackList();
        _allTracksInView = tracks.ToList();
        _currentTracks = tracks.ToList();
        _viewHeroCover = tracks.FirstOrDefault()?.CoverUrl;
        _viewSubtitle = $"{tracks.Count} 首本地歌曲" + (tracks.Count > 0 ? $" · {Ui.FormatTotalDuration(tracks)}" : string.Empty);
        _currentQueueName = "本地音乐";
        UpdateTopBar();
        RenderLocalView();
        RefreshSidebar();
    }

    private async Task PickLocalFilesAsync()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择音频文件",
                AllowMultiple = true,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("开放音频格式") { Patterns = new[] { "*.mp3", "*.flac", "*.wav", "*.m4a", "*.aac", "*.ogg", "*.opus", "*.wma" } },
                    FilePickerFileTypes.All
                }
            });
            var paths = files.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrWhiteSpace(p)).Cast<string>().ToList();
            if (paths.Count == 0) return;
            var (added, skipped) = _localMusic.AddFiles(paths);
            RefreshLocalTracksAfterChange($"已添加 {added} 首本地歌曲" + (skipped > 0 ? $"，跳过 {skipped} 个不支持的文件" : string.Empty));
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("LocalMusic", ex.Message);
            ShowToast("无法读取所选文件");
        }
    }

    private async Task PickLocalFolderAsync()
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "选择音乐文件夹", AllowMultiple = false
            });
            var path = folders.FirstOrDefault()?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path)) return;
            var (added, skipped) = _localMusic.AddFolder(path);
            RefreshLocalTracksAfterChange($"已从文件夹添加 {added} 首歌曲" + (skipped > 0 ? $"，跳过 {skipped} 个不支持的文件" : string.Empty));
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("LocalMusic", ex.Message);
            ShowToast("无法读取所选文件夹");
        }
    }

    private async Task PickLocalM3uAsync()
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "导入 M3U 歌单",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("M3U 播放列表") { Patterns = new[] { "*.m3u", "*.m3u8" } },
                    FilePickerFileTypes.All
                }
            });
            var path = files.FirstOrDefault()?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path)) return;
            var (added, skipped) = _localMusic.ImportM3u(path);
            RefreshLocalTracksAfterChange($"已从 M3U 导入 {added} 首本地歌曲" + (skipped > 0 ? $"，跳过 {skipped} 个不支持的文件" : string.Empty));
        }
        catch (Exception ex) { DiagnosticLogger.Warn("LocalMusic", ex.Message); ShowToast("无法读取 M3U 歌单"); }
    }

    private async Task ExportLocalM3uAsync()
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "导出当前本地列表为 M3U",
                SuggestedFileName = "PureTune-本地音乐.m3u8",
                DefaultExtension = "m3u8",
                FileTypeChoices = new[] { new FilePickerFileType("M3U 播放列表") { Patterns = new[] { "*.m3u8", "*.m3u" } } }
            });
            var path = file?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path)) return;
            int count = LocalMusicService.ExportM3u(path, _allTracksInView);
            ShowToast(count > 0 ? $"已导出 {count} 首本地歌曲到 M3U" : "当前列表没有可导出的本地歌曲", 2.0);
        }
        catch (Exception ex) { DiagnosticLogger.Warn("LocalMusic", ex.Message); ShowToast("导出 M3U 失败"); }
    }

    private void RescanLocalLibrary()
    {
        var tracks = _localMusic.BuildTrackList();
        _allTracksInView = tracks.ToList();
        _currentTracks = tracks.ToList();
        _viewHeroCover = tracks.FirstOrDefault()?.CoverUrl;
        _viewSubtitle = $"{tracks.Count} 首本地歌曲" + (tracks.Count > 0 ? $" · {Ui.FormatTotalDuration(tracks)}" : string.Empty);
        _filterText = string.Empty;
        UpdateTopBar();
        RenderLocalView();
        ShowToast($"已重新扫描本地曲库，共 {tracks.Count} 首", 1.8);
    }

    private void RefreshLocalTracksAfterChange(string toast)
    {
        ShowToast(toast);
        if (_activeViewKey == "local")
        {
            var tracks = _localMusic.BuildTrackList();
            _allTracksInView = tracks.ToList();
            _currentTracks = tracks.ToList();
            _viewHeroCover = tracks.FirstOrDefault()?.CoverUrl;
            _viewSubtitle = $"{tracks.Count} 首本地歌曲" + (tracks.Count > 0 ? $" · {Ui.FormatTotalDuration(tracks)}" : string.Empty);
            _filterText = string.Empty;
            RenderLocalView();
        }
    }

    // =====================================================================
    // Playlist / album / artist / search openers
    // =====================================================================
    private async Task OpenPlaylistAsync(PlaylistItem pl, bool pushHistory, bool forceRefresh = false)
    {
        if (pl.Source == MusicSource.QQ && !_qq.HasCookie)
        {
            ShowToast("请先登录 QQ 音乐后查看推荐歌单");
            ShowLoginOverlay(MusicSource.QQ);
            return;
        }
        if (pushHistory) PushHistory();
        _activeViewKey = "tracks";
        _viewTitle = pl.Name;
        _viewSubtitle = string.Empty;
        _currentPlaylist = pl;
        _currentAlbum = null;
        _currentArtist = null;
        _currentAlbumArtist = null;
        _searchKeyword = string.Empty;
        _filterText = string.Empty;
        _viewHeroCover = pl.CoverUrl;
        UpdateTopBar();
        RefreshSidebar();

        string cacheKey = PlaylistCacheKey(pl);
        if (!forceRefresh && _playlistCache.TryGetValue(cacheKey, out var cached) && cached.Count > 0)
        {
            _allTracksInView = cached.ToList();
            _currentTracks = cached.ToList();
            _currentQueueName = pl.Name;
            _viewSubtitle = $"{cached.Count} 首歌曲 · {Ui.FormatTotalDuration(cached)}";
            RenderCurrentTrackPage();
            return;
        }
        ShowLoadingPage($"正在加载「{pl.Name}」…");
        try
        {
            List<TrackItem> tracks;
            if (pl.Source == MusicSource.QQ)
            {
                if (!_qq.HasCookie) { ShowLoginOverlay(MusicSource.QQ); return; }
                tracks = await _qq.GetPlaylistSongsAsync(pl.ExternalId, pl.ExternalKind);
            }
            else
            {
                tracks = await _api.GetPlaylistTracksAsync(pl.Id);
            }
            _playlistCache[cacheKey] = tracks.ToList();
            if (tracks.Count > 0)
            {
                pl.TrackCount = tracks.Count;
                if (string.IsNullOrWhiteSpace(pl.CoverUrl)) pl.CoverUrl = tracks[0].CoverUrl;
            }
            _allTracksInView = tracks.ToList();
            _currentTracks = tracks.ToList();
            _viewHeroCover = pl.CoverUrl;
            _currentQueueName = pl.Name;
            _viewSubtitle = tracks.Count > 0
                ? $"{tracks.Count} 首歌曲 · {Ui.FormatTotalDuration(tracks)}" + (string.IsNullOrEmpty(pl.CreatorName) ? string.Empty : $" · 来自 {pl.CreatorName}")
                : "歌单里还没有歌曲";
            RenderCurrentTrackPage();
            RefreshSidebar();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Playlist", $"Open playlist {pl.Name} failed", ex);
            ShowToast("歌单加载失败，请检查登录状态或网络");
            _allTracksInView = new List<TrackItem>();
            _currentTracks = new List<TrackItem>();
            RenderCurrentTrackPage();
        }
    }

    private async Task PlayPlaylistAsync(PlaylistItem pl)
    {
        string cacheKey = PlaylistCacheKey(pl);
        List<TrackItem> tracks;
        if (_playlistCache.TryGetValue(cacheKey, out var cached) && cached.Count > 0) tracks = cached;
        else
        {
            try
            {
                if (pl.Source == MusicSource.QQ)
                {
                    if (!_qq.HasCookie) { ShowToast("请先登录 QQ 音乐"); ShowLoginOverlay(MusicSource.QQ); return; }
                    tracks = await _qq.GetPlaylistSongsAsync(pl.ExternalId, pl.ExternalKind);
                }
                else tracks = await _api.GetPlaylistTracksAsync(pl.Id);
                _playlistCache[cacheKey] = tracks.ToList();
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Warn("Playlist", ex.Message);
                ShowToast("歌单加载失败，请稍后重试");
                return;
            }
        }
        if (tracks.Count == 0) { ShowToast("这个歌单暂时是空的"); return; }
        _allTracksInView = tracks.ToList();
        _currentTracks = tracks.ToList();
        _currentQueueName = pl.Name;
        await PlayTracksAsync(tracks.ToList(), pl.Name, 0);
    }

    private async Task OpenAlbumAsync(AlbumItem album, bool pushHistory)
    {
        if (pushHistory) PushHistory();
        _activeViewKey = "tracks";
        _viewTitle = album.Name;
        _viewSubtitle = string.IsNullOrWhiteSpace(album.ArtistName) ? album.ArtistName : album.ArtistName;
        _currentPlaylist = null;
        _currentAlbum = album;
        _currentArtist = null;
        _currentAlbumArtist = album.ArtistName;
        _searchKeyword = string.Empty;
        _filterText = string.Empty;
        _viewHeroCover = album.CoverUrl;
        UpdateTopBar();
        ShowLoadingPage($"正在加载专辑「{album.Name}」…");
        try
        {
            List<TrackItem> tracks;
            if (album.Source == MusicSource.QQ)
            {
                tracks = await _qq.GetAlbumSongsAsync(album.ExternalId);
            }
            else
            {
                var (name, cover, artist, list) = await _api.GetAlbumTracksAsync(album.Id);
                tracks = list;
                if (!string.IsNullOrWhiteSpace(name)) { album.Name = name; _viewTitle = name; }
                if (!string.IsNullOrWhiteSpace(cover)) { album.CoverUrl = cover; _viewHeroCover = cover; }
                if (!string.IsNullOrWhiteSpace(artist)) { album.ArtistName = artist; _currentAlbumArtist = artist; }
            }
            if (string.IsNullOrWhiteSpace(_currentAlbumArtist) && tracks.Count > 0)
                _currentAlbumArtist = tracks[0].Artists;
            _allTracksInView = tracks.ToList();
            _currentTracks = tracks.ToList();
            _currentQueueName = album.Name;
            _viewSubtitle = $"专辑 · {_currentAlbumArtist} · {tracks.Count} 首歌曲";
            UpdateTopBar();
            RenderCurrentTrackPage();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Album", "Open album failed", ex);
            ShowToast("专辑加载失败，请稍后重试");
            _allTracksInView = new List<TrackItem>();
            _currentTracks = new List<TrackItem>();
            RenderCurrentTrackPage();
        }
    }

    private async Task OpenNeteaseArtistAsync(long artistId, string fallbackName)
    {
        PushHistory();
        _activeViewKey = "artist";
        _viewTitle = fallbackName;
        _viewSubtitle = "歌手";
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _searchKeyword = string.Empty;
        _filterText = string.Empty;
        UpdateTopBar();
        ShowLoadingPage($"正在加载歌手「{fallbackName}」…");
        try
        {
            var detail = await _api.GetArtistDetailAsync(artistId, fallbackName);
            var albums = detail.ArtistId > 0 ? await SafeAsync(() => _api.GetArtistAlbumsAsync(detail.ArtistId, 12)) : new List<AlbumItem>();
            _currentArtist = new ArtistInfo(false, detail.ArtistId, string.Empty, detail.Name, detail.AvatarUrl,
                detail.BriefDesc, detail.IsFollowed, detail.HotSongs, albums, 0, detail.HotSongs.Count, albums.Count);
            RenderArtistView();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Artist", "Open NetEase artist failed", ex);
            ShowToast("歌手信息加载失败");
            NavigateBackInternal();
        }
    }

    private async Task OpenQqArtistAsync(string singerMid, string fallbackName, string? fallbackAvatar = null)
    {
        PushHistory();
        _activeViewKey = "artist";
        _viewTitle = fallbackName;
        _viewSubtitle = "歌手";
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _searchKeyword = string.Empty;
        _filterText = string.Empty;
        UpdateTopBar();
        ShowLoadingPage($"正在加载歌手「{fallbackName}」…");
        try
        {
            var info = await _qq.GetArtistInfoAsync(singerMid, 50);
            var albums = await SafeAsync(() => _qq.GetArtistAlbumsAsync(singerMid, 12));
            if (info == null)
            {
                ShowToast("没有找到该歌手的信息");
                NavigateBackInternal();
                return;
            }
            _currentArtist = new ArtistInfo(true, 0, info.Mid, info.Name, string.IsNullOrEmpty(info.AvatarUrl) ? fallbackAvatar ?? string.Empty : info.AvatarUrl,
                info.Brief, info.IsFollowed, info.HotSongs, albums, info.Fans, info.SongCount, info.AlbumCount);
            RenderArtistView();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Artist", "Open QQ artist failed", ex);
            ShowToast("歌手信息加载失败");
            NavigateBackInternal();
        }
    }

    private void OpenArtistFromTrack(TrackItem track)
    {
        if (track.Source == MusicSource.Local) return;
        if (track.Source == MusicSource.QQ)
        {
            if (!string.IsNullOrEmpty(track.ExternalArtistId))
                _ = OpenQqArtistAsync(track.ExternalArtistId, track.PrimaryArtistName.Length > 0 ? track.PrimaryArtistName : track.Artists, null);
        }
        else if (track.PrimaryArtistId > 0)
        {
            _ = OpenNeteaseArtistAsync(track.PrimaryArtistId, track.PrimaryArtistName.Length > 0 ? track.PrimaryArtistName : track.Artists);
        }
        else if (!string.IsNullOrWhiteSpace(track.PrimaryArtistName))
        {
            _ = OpenNeteaseArtistAsync(0, track.PrimaryArtistName);
        }
    }

    private void OpenAlbumFromTrack(TrackItem track)
    {
        if (track.Source == MusicSource.QQ && !string.IsNullOrEmpty(track.ExternalAlbumId))
        {
            _ = OpenAlbumAsync(new AlbumItem
            {
                Source = MusicSource.QQ, ExternalId = track.ExternalAlbumId, Name = track.Album,
                ArtistName = track.Artists, CoverUrl = track.CoverUrl
            }, pushHistory: true);
        }
        else if (track.Source == MusicSource.Netease && track.AlbumId > 0)
        {
            _ = OpenAlbumAsync(new AlbumItem
            {
                Source = MusicSource.Netease, Id = track.AlbumId, Name = track.Album,
                ArtistName = track.Artists, CoverUrl = track.CoverUrl
            }, pushHistory: true);
        }
    }

    private Grid BuildSearchDropdownOverlay()
    {
        _searchDropdownPanel = null;
        _searchDropdown = null;
        var host = new Grid { IsVisible = false };
        var dismiss = new Border { Background = Brushes.Transparent };
        dismiss.PointerPressed += (_, e) => { HideSearchSuggest(); e.Handled = true; };
        host.Children.Add(dismiss);
        var panel = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
        _searchDropdownPanel = panel;
        var border = new Border
        {
            Width = 328, MaxHeight = 368, CornerRadius = new CornerRadius(16), ClipToBounds = true,
            BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = new ScrollViewer
            {
                Content = panel, Padding = new Thickness(8), MaxHeight = 366,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            }
        };
        border.PointerPressed += (_, e) => e.Handled = true;
        _searchDropdown = border;
        host.Children.Add(border);
        return host;
    }

    private void AddSearchHistory(string kw)
    {
        kw = kw.Trim();
        if (kw.Length == 0) return;
        var history = _settings.SearchHistory ??= new List<string>();
        history.RemoveAll(x => string.Equals(x, kw, StringComparison.OrdinalIgnoreCase));
        history.Insert(0, kw);
        if (history.Count > 12) history.RemoveRange(12, history.Count - 12);
        SaveSettings();
    }

    private void ClearSearchHistory()
    {
        _settings.SearchHistory ??= new List<string>();
        _settings.SearchHistory.Clear();
        SaveSettings();
        RenderSearchDropdown(_searchBox?.Text?.Trim() ?? string.Empty);
        ShowToast("已清空搜索历史", 1.6);
    }

    private void ShowSearchDropdown()
    {
        if (_searchDropdownHost == null || _searchDropdown == null || _searchWrap == null || _searchDropdownPanel == null) return;
        var pos = _searchWrap.TranslatePoint(new Point(0, 0), _root);
        if (pos is not { } p) return;
        var t = AppTheme.Current;
        _searchDropdown.Background = Ui.B(DialogSurface(t));
        _searchDropdown.BorderBrush = Ui.B(t.Border);
        _searchDropdown.BoxShadow = Ui.Shadow(t.IsDark ? (byte)130 : (byte)48, 30, 12);
        _searchDropdownHost.Margin = new Thickness(0, p.Y + _searchWrap.Bounds.Height + 8, 0, 0);
        _searchDropdown.Margin = new Thickness(p.X, 0, 0, 0);
        _searchDropdownHost.IsVisible = true;
        RenderSearchDropdown(_searchBox?.Text?.Trim() ?? string.Empty);
    }

    private void HideSearchSuggest()
    {
        _searchSuggestCts?.Cancel();
        if (_searchDropdownHost != null) _searchDropdownHost.IsVisible = false;
    }

    private void RenderSearchDropdown(string kw, SearchSuggestResult? suggest = null)
    {
        if (_searchDropdownPanel == null) return;
        var t = AppTheme.Current;
        var panel = _searchDropdownPanel;
        panel.Children.Clear();
        var history = _settings.SearchHistory ??= new List<string>();

        void AddLabel(string text, Action? action = null, string? actionLabel = null)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(8, 6, 6, 2) };
            row.Children.Add(Ui.Text(text, 11.5, FontWeight.SemiBold, Ui.B(t.TextMuted)));
            if (action != null && actionLabel != null)
            {
                var btn = Ui.Btn(Ui.Text(actionLabel, 11.5, FontWeight.SemiBold, Ui.B(t.Accent)), action, "icon",
                    bg: Brushes.Transparent, radius: 7, padding: new Thickness(6, 2), width: double.NaN, height: 22);
                Grid.SetColumn(btn, 1);
                row.Children.Add(btn);
            }
            panel.Children.Add(row);
        }

        Button AddRow(string icon, string title, string? subtitle, string? trailing, Action click, Control? leadingCover = null)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
            if (leadingCover != null)
            {
                leadingCover.VerticalAlignment = VerticalAlignment.Center;
                grid.Children.Add(leadingCover);
            }
            else
            {
                var ic = Ui.Icon(icon, 16, Ui.B(t.TextMuted));
                ic.VerticalAlignment = VerticalAlignment.Center;
                grid.Children.Add(ic);
            }
            var textCol = string.IsNullOrEmpty(subtitle)
                ? (Control)Ui.Text(title, 13, FontWeight.Medium, Ui.B(t.TextPrimary))
                : Ui.Col(1, Ui.Text(title, 13, FontWeight.Medium, Ui.B(t.TextPrimary)), Ui.Text(subtitle, 11, fg: Ui.B(t.TextMuted)));
            Grid.SetColumn(textCol, 1);
            grid.Children.Add(textCol);
            if (!string.IsNullOrEmpty(trailing))
            {
                var tag = Ui.Pill(trailing, t.AccentSoft, t.Accent, 9.5, 19, 6);
                tag.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(tag, 2);
                grid.Children.Add(tag);
            }
            var btn = Ui.Btn(grid, () => { click(); }, "row", bg: Brushes.Transparent, radius: 10,
                padding: new Thickness(8, 6), width: 312, height: subtitle == null ? 36 : 46);
            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            Ui.OnHover(btn, hover => btn.Background = hover ? Ui.B(t.Hover) : Brushes.Transparent);
            panel.Children.Add(btn);
            return btn;
        }

        if (string.IsNullOrEmpty(kw))
        {
            AddLabel("搜索历史", history.Count > 0 ? ClearSearchHistory : null, history.Count > 0 ? "清空" : null);
            if (history.Count == 0)
            {
                var empty = Ui.Text("暂无搜索历史，输入歌曲、歌手或专辑开始搜索。", 12, fg: Ui.B(t.TextMuted), wrap: true, maxLines: 2);
                empty.Margin = new Thickness(8, 6, 8, 8);
                panel.Children.Add(empty);
            }
            else
            {
                foreach (var kwItem in history.Take(8))
                {
                    var value = kwItem;
                    AddRow(Icons.History, value, null, null, () => SearchFromDropdown(value));
                }
            }
            var tip = Ui.Text("按 Enter 立即搜索全部歌曲 · 支持 ⌘F 快速聚焦", 11, fg: Ui.B(t.TextMuted));
            tip.Margin = new Thickness(8, 6, 8, 4);
            panel.Children.Add(tip);
            return;
        }

        AddRow(Icons.Search, $"搜索「{kw}」", "按 Enter 查看全部歌曲结果", "Enter", () => SearchFromDropdown(kw));
        var matched = history.Where(h => h.Contains(kw, StringComparison.OrdinalIgnoreCase)).Take(3).ToList();
        if (matched.Count > 0)
        {
            AddLabel("历史搜索");
            foreach (var item in matched)
            {
                var value = item;
                AddRow(Icons.History, value, null, null, () => SearchFromDropdown(value));
            }
        }
        if (suggest != null)
        {
            if (suggest.Artists.Count > 0)
            {
                AddLabel($"相关艺人 · {suggest.Artists.Count}");
                foreach (var artist in suggest.Artists.Take(3))
                {
                    var a = artist;
                    var avatar = Ui.Cover(a.AvatarUrl, 30, 15, Icons.Person);
                    AddRow(Icons.Person, a.Name, "歌手", null, () => SearchFromDropdown(a.Name), avatar);
                }
            }
            if (suggest.Songs.Count > 0)
            {
                AddLabel($"歌曲 · {suggest.Songs.Count}");
                foreach (var song in suggest.Songs.Take(4))
                {
                    var tr = song;
                    var query = string.IsNullOrWhiteSpace(tr.Artists) ? tr.Name : $"{tr.Name} {tr.Artists}";
                    AddRow(Icons.Note, tr.Name, tr.Artists, null, () => SearchFromDropdown(query));
                }
            }
        }
    }

    private void SearchFromDropdown(string keyword)
    {
        keyword = (keyword ?? string.Empty).Trim();
        if (keyword.Length == 0) return;
        HideSearchSuggest();
        if (_searchBox != null)
        {
            _searchBox.Text = keyword;
            _searchBox.CaretIndex = keyword.Length;
        }
        _ = ExecuteSearchAsync(keyword);
    }

    private async Task TriggerSearchSuggestAsync(string keyword)
    {
        keyword = (keyword ?? string.Empty).Trim();
        if (_searchDropdownHost?.IsVisible != true) return;
        RenderSearchDropdown(keyword);
        if (keyword.Length == 0) return;
        _searchSuggestCts?.Cancel();
        _searchSuggestCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchSuggestCts = cts;
        try
        {
            await Task.Delay(240, cts.Token);
            if (cts.IsCancellationRequested) return;
            SearchSuggestResult? result;
            if (_activeSource == MusicSource.QQ)
            {
                var songs = await _qq.SearchSongsAsync(keyword, 4, cts.Token);
                result = new SearchSuggestResult { Songs = songs ?? new List<TrackItem>() };
            }
            else
            {
                result = await _api.GetSearchSuggestAsync(keyword, cts.Token);
            }
            if (cts.IsCancellationRequested || _searchDropdownHost?.IsVisible != true) return;
            if (!string.Equals((_searchBox?.Text ?? string.Empty).Trim(), keyword, StringComparison.Ordinal)) return;
            RenderSearchDropdown(keyword, result);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { DiagnosticLogger.Warn("SearchSuggest", ex.Message); }
    }

    private async Task ExecuteSearchAsync(string rawKeyword)
    {
        var kw = (rawKeyword ?? string.Empty).Trim();
        if (kw.Length == 0) return;
        AddSearchHistory(kw);
        HideSearchSuggest();
        PushHistory();
        _searchKeyword = kw;
        _activeViewKey = "search";
        _viewTitle = $"搜索「{kw}」";
        _viewSubtitle = "正在搜索…";
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _currentAlbumArtist = null;
        _filterText = string.Empty;
        _searchArtists = new List<ArtistSuggestion>();
        _viewHeroCover = null;
        UpdateTopBar();
        ShowLoadingPage($"正在搜索「{kw}」…");
        try
        {
            List<TrackItem> tracks;
            List<ArtistSuggestion> artists;
            if (_activeSource == MusicSource.QQ)
            {
                tracks = await _qq.SearchSongsAsync(kw, 40);
                artists = await _qq.SearchArtistsAsync(kw, tracks, 6);
            }
            else
            {
                tracks = await _api.SearchSongsAsync(kw, 40);
                var suggest = await _api.GetSearchSuggestAsync(kw);
                artists = suggest.Artists;
            }
            _searchArtists = artists ?? new List<ArtistSuggestion>();
            _allTracksInView = tracks.ToList();
            _currentTracks = tracks.ToList();
            _viewSubtitle = tracks.Count > 0
                ? $"找到 {tracks.Count} 首歌曲 · {Ui.FormatTotalDuration(tracks)}"
                : "没有找到匹配的歌曲，换个关键词试试";
            _currentQueueName = $"搜索：{kw}";
            RenderSearchView();
            RefreshSidebar();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Search", "Search failed", ex);
            _allTracksInView = new List<TrackItem>();
            _currentTracks = new List<TrackItem>();
            _viewSubtitle = "搜索失败，请检查网络后重试";
            RenderSearchView();
        }
    }

    // =====================================================================
    // Track page headers & rendering
    // =====================================================================
    private Control BuildTrackHeader(string badge, string title, string subtitle, string description, string? coverUrl,
        IEnumerable<Control> actions, string placeholderIcon = Icons.Note)
    {
        var t = AppTheme.Current;
        double size = 156;
        var cover = Ui.Cover(coverUrl, size, 18, placeholderIcon);
        cover.BoxShadow = Ui.Shadow(t.IsDark ? (byte)90 : (byte)40, 34, 14);

        var badgePill = Ui.Pill(badge, t.AccentSoft, t.Accent, 11, 22, 10);
        badgePill.HorizontalAlignment = HorizontalAlignment.Left;
        var titleText = Ui.Text(title, 26, FontWeight.Bold, Ui.B(t.TextPrimary), wrap: true, maxLines: 2, lineHeight: 32);
        var subText = Ui.Text(subtitle, 13, FontWeight.Medium, Ui.B(t.TextSecondary), wrap: true, maxLines: 2);
        var descText = Ui.Text(description, 12.5, fg: Ui.B(t.TextMuted), wrap: true, maxLines: 3, lineHeight: 19);

        var info = new StackPanel { Orientation = Orientation.Vertical, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(badgePill);
        info.Children.Add(titleText);
        if (!string.IsNullOrWhiteSpace(subtitle)) info.Children.Add(subText);
        if (!string.IsNullOrWhiteSpace(description)) info.Children.Add(descText);
        var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 7, 0, 0) };
        foreach (var a in actions) actionRow.Children.Add(a);
        info.Children.Add(actionRow);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 20 };
        grid.Children.Add(cover);
        info.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);
        return new Border { Child = grid, Margin = new Thickness(28, 4, 28, 8) };
    }

    private List<Control> BuildDefaultHeaderActions()
    {
        var actions = new List<Control>
        {
            Ui.LabeledButton("播放全部", Icons.Play, () => _ = PlayAllCurrentAsync(), primary: true, height: 38),
            Ui.LabeledButton("随机播放", Icons.Shuffle, () => _ = PlayShuffleCurrentAsync(), height: 38)
        };
        if (_activeViewKey == "tracks" && _currentPlaylist != null && _activePlaylistEditable())
        {
            actions.Add(Ui.LabeledButton("刷新歌单", Icons.Refresh, () => _ = OpenPlaylistAsync(_currentPlaylist, pushHistory: false, forceRefresh: true), height: 38, tip: "重新从服务器加载歌单"));
        }
        if (_activeViewKey == "tracks" && _currentAlbum != null && _currentAlbum.Source == MusicSource.Netease && _api.CurrentUser.IsLoggedIn)
        {
            bool collected = _favAlbums.Any(a => a.Source == MusicSource.Netease && a.Id == _currentAlbum.Id);
            actions.Add(Ui.LabeledButton(collected ? "已收藏专辑" : "收藏专辑", collected ? Icons.Check : Icons.Add, () => _ = ToggleCollectAlbumAsync(_currentAlbum), height: 38));
        }
        return actions;
    }

    private bool _activePlaylistEditable()
    {
        var pl = _currentPlaylist;
        if (pl == null || pl.Source != _activeSource) return false;
        if (!pl.IsMine) return false;
        if (pl.Source == MusicSource.QQ)
            return pl.ExternalId == "liked" || pl.ExternalKind > 0;
        return pl.Id > 0;
    }

    private async Task ToggleCollectAlbumAsync(AlbumItem album)
    {
        bool collected = _favAlbums.Any(a => a.Source == album.Source && a.Id == album.Id);
        bool ok = await _api.ToggleCollectAlbumAsync(album.Id, !collected);
        if (!ok) { ShowToast("操作失败，请稍后重试"); return; }
        if (collected)
        {
            var existing = _favAlbums.FirstOrDefault(a => a.Source == album.Source && a.Id == album.Id);
            if (existing != null) _favAlbums.Remove(existing);
        }
        else _favAlbums.Insert(0, album);
        ShowToast(collected ? "已取消收藏专辑" : "已收藏专辑");
        RefreshSidebar();
        RenderCurrentTrackPage();
    }

    private List<TrackItem> FilterTracks(IEnumerable<TrackItem> source, string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return source.ToList();
        string f = filter.Trim();
        return source.Where(t =>
            (t.Name?.Contains(f, StringComparison.OrdinalIgnoreCase) ?? false) ||
            (t.Artists?.Contains(f, StringComparison.OrdinalIgnoreCase) ?? false) ||
            (t.Album?.Contains(f, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
    }

    private void RenderCurrentTrackPage()
    {
        switch (_activeViewKey)
        {
            case "cloud":
                RenderCloudPage();
                break;
            case "search":
                RenderSearchView();
                break;
            default:
                if (_viewTitle == "每日推荐") RenderDailyPage();
                else if (_viewTitle == "私人漫游") RenderRoamPage();
                else RenderGenericTrackPage();
                break;
        }
    }

    private void RenderGenericTrackPage()
    {
        var actions = BuildDefaultHeaderActions();
        string badge = _currentAlbum != null ? "专辑" : _currentPlaylist != null
            ? (_currentPlaylist.ExternalId == "liked" ? "我喜欢的音乐" : (_currentPlaylist.IsMine ? "我的歌单" : "精选歌单"))
            : "歌曲列表";
        string desc = _currentPlaylist != null && !string.IsNullOrWhiteSpace(_currentPlaylist.Description)
            ? _currentPlaylist.Description
            : _currentAlbum != null ? $"{_currentAlbumArtist} · 发行于 {_currentAlbum.DateText}" : string.Empty;
        var header = BuildTrackHeader(badge, _viewTitle, _viewSubtitle, desc, _viewHeroCover, actions,
            _currentAlbum != null ? Icons.Album : Icons.Library);
        RenderTrackPageCore(header, _allTracksInView, "这个列表里还没有歌曲");
    }

    private void RenderDailyPage()
    {
        var actions = BuildDefaultHeaderActions();
        actions.Add(Ui.LabeledButton("换一批", Icons.Refresh, () => _ = ReloadDailyPageAsync(), height: 38));
        var header = BuildTrackHeader("每日推荐", "每日推荐", _viewSubtitle, "每天 6:00 更新，根据你的音乐口味与听歌记录专属生成。", _viewHeroCover, actions, Icons.Calendar);
        RenderTrackPageCore(header, _allTracksInView, "每日推荐暂时为空");
    }

    private async Task ReloadDailyPageAsync()
    {
        try
        {
            var tracks = _activeSource == MusicSource.QQ ? await _qq.GetDailyRecommendAsync() : await _api.GetDailyRecommendSongsAsync();
            if (tracks.Count == 0) { ShowToast("每日推荐暂时为空"); return; }
            _dailyPreview = tracks;
            _allTracksInView = tracks.ToList();
            _currentTracks = tracks.ToList();
            _viewHeroCover = tracks.FirstOrDefault()?.CoverUrl;
            _viewSubtitle = $"{_homeDate} · 共 {tracks.Count} 首 · {Ui.FormatTotalDuration(tracks)}";
            _filterText = string.Empty;
            RenderDailyPage();
        }
        catch (Exception ex) { DiagnosticLogger.Warn("Daily", ex.Message); ShowToast("每日推荐刷新失败"); }
    }

    private void RenderRoamPage()
    {
        var actions = BuildDefaultHeaderActions();
        actions.Add(Ui.LabeledButton("换一批", Icons.Refresh, () => _ = OpenRoamAsync(pushHistory: false), height: 38));
        var header = BuildTrackHeader("私人漫游", "私人漫游", _viewSubtitle, "根据你的口味不断探索新的歌曲，点击「换一批」获取新的漫游歌单。", _viewHeroCover, actions, Icons.Radio);
        RenderTrackPageCore(header, _allTracksInView, "暂时没有漫游歌曲");
    }

    private void RenderCloudPage()
    {
        var actions = BuildDefaultHeaderActions();
        actions.Add(Ui.LabeledButton("刷新云盘", Icons.Refresh, () => _ = OpenCloudAsync(pushHistory: false), height: 38));
        var header = BuildTrackHeader("音乐云盘", "音乐云盘", _viewSubtitle,
            "这里展示你上传到网易云音乐云盘的个人音乐文件。云盘曲目优先使用云盘 ID 获取播放地址。", _viewHeroCover, actions, Icons.Cloud);
        RenderTrackPageCore(header, _allTracksInView, "云盘里还没有歌曲，先在网易云音乐客户端上传音乐吧");
    }

    private void OpenRecentView(bool pushHistory)
    {
        if (pushHistory) PushHistory();
        _activeViewKey = "recent";
        _viewTitle = "最近播放";
        _currentPlaylist = null;
        _currentAlbum = null;
        _currentArtist = null;
        _currentAlbumArtist = null;
        _searchKeyword = string.Empty;
        _filterText = string.Empty;
        var tracks = RecentPlayService.LoadTracks();
        _allTracksInView = tracks;
        _currentTracks = tracks.ToList();
        _viewHeroCover = tracks.FirstOrDefault()?.CoverUrl;
        _viewSubtitle = tracks.Count > 0
            ? $"{tracks.Count} 首最近播放 · {Ui.FormatTotalDuration(tracks)}"
            : "还没有播放记录";
        _currentQueueName = "最近播放";
        UpdateTopBar();
        RenderRecentView();
        RefreshSidebar();
    }

    private void RenderRecentView()
    {
        var t = AppTheme.Current;
        var header = BuildTrackHeader("最近播放", "最近播放", _viewSubtitle,
            "记录最近播放过的歌曲（最多 200 首，同一首歌只保留最新一次）；双击即可再次播放，数据仅保存在本机。",
            _viewHeroCover,
            new Control[]
            {
                Ui.LabeledButton("播放全部", Icons.Play, () => _ = PlayAllCurrentAsync(), primary: true, height: 38),
                Ui.LabeledButton("随机播放", Icons.Shuffle, () => _ = PlayShuffleCurrentAsync(), height: 38),
                Ui.LabeledButton("清空记录", Icons.Trash, () =>
                {
                    RecentPlayService.Clear();
                    ShowToast("已清空最近播放记录", 1.8);
                    OpenRecentView(pushHistory: false);
                }, height: 38)
            }, Icons.History);
        RenderTrackPageCore(header, _allTracksInView, "还没有播放记录，播放任意歌曲后会自动出现在这里");
    }

    private void RenderLocalView()
    {
        var t = AppTheme.Current;
        var moreBtn = Ui.LabeledButton("更多操作", Icons.More, () => { }, height: 38);
        moreBtn.Click += (_, _) =>
        {
            var menu = Ui.Flyout(
                Ui.Menu("导入 M3U / M3U8 歌单", () => _ = PickLocalM3uAsync()),
                Ui.Menu("导出当前列表为 M3U", () => _ = ExportLocalM3uAsync()),
                Ui.Menu("重新扫描标签与歌词", RescanLocalLibrary));
            menu.ShowAt(moreBtn);
        };
        var header = BuildTrackHeader("本地音乐", "本地音乐", _viewSubtitle,
            "支持 MP3 / FLAC / WAV / M4A / AAC / OGG / OPUS / WMA；读取 MP3 / FLAC 标签、内嵌封面与内嵌歌词（USLT / LYRICS），优先使用同目录 .lrc；支持 M3U 歌单导入导出。",
            _viewHeroCover,
            new Control[]
            {
                Ui.LabeledButton("播放全部", Icons.Play, () => _ = PlayAllCurrentAsync(), primary: true, height: 38),
                Ui.LabeledButton("随机播放", Icons.Shuffle, () => _ = PlayShuffleCurrentAsync(), height: 38),
                Ui.LabeledButton("添加文件", Icons.Add, () => _ = PickLocalFilesAsync(), height: 38),
                Ui.LabeledButton("添加文件夹", Icons.FolderMusic, () => _ = PickLocalFolderAsync(), height: 38),
                moreBtn,
            }, Icons.FolderMusic);
        RenderTrackPageCore(header, _allTracksInView, "还没有本地歌曲，点击「添加文件」「添加文件夹」或通过「更多操作」导入 M3U 歌单");
    }

    private void RenderSearchView()
    {
        var t = AppTheme.Current;
        var header = BuildTrackHeader("搜索", _viewTitle, _viewSubtitle,
            "按「歌曲」与「相关艺人」分类展示搜索结果；双击歌曲即可播放，点击右侧红心可以收藏到「我喜欢的音乐」。",
            _viewHeroCover, BuildDefaultHeaderActions(), Icons.Search);
        var container = new StackPanel { Orientation = Orientation.Vertical };
        container.Children.Add(header);
        if (_searchArtists.Count > 0)
        {
            var artistWrap = new WrapPanel { Orientation = Orientation.Horizontal, ItemWidth = double.NaN };
            foreach (var a in _searchArtists.Take(6))
            {
                var avatar = Ui.Cover(a.AvatarUrl, 44, 22, Icons.Person);
                var chip = Ui.Row(8, avatar, Ui.Col(1, Ui.Text(a.Name, 13, FontWeight.SemiBold), Ui.Muted("歌手", 11)));
                var btn = Ui.Btn(chip, () => OpenArtistSuggestion(a), "chip", bg: Ui.B(t.Card), radius: 24,
                    padding: new Thickness(5, 4, 14, 4), tip: $"查看歌手 {a.Name}");
                btn.BorderBrush = Ui.B(t.Border);
                btn.BorderThickness = new Thickness(1);
                btn.Margin = new Thickness(0, 0, 10, 8);
                btn.Tag = "artist";
                artistWrap.Children.Add(btn);
            }
            var artistHost = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6, Margin = new Thickness(28, 0, 28, 10) };
            artistHost.Children.Add(Ui.Text($"相关艺人 · {_searchArtists.Count}", 13, FontWeight.SemiBold, Ui.B(t.TextSecondary)));
            artistHost.Children.Add(artistWrap);
            container.Children.Add(artistHost);
        }
        var songsTitle = Ui.Text($"歌曲 · {_allTracksInView.Count} 首", 13, FontWeight.SemiBold, Ui.B(t.TextSecondary));
        songsTitle.Margin = new Thickness(28, 4, 28, 4);
        container.Children.Add(songsTitle);
        RenderTrackPageCore(container, _allTracksInView, "没有找到匹配的歌曲，换个关键词试试吧");
    }

    private void OpenArtistSuggestion(ArtistSuggestion a)
    {
        if (a.Source == MusicSource.QQ || _activeSource == MusicSource.QQ)
            _ = OpenQqArtistAsync(string.IsNullOrEmpty(a.ExternalId) ? a.Id.ToString() : a.ExternalId, a.Name, a.AvatarUrl);
        else
            _ = OpenNeteaseArtistAsync(a.Id, a.Name);
    }

    private async Task RenderArtistViewAsync(ArtistInfo info)
    {
        RenderArtistView();
        await Task.CompletedTask;
    }

    private void RenderArtistView()
    {
        var info = _currentArtist;
        if (info == null) { RenderDiscover(); return; }
        var t = AppTheme.Current;
        _viewTitle = info.Name;
        _viewSubtitle = "歌手";
        UpdateTopBar();

        var scrollStack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };
        _scrollers.Clear();

        var avatar = Ui.Cover(info.AvatarUrl, 118, 59, Icons.Person);
        avatar.BoxShadow = Ui.Shadow(t.IsDark ? (byte)80 : (byte)36, 26, 10);
        avatar.HorizontalAlignment = HorizontalAlignment.Left;
        var nameText = Ui.Text(info.Name, 30, FontWeight.Bold, wrap: true, maxLines: 2, lineHeight: 36);
        string stats = info.IsQq
            ? $"{Ui.FormatCount(info.Fans)} 粉丝" + (info.SongCount > 0 ? $" · {info.SongCount} 首歌曲" : string.Empty) + (info.AlbumCount > 0 ? $" · {info.AlbumCount} 张专辑" : string.Empty)
            : $"热门歌曲 {info.HotSongs.Count} 首 · 专辑 {info.Albums.Count} 张";
        var sub = Ui.Text(stats, 12.5, FontWeight.Medium, Ui.B(t.TextSecondary));
        var brief = Ui.Text(string.IsNullOrWhiteSpace(info.Brief) ? "这位歌手还没有留下简介。" : info.Brief, 12.5,
            fg: Ui.B(t.TextMuted), wrap: true, maxLines: 3, lineHeight: 19);
        var infoCol = new StackPanel { Orientation = Orientation.Vertical, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        infoCol.Children.Add(Ui.Pill("歌手", t.AccentSoft, t.Accent, 11, 22, 10));
        infoCol.Children.Add(nameText);
        infoCol.Children.Add(sub);
        infoCol.Children.Add(brief);
        var followText = info.Followed ? "已关注" : "关注歌手";
        var followBtn = Ui.LabeledButton(followText, info.Followed ? Icons.Check : Icons.Add, () => _ = ToggleFollowArtistAsync(), height: 36);
        var actions = Ui.Row(10,
            Ui.LabeledButton("播放热门歌曲", Icons.Play, () => _ = PlayTracksAsync(info.HotSongs.ToList(), $"{info.Name} 热门歌曲", 0), primary: true, height: 38),
            Ui.LabeledButton("随机播放", Icons.Shuffle, () => _ = PlayArtistShuffleAsync(), height: 38),
            followBtn);
        actions.Margin = new Thickness(0, 5, 0, 0);
        infoCol.Children.Add(actions);

        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 24 };
        headerGrid.Children.Add(avatar);
        infoCol.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(infoCol, 1);
        headerGrid.Children.Add(infoCol);
        var header = new Border { Child = headerGrid, Margin = new Thickness(28, 8, 28, 12) };
        scrollStack.Children.Add(header);

        if (info.Albums.Count > 0)
        {
            var albumStack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 0, Margin = new Thickness(28, 4, 28, 8) };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
            foreach (var al in info.Albums.Take(10))
            {
                var cover = Ui.Cover(al.CoverUrl, 138, 14, Icons.Album);
                cover.Cursor = new Cursor(StandardCursorType.Hand);
                cover.PointerPressed += (_, _) => _ = OpenAlbumAsync(al, pushHistory: true);
                var card = new StackPanel { Orientation = Orientation.Vertical, Width = 138, Spacing = 4, Children =
                {
                    cover,
                    Ui.Text(al.Name, 12.5, FontWeight.SemiBold),
                    Ui.Muted(string.IsNullOrWhiteSpace(al.YearText) ? $"{al.Size} 首" : $"{al.YearText} · {al.Size} 首", 11)
                } };
                row.Children.Add(card);
            }
            var albumScroller = new ScrollViewer { Content = row, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 0, 4) };
            RegisterScroller(albumScroller);
            albumStack.Children.Add(Ui.SectionTitle("专辑", $"{info.Albums.Count} 张", ScrollButtons(albumScroller)));
            albumStack.Children.Add(albumScroller);
            scrollStack.Children.Add(albumStack);
        }

        var hotTitle = Ui.SectionTitle("热门歌曲", info.HotSongs.Count > 0 ? $"共 {info.HotSongs.Count} 首" : null);
        hotTitle.Margin = new Thickness(28, 8, 28, 4);
        scrollStack.Children.Add(hotTitle);

        // Hot songs as rows inside an ItemsControl (artist page remains scrollable as a whole)
        _allTracksInView = info.HotSongs.ToList();
        _currentTracks = info.HotSongs.ToList();
        _currentQueueName = $"{info.Name} 热门歌曲";
        var list = new ListBox
        {
            Classes = { "plain" },
            ItemsSource = _currentTracks,
            ItemTemplate = new FuncDataTemplate<TrackItem>((track, _) => BuildTrackRow(track)),
            Margin = new Thickness(28, 0, 28, 124),
            MaxHeight = 600
        };
        scrollStack.Children.Add(list);
        _currentPlaylist = null;
        _currentAlbum = null;
        SetContent(scrollStack);
    }

    private bool _followBusy;
    private async Task ToggleFollowArtistAsync()
    {
        if (_currentArtist is not { } info || _followBusy) return;
        _followBusy = true;
        try
        {
            bool target = !info.Followed;
            bool ok;
            if (info.IsQq)
            {
                if (!_qq.HasCookie) { ShowToast("请先登录 QQ 音乐"); ShowLoginOverlay(MusicSource.QQ); return; }
                ok = await _qq.SetArtistFollowedAsync(info.ExternalId, target);
            }
            else
            {
                if (!_api.CurrentUser.IsLoggedIn) { ShowToast("请先登录网易云音乐"); ShowLoginOverlay(MusicSource.Netease); return; }
                ok = await _api.ToggleFollowArtistAsync(info.Id, target);
            }
            if (!ok) { ShowToast("操作失败，请稍后重试"); return; }
            _currentArtist = info with { Followed = target };
            ShowToast(target ? "已关注歌手" : "已取消关注");
            RenderArtistView();
        }
        catch (Exception ex) { DiagnosticLogger.Warn("Artist", ex.Message); ShowToast("操作失败，请稍后重试"); }
        finally { _followBusy = false; }
    }

    private async Task PlayArtistShuffleAsync()
    {
        if (_currentArtist == null) return;
        await PlayShuffledAsync(_currentArtist.HotSongs, $"{_currentArtist.Name} 热门歌曲");
    }

    // =====================================================================
    // Track page core (fixed header + virtualized list)
    // =====================================================================
    private ListBox? _trackList;
    private Border? _emptyTrackView;
    private TextBlock? _trackCountLabel;
    private TextBox? _filterBox;
    private string _filterText = string.Empty;
    private bool _emptyTracksVisible;
    private string _emptyTracksText = "这里还没有歌曲";
    private DispatcherTimer? _filterTimer;

    private void SetFixedContent(Control content)
    {
        _glassDirty = true;
        _contentPanel.Children.Clear();
        _contentScroll.IsVisible = false;
        _fixedHost.Content = content;
        _fixedHost.IsVisible = true;
    }

    private void RenderTrackPageCore(Control header, List<TrackItem> tracks, string emptyText)
    {
        var t = AppTheme.Current;
        _filterText = string.Empty;
        _allTracksInView = tracks.ToList();
        _currentTracks = tracks.ToList();
        _emptyTracksText = emptyText;
        _emptyTracksVisible = _currentTracks.Count == 0;

        _filterTimer?.Stop();
        _filterTimer = null;
        _trackList = new ListBox
        {
            Classes = { "plain" },
            ItemsSource = _currentTracks,
            ItemTemplate = new FuncDataTemplate<TrackItem>((track, _) => BuildTrackRow(track)),
            Margin = new Thickness(0, 2, 0, 0),
            Padding = new Thickness(0)
        };

        var listGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(28, 0, 28, 104) };
        listGrid.Children.Add(BuildTrackListBar());

        _emptyTrackView = BuildEmptyTracksView(emptyText);
        _emptyTrackView.IsVisible = _emptyTracksVisible;
        Grid.SetRow(_emptyTrackView, 1);
        listGrid.Children.Add(_emptyTrackView);

        Grid.SetRow(_trackList, 1);
        listGrid.Children.Add(_trackList);

        var page = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        page.Children.Add(header);
        Grid.SetRow(listGrid, 1);
        page.Children.Add(listGrid);
        SetFixedContent(page);
    }

    private Control BuildTrackListBar()
    {
        var t = AppTheme.Current;
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10, Height = 38 };
        _trackCountLabel = Ui.Text(TrackCountText(), 12, FontWeight.Medium, Ui.B(t.TextSecondary));
        bar.Children.Add(_trackCountLabel);

        var filterWrap = new Border
        {
            Background = Ui.B(t.InputBg), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Height = 32, Width = 230, Padding = new Thickness(10, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var fg = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        fg.Children.Add(Ui.Icon(Icons.Search, 13, Ui.B(t.TextMuted)));
        _filterBox = new TextBox
        {
            Watermark = "在列表中筛选…", Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Foreground = Ui.B(t.TextPrimary), CaretBrush = Ui.B(t.Accent), FontSize = 12,
            Padding = new Thickness(6, 4, 2, 4), MinHeight = 28, VerticalContentAlignment = VerticalAlignment.Center,
            Text = _filterText
        };
        Grid.SetColumn(_filterBox, 1);
        fg.Children.Add(_filterBox);
        var clear = Ui.IconButton(Icons.Close, "清除筛选", () => { if (_filterBox != null) _filterBox.Text = string.Empty; }, 22, 12, t.TextMuted, t.Hover, 11);
        Grid.SetColumn(clear, 2);
        fg.Children.Add(clear);
        filterWrap.Child = fg;
        Grid.SetColumn(filterWrap, 2);
        bar.Children.Add(filterWrap);

        _filterBox.TextChanged += (_, _) =>
        {
            if (_trackList == null) return;
            _filterText = _filterBox.Text ?? string.Empty;
            clear.IsVisible = _filterText.Length > 0;
            // Debounce rapid typing so the virtualized list is not rebuilt on every keystroke.
            _filterTimer?.Stop();
            _filterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            _filterTimer.Tick += (_, _) =>
            {
                _filterTimer?.Stop();
                if (_settingsTab == " ") return;
                ApplyTrackFilter();
            };
            _filterTimer.Start();
        };
        clear.IsVisible = _filterText.Length > 0;
        return bar;
    }

    private string TrackCountText()
    {
        int total = _allTracksInView.Count, shown = _currentTracks.Count;
        if (total == 0) return "0 首歌曲";
        if (string.IsNullOrWhiteSpace(_filterText) || shown == total) return $"共 {total} 首歌曲 · {Ui.FormatTotalDuration(_allTracksInView)}";
        return $"筛选结果 {shown} / {total} 首";
    }

    private void ApplyTrackFilter()
    {
        _currentTracks = FilterTracks(_allTracksInView, _filterText);
        if (_trackList != null) _trackList.ItemsSource = _currentTracks;
        if (_trackCountLabel != null) _trackCountLabel.Text = TrackCountText();
        _emptyTracksVisible = _currentTracks.Count == 0;
        if (_emptyTrackView != null)
        {
            _emptyTrackView.IsVisible = _emptyTracksVisible;
            if (_emptyTrackView.Child is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb)
                tb.Text = string.IsNullOrWhiteSpace(_filterText) ? _emptyTracksText : "没有符合筛选条件的歌曲";
        }
    }

    private Border BuildEmptyTracksView(string text)
    {
        var t = AppTheme.Current;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new Border
        {
            Width = 64, Height = 64, CornerRadius = new CornerRadius(32), Background = Ui.B(t.Surface),
            Child = Ui.Icon(Icons.Note, 28, Ui.B(t.TextMuted)), HorizontalAlignment = HorizontalAlignment.Center
        });
        stack.Children.Add(Ui.Text(text, 13.5, FontWeight.Medium, Ui.B(t.TextSecondary), wrap: true, maxLines: 2, align: TextAlignment.Center));
        return new Border
        {
            Child = stack, Margin = new Thickness(0, 36, 0, 0), Padding = new Thickness(20),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
    }

    private bool IsCurrentTrack(TrackItem? track) =>
        track != null && _currentTrack != null && _currentTrack.Source == track.Source &&
        (track.Source == MusicSource.QQ
            ? string.Equals(_currentTrack.ExternalId, track.ExternalId, StringComparison.Ordinal)
            : _currentTrack.Id == track.Id);

    private Control BuildTrackRow(TrackItem? track)
    {
        // Avalonia's virtualizing ListBox recycles ContentPresenters by publishing a null Content while the
        // data template is still attached; the template can therefore be invoked with null. Return a
        // same-height placeholder instead of dereferencing it (this was the cause of the scrolling crash).
        if (track is null) return new Border { Height = 58, IsHitTestVisible = false };
        var t = AppTheme.Current;
        bool isCurrent = IsCurrentTrack(track);

        var border = new Border
        {
            Height = 58, CornerRadius = new CornerRadius(11), Padding = new Thickness(8, 0, 6, 0),
            Background = isCurrent ? Ui.B(t.AccentSoft) : Brushes.Transparent,
            BorderBrush = isCurrent ? Ui.B(AppTheme.WithAlpha(t.Accent, 0.28)) : Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        border.DoubleTapped += (_, e) => { PlayTrackFromCurrentList(track); e.Handled = true; };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,2.1*,1.25*,72,76"), ColumnSpacing = 8 };
        int displayIndex = _currentTracks.IndexOf(track);
        int number = displayIndex + 1;
        if (number <= 0) number = Math.Max(1, track.Index);

        // Index / quick play button
        TextBlock? titleRef = null;
        var idxBtn = new Button
        {
            Content = Ui.Text(number.ToString("00"), 12, FontWeight.Medium, Ui.B(t.TextMuted)),
            Background = Brushes.Transparent, Width = 30, Height = 30,
            CornerRadius = new CornerRadius(15), Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand)
        };
        ToolTip.SetTip(idxBtn, "播放");
        idxBtn.Click += (_, e) => { PlayTrackFromCurrentList(track); e.Handled = true; };
        idxBtn.PointerEntered += (_, _) => { if (!IsCurrentTrack(track)) idxBtn.Content = Ui.Icon(Icons.Play, 14, Ui.B(t.Accent)); };
        idxBtn.PointerExited += (_, _) => ApplyRowState();
        grid.Children.Add(idxBtn);

        // Title / artists
        var cover = Ui.Cover(track.ThumbCoverUrl, 40, 9, track.Source == MusicSource.Local ? Icons.FolderMusic : Icons.Note);
        var titleGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        var title = Ui.Text(string.IsNullOrWhiteSpace(track.Name) ? "未知歌曲" : track.Name, 13.5,
            isCurrent ? FontWeight.SemiBold : FontWeight.Medium, Ui.B(isCurrent ? t.Accent : t.TextPrimary));
        titleRef = title;
        titleGrid.Children.Add(title);
        if (track.Fee == 1)
        {
            var vip = Ui.Pill("VIP", AppTheme.WithAlpha(t.Accent, 0.14), t.Accent, 9, 17, 5);
            Grid.SetColumn(vip, 1);
            vip.VerticalAlignment = VerticalAlignment.Center;
            titleGrid.Children.Add(vip);
        }
        var artists = Ui.Text(string.IsNullOrWhiteSpace(track.Artists) ? "未知歌手" : track.Artists, 11.5, fg: Ui.B(t.TextSecondary));
        var textCol = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        textCol.Children.Add(titleGrid);
        textCol.Children.Add(artists);
        var main = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
        main.Children.Add(cover);
        Grid.SetColumn(textCol, 1);
        main.Children.Add(textCol);
        Grid.SetColumn(main, 1);
        grid.Children.Add(main);

        var album = Ui.Text(string.IsNullOrWhiteSpace(track.Album) ? "—" : track.Album, 12, fg: Ui.B(t.TextSecondary));
        Grid.SetColumn(album, 2);
        grid.Children.Add(album);

        var duration = Ui.Text(Ui.FormatDuration(track.DurationMs), 12, fg: Ui.B(t.TextSecondary));
        duration.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(duration, 3);
        grid.Children.Add(duration);

        // Heart + more
        bool liked = IsTrackLiked(track);
        var heart = Ui.IconButton(liked ? Icons.Heart : Icons.HeartOutline, liked ? "取消喜欢" : "喜欢",
            () => _ = ToggleLikeAsync(track), 30, 17, liked ? t.Accent : t.TextMuted, t.Hover, 8);
        Button? more = null;
        more = Ui.IconButton(Icons.More, "更多操作", () => ShowTrackMenu(more!, track), 30, 18, t.TextMuted, t.Hover, 8);
        var acts = Ui.Row(2, heart, more);
        acts.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(acts, 4);
        grid.Children.Add(acts);

        border.Child = grid;

        void ApplyRowState()
        {
            bool cur = IsCurrentTrack(track);
            border.Background = cur ? Ui.B(t.AccentSoft) : Brushes.Transparent;
            border.BorderBrush = cur ? Ui.B(AppTheme.WithAlpha(t.Accent, 0.28)) : Brushes.Transparent;
            if (titleRef != null)
            {
                titleRef.Foreground = Ui.B(cur ? t.Accent : t.TextPrimary);
                titleRef.FontWeight = cur ? FontWeight.SemiBold : FontWeight.Medium;
            }
            if (cur) idxBtn.Content = Ui.Icon(Icons.Volume, 15, Ui.B(t.Accent));
            else if (!idxBtn.IsPointerOver) idxBtn.Content = Ui.Text(number.ToString("00"), 12, FontWeight.Medium, Ui.B(t.TextMuted));
        }

        void ApplyLikeState()
        {
            bool isLiked = IsTrackLiked(track);
            heart.Content = Ui.Icon(isLiked ? Icons.Heart : Icons.HeartOutline, 17, Ui.B(isLiked ? t.Accent : t.TextMuted));
            ToolTip.SetTip(heart, isLiked ? "取消喜欢" : "喜欢");
        }

        void OnPointerEntered(object? s, PointerEventArgs e) => border.Background = Ui.B(IsCurrentTrack(track) ? t.AccentSoft : t.Hover);
        void OnPointerExited(object? s, PointerEventArgs e) => ApplyRowState();
        border.PointerEntered += OnPointerEntered;
        border.PointerExited += OnPointerExited;
        border.AttachedToVisualTree += (_, _) =>
        {
            PlaybackStateChanged += ApplyRowState;
            LikeStateChanged += ApplyLikeState;
            ApplyRowState();
            ApplyLikeState();
        };
        border.DetachedFromVisualTree += (_, _) =>
        {
            PlaybackStateChanged -= ApplyRowState;
            LikeStateChanged -= ApplyLikeState;
        };
        return border;
    }

    private void PlayTrackFromCurrentList(TrackItem track)
    {
        if (track == null) return;
        var list = _currentTracks.ToList();
        int idx = list.FindIndex(x => ReferenceEquals(x, track));
        if (idx < 0) idx = 0;
        _ = PlayTracksAsync(list, _currentQueueName, idx);
    }

    private void ShowTrackMenu(Control anchor, TrackItem track)
    {
        if (anchor == null || track == null) return;
        var items = new List<MenuItem>();
        items.Add(Ui.Menu("下一首播放", () =>
        {
            bool ok = _player.InsertNext(track);
            ShowToast(ok ? $"已将「{track.Name}」设为下一首播放" : "当前没有正在播放的队列");
        }));
        items.Add(Ui.Menu("添加到播放队列", () =>
        {
            bool exists = _player.Queue.Any(t => t.Id == track.Id && t.Source == track.Source);
            if (exists) { ShowToast("歌曲已在播放队列中"); return; }
            _player.AppendToQueue(new[] { track });
            if (_isQueueOpen) RenderQueue();
            ShowToast($"已添加到播放队列：「{track.Name}」", 1.8);
        }));

        // Add-to-playlist submenu
        var editable = _createdPlaylists.Where(p => p.Source == track.Source && p.IsMine &&
            (p.Source == MusicSource.QQ
                ? p.ExternalKind > 0 && p.ExternalKind != 201 && p.ExternalId != "liked"
                : p.Id > 0)).ToList();
        if (editable.Count > 0)
        {
            var sub = new MenuItem { Header = "添加到歌单" };
            foreach (var pl in editable)
            {
                var target = pl;
                sub.Items.Add(Ui.Menu(target.Name, () => _ = AddTrackToPlaylistAsync(track, target)));
            }
            items.Add(sub);
        }
        if (_activeViewKey == "tracks" && _currentPlaylist is { IsMine: true } currentPl && currentPl.Source == track.Source &&
            (currentPl.Source == MusicSource.Netease ? currentPl.Id > 0 : currentPl.ExternalId == "liked" || (currentPl.ExternalKind > 0 && long.TryParse(currentPl.ExternalId, out _))))
        {
            var from = currentPl;
            items.Add(Ui.Menu($"从「{from.Name}」移除", () => _ = RemoveTrackFromPlaylistAsync(track, from)));
        }
        if (!string.IsNullOrWhiteSpace(track.Album) && (track.AlbumId > 0 || !string.IsNullOrEmpty(track.ExternalAlbumId)))
            items.Add(Ui.Menu("查看专辑", () => OpenAlbumFromTrack(track)));
        if ((track.Source == MusicSource.QQ && !string.IsNullOrEmpty(track.ExternalArtistId)) || (track.Source == MusicSource.Netease && (track.PrimaryArtistId > 0 || !string.IsNullOrEmpty(track.PrimaryArtistName))))
            items.Add(Ui.Menu("查看歌手", () => OpenArtistFromTrack(track)));
        if (track.Source == MusicSource.Local)
        {
            items.Add(Ui.Menu("从本地曲库移除", () =>
            {
                if (_localMusic.RemoveFile(track.ExternalId))
                {
                    ShowToast("已从本地曲库移除");
                    var tracks = _localMusic.BuildTrackList();
                    _allTracksInView = tracks;
                    _currentTracks = tracks;
                    _filterText = string.Empty;
                    RenderLocalView();
                }
            }));
        }
        var flyout = Ui.Flyout(items.ToArray());
        flyout.ShowAt(anchor);
    }

    private static string PlaylistCacheKey(PlaylistItem pl) =>
        $"{(pl.Source == MusicSource.QQ ? "qq" : "ne")}_{pl.ExternalId}_{pl.ExternalKind}_{pl.Id}";

    private async Task RemoveTrackFromPlaylistAsync(TrackItem track, PlaylistItem pl)
    {
        bool likedPlaylist = pl.Source == MusicSource.QQ && pl.ExternalId == "liked";
        bool ok;
        if (pl.Source == MusicSource.QQ)
        {
            ok = likedPlaylist
                ? await _qq.SetSongLikedAsync(Math.Abs(track.Id), 0, false)
                : await _qq.ChangePlaylistSongAsync(pl, track, false);
        }
        else ok = await _api.ChangePlaylistSongAsync(pl.Id, track.Id, false);

        if (!ok) { ShowToast("移除失败，请检查登录状态或稍后重试"); return; }

        if (likedPlaylist || (pl.Source == MusicSource.Netease && pl.Name.Contains("喜欢", StringComparison.Ordinal) && _likedKeys.Contains(TrackKey(track))))
        {
            _likedKeys.Remove(TrackKey(track));
            if (pl.Source == MusicSource.QQ) _qqLikedIds.Remove(track.ExternalId);
            LikeStateChanged?.Invoke();
        }
        _allTracksInView = _allTracksInView.Where(t => !SameTrack(t, track)).ToList();
        _currentTracks = FilterTracks(_allTracksInView, _filterText);
        _playlistCache.Remove(PlaylistCacheKey(pl));
        pl.TrackCount = _allTracksInView.Count;
        var extra = string.IsNullOrEmpty(pl.CreatorName) ? string.Empty : $" · 来自 {pl.CreatorName}";
        _viewSubtitle = _allTracksInView.Count > 0
            ? $"{_allTracksInView.Count} 首歌曲 · {Ui.FormatTotalDuration(_allTracksInView)}{extra}"
            : "歌单里还没有歌曲";
        ShowToast($"已从「{pl.Name}」移除「{track.Name}」");
        RefreshSidebar();
        RenderCurrentTrackPage();
    }

    private async Task AddTrackToPlaylistAsync(TrackItem track, PlaylistItem pl)
    {
        bool ok;
        if (track.Source == MusicSource.QQ) ok = await _qq.ChangePlaylistSongAsync(pl, track, true);
        else ok = await _api.ChangePlaylistSongAsync(pl.Id, track.Id, true);
        ShowToast(ok ? $"已添加到「{pl.Name}」" : "添加失败，请检查登录状态或稍后重试");
        if (ok)
        {
            pl.TrackCount = Math.Max(pl.TrackCount, 0) + 1;
            // Invalidate cached playlist so the next open shows the new song.
            _playlistCache.Remove(PlaylistCacheKey(pl));
            RefreshSidebar();
        }
    }

    // =====================================================================
    // Playback from current lists
    // =====================================================================
    private async Task PlayAllCurrentAsync()
    {
        var tracks = _allTracksInView.ToList();
        if (tracks.Count == 0) { ShowToast("当前列表没有可播放的歌曲"); return; }
        await PlayTracksAsync(tracks, _currentQueueName, 0);
    }

    private async Task PlayShuffleCurrentAsync()
    {
        var tracks = _allTracksInView.ToList();
        if (tracks.Count == 0) { ShowToast("当前列表没有可播放的歌曲"); return; }
        await PlayShuffledAsync(tracks, _currentQueueName);
    }

    private async Task PlayShuffledAsync(List<TrackItem> tracks, string queueName)
    {
        if (tracks.Count == 0) { ShowToast("当前列表没有可播放的歌曲"); return; }
        var shuffled = tracks.ToList();
        var rng = new Random();
        for (int i = shuffled.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
        }
        _player.Mode = PlayMode.Shuffle;
        UpdatePlayerBarVisuals();
        await PlayTracksAsync(shuffled, queueName, 0);
    }

    private void CyclePlayMode()
    {
        _player.CyclePlayMode();
        if (_player.Mode == PlayMode.Heartbeat && _activeSource != MusicSource.Netease)
        {
            // Heartbeat uses NetEase's official recommendation pipeline; on QQ fall back to shuffle.
            _player.Mode = PlayMode.Shuffle;
            ShowToast("心动模式仅支持网易云音乐，已切换为随机播放");
        }
        _settings.LastPlayMode = (int)_player.Mode;
        SaveSettings();
        UpdatePlayerBarVisuals();
        ShowToast(PlayModeTip(_player.Mode));
        if (_isQueueOpen) RenderQueue();
        if (_player.Mode == PlayMode.Heartbeat) _ = FillHeartbeatQueueAsync();
    }

    private async Task FillHeartbeatQueueAsync()
    {
        var current = _currentTrack;
        if (current == null || current.Source != MusicSource.Netease)
        {
            if (current == null) ShowToast("心动模式将在你播放网易云歌曲时生效");
            return;
        }
        var liked = _createdPlaylists.FirstOrDefault(p => p.Source == MusicSource.Netease && p.IsMine && p.Name.Contains("喜欢", StringComparison.Ordinal));
        if (liked == null)
        {
            ShowToast("未找到「我喜欢的音乐」歌单，心动模式将按当前队列顺序继续播放", 2.8);
            return;
        }
        try
        {
            var recommendations = await _api.GetHeartbeatListAsync(current.Id, liked.Id, 0);
            if (_player.Mode != PlayMode.Heartbeat || _currentTrack != current) return;
            var existing = _player.Queue.ToList();
            int currentIdx = existing.FindIndex(t => SameTrack(t, current));
            if (currentIdx < 0) return;
            var seen = new HashSet<string>(existing.Select(TrackKey));
            var merged = new List<TrackItem>(existing.Take(currentIdx + 1));
            int inserted = 0;
            foreach (var t in recommendations)
            {
                if (t.Id > 0 && seen.Add(TrackKey(t))) { merged.Add(t); inserted++; }
            }
            merged.AddRange(existing.Skip(currentIdx + 1));
            if (inserted == 0)
            {
                ShowToast("心动模式暂时没有新的推荐歌曲，将按当前队列继续播放", 2.4);
                return;
            }
            _player.SetQueueAndSelect(merged, current);
            _currentQueueName = "心动模式";
            SaveLastPlaybackState();
            if (_isQueueOpen) RenderQueue();
            ShowToast($"心动模式已生效，为你穿插了 {inserted} 首相似推荐", 2.4);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Heartbeat", ex.Message);
            ShowToast("心动推荐加载失败，将按当前队列顺序播放", 2.4);
        }
    }
}
