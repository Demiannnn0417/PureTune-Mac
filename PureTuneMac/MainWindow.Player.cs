using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    private bool _reconnecting;
    private long _lastNowPlayingSecond = -1;
    private DispatcherTimer? _sleepTimer;
    private DateTime? _sleepTimerEndUtc;
    private int _sleepTimerMinutes;
    private bool _sleepAtTrackEnd;
    private TextBlock? _sleepStatusText;
    private Button? _sleepIndicatorTopBtn;
    private TextBlock? _sleepIndicatorText;
    private CancellationTokenSource? _sleepFadeCts;
    private bool _sleepFadeActive;
    private double _sleepFadeOriginalVolume = -1;
    private const double SleepFadeLeadSeconds = 8;

    public event Action? LikeStateChanged;

    private void RunOnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    // =====================================================================
    // Session persistence / restore
    // =====================================================================
    private void RestoreLastSession(bool onlyRestoreMatchingSource = false)
    {
        try
        {
            var last = _settings.LastTrack?.ToTrackItem();
            if (last == null) return;
            // Local tracks are independent of the online source and are always restored at startup.
            // When switching online sources, only restore a queue that belongs to the new source.
            if (last.Source == MusicSource.Local)
            {
                if (onlyRestoreMatchingSource) return;
                if (!File.Exists(last.ExternalId)) return;
            }
            else if (last.Source != _activeSource) return;

            var (queueName, queue) = AppSettingsService.LoadLastQueue();
            TrackItem? selected = null;
            if (queue.Count > 0)
            {
                selected = queue.FirstOrDefault(t => SameTrack(t, last));
                var queueSource = last.Source == MusicSource.Local ? MusicSource.Local : _activeSource;
                if (selected == null || queue.Any(t => t.Source != queueSource) || queue.Any(t => !SameTrack(t, last) && t.Source != queueSource))
                    queue = new List<TrackItem>();
            }
            if (queue.Count == 0) queue = new List<TrackItem> { last };
            selected ??= queue.FirstOrDefault(t => SameTrack(t, last)) ?? queue[0];
            if (queueName == "新歌速递" || queueName == "每日推荐" || string.IsNullOrWhiteSpace(queueName)) queueName = "继续播放";
            SetRestoredQueue(queue, selected, queueName, _settings.LastPositionSeconds);
        }
        catch (Exception ex) { DiagnosticLogger.Warn("Restore", ex.Message); }
    }

    private static bool SameTrack(TrackItem a, TrackItem b) =>
        a.Source == b.Source && (a.Source == MusicSource.QQ
            ? (!string.IsNullOrEmpty(a.ExternalId) && a.ExternalId == b.ExternalId)
            : a.Id == b.Id && a.ExternalId == b.ExternalId);

    private void SaveLastPlaybackState()
    {
        try
        {
            if (_currentTrack != null)
            {
                _settings.LastTrack = SavedTrackSnapshot.FromTrack(_currentTrack);
                _settings.LastPositionSeconds = _player.Position.TotalSeconds;
                var queue = _player.Queue;
                if (queue.Count > 0)
                    AppSettingsService.SaveLastQueue(_currentQueueName, queue, _currentTrack.Id);
            }
            _settings.LastPlayMode = (int)_player.Mode;
            _settings.Volume = _player.Volume;
            _settings.IsMuted = _player.IsMuted;
            _settings.LastMusicSource = _activeSource.ToString();
            if (!_isReallyQuitting) SaveSettings();
        }
        catch (Exception ex) { DiagnosticLogger.Warn("SavePlayback", ex.Message); }
    }

    // =====================================================================
    // Player events
    // =====================================================================
    private void HookPlayerEvents()
    {
        _player.TrackChanged += track => RunOnUi(() => OnPlayerTrackChanged(track));
        _player.PlayStateChanged += playing => RunOnUi(() =>
        {
            UpdatePlayButton();
            UpdateNowPlaying();
            RefreshDesktopLyrics();
            UpdateImmersivePlayState();
            RefreshMiniPlayer();
            SyncExclusiveOutputToPlayback();
        });
        _player.PositionUpdated += (pos, dur) => RunOnUi(() => OnPlayerPositionUpdated(pos, dur));
        _player.PlaybackError += msg => RunOnUi(() => ShowToast($"播放失败：{msg}", 3.5));
        _player.StreamPlaybackFailed += (track, url) => RunOnUi(async () =>
        {
            if (_reconnecting || _currentTrack == null || !SameTrack(_currentTrack, track)) return;
            var resume = _player.GetResumePosition(track) ?? _player.Position;
            await ReconnectTrackAsync(track, resume);
        });
        _player.RequestPlayTrack += track => RunOnUi(async () =>
        {
            var pos = _player.GetResumePosition(track)?.TotalSeconds ?? 0;
            await StartTrackAsync(track, pos);
        });
        _player.GaplessTrackAdvanced += track => RunOnUi(() => OnGaplessAdvanced(track));
        _player.StopAfterCurrentReached += () => RunOnUi(OnSleepAtTrackEndReached);
        _player.RequestNextPrefetch += next => RunOnUi(async () => await PrefetchNextAsync(next));
        _player.PlaybackOrderChanged += () => RunOnUi(() =>
        {
            if (_isQueueOpen) RenderQueue();
            SaveLastPlaybackState();
        });
        _player.StreamReconnectRequested += (track, resume) => RunOnUi(async () =>
        {
            if (!_reconnecting) await ReconnectTrackAsync(track, resume);
        });
        _player.TrackFinished += (track, secs) => RunOnUi(() =>
        {
            if (track.Source == MusicSource.Netease && track.Id > 0 && !_scrobbleSent && secs >= 10)
            {
                _scrobbleSent = true;
                long songId = track.CloudSongId > 0 ? track.CloudSongId : track.Id;
                _ = _api.ScrobbleTrackAsync(songId, 0, (int)Math.Max(10, secs), "playend");
            }
        });
    }

    private void OnGaplessAdvanced(TrackItem track)
    {
        _currentTrack = track;
        _scrobbleSent = false;
        SaveLastPlaybackState();
        PlaybackStateChanged?.Invoke();
        RefreshMiniPlayer();
    }

    private void OnPlayerTrackChanged(TrackItem track)
    {
        _currentTrack = track;
        _scrobbleSent = false;
        _lastNowPlayingSecond = -1;
        try { RecentPlayService.Record(track); } catch { }
        UpdatePlayerBarVisuals();
        PlaybackStateChanged?.Invoke();
        _ = LoadLyricsAsync(track);
        _ = RefreshCoverPaletteFromCurrentAsync();
        SaveLastPlaybackState();
        UpdateNowPlaying();
        RefreshDesktopLyrics();
        RefreshMiniPlayer();
        if (_isLyricsOpen)
        {
            _activeLyric = -1;
            RenderImmersive();
        }
        if (_isQueueOpen) RenderQueue();
        UpdateImmersiveHeader();
    }

    private void OnPlayerPositionUpdated(TimeSpan pos, TimeSpan dur)
    {
        bool hasTrack = _currentTrack != null;
        if (!hasTrack) return;
        double durSec = dur.TotalSeconds > 0 ? dur.TotalSeconds : EffectiveDuration().TotalSeconds;
        double posSec = Math.Clamp(pos.TotalSeconds, 0, Math.Max(0, durSec));
        if (_progressSlider != null && !_draggingProgress)
        {
            _syncingProgress = true;
            if (Math.Abs(_progressSlider.Maximum - Math.Max(1, durSec)) > 0.05) _progressSlider.Maximum = Math.Max(1, durSec);
            _progressSlider.Value = posSec;
            _syncingProgress = false;
            if (_timeCurrentText != null) _timeCurrentText.Text = Ui.FormatDuration(TimeSpan.FromSeconds(posSec));
            if (_timeTotalText != null) _timeTotalText.Text = Ui.FormatDuration(TimeSpan.FromSeconds(durSec));
        }
        if (!_draggingProgress && _isLyricsOpen) UpdateImmersiveProgress(posSec, durSec);
        UpdateActiveLyric(pos);
        if (_isLyricsOpen)
        {
            UpdateActiveWordProgress(pos);
            if (!_isCoverFocus) UpdateSpectrumFrame();
        }
        if (_playerGlass != null && !_isLyricsOpen && NormalizeGlassIntensity(_settings.GlassIntensity) == "High")
        {
            _glassTime += 0.05f;
            _playerGlass.SetTime(_glassTime);
        }
        UpdateNowPlayingThrottled(posSec, durSec);
        RefreshMiniPlayer();

        if (DateTime.UtcNow - _lastPositionSave > TimeSpan.FromSeconds(5))
        {
            _lastPositionSave = DateTime.UtcNow;
            _settings.LastPositionSeconds = posSec;
            SaveLastPlaybackState();
        }

        if (!_scrobbleSent && _activeSource == MusicSource.Netease && _currentTrack is { Source: MusicSource.Netease } nt && posSec >= 15)
        {
            _scrobbleSent = true;
            long songId = nt.CloudSongId > 0 ? nt.CloudSongId : nt.Id;
            _ = _api.ScrobbleTrackAsync(songId, 0, (int)posSec, "play");
        }
    }

    private TimeSpan EffectiveDuration()
    {
        var d = _player.Duration;
        if (d.TotalMilliseconds > 100) return d;
        return TimeSpan.FromMilliseconds(_currentTrack?.DurationMs ?? 0);
    }

    // =====================================================================
    // Track start / URL resolution
    // =====================================================================
    private async Task PlayTracksAsync(List<TrackItem> tracks, string queueName, int index)
    {
        if (tracks.Count == 0) return;
        index = Math.Clamp(index, 0, tracks.Count - 1);
        _currentQueueName = string.IsNullOrWhiteSpace(queueName) ? "播放列表" : queueName;
        _player.SetQueueAndSelect(tracks, tracks[index]);
        await StartTrackAsync(tracks[index], 0);
    }

    private async Task StartTrackAsync(TrackItem track, double startSeconds = 0, bool reconnect = false)
    {
        _playCts?.Cancel();
        _playCts?.Dispose();
        var cts = new CancellationTokenSource();
        _playCts = cts;
        var ct = cts.Token;

        var queue = _player.Queue;
        if (!queue.Any(t => SameTrack(t, track)))
            _player.SetQueueAndSelect(new[] { track }, track);

        _currentTrack = track;
        UpdatePlayerBarVisuals();
        PlaybackStateChanged?.Invoke();
        UpdateNowPlaying();
        if (_isLyricsOpen) UpdateImmersiveHeader();
        if (_isQueueOpen) RenderQueue();

        try
        {
            string? url = null, error = null;
            bool isLocal = false;
            AudioQuality? actual = null;

            if (track.Source == MusicSource.Local)
            {
                if (!File.Exists(track.ExternalId)) { ShowToast("找不到本地音频文件"); return; }
                url = track.ExternalId;
                isLocal = true;
                actual = null;
            }
            else if (track.Source == MusicSource.Netease)
            {
                var quality = _player.Quality;
                var resolved = await ResolveNeteaseUrlAsync(track, quality, reconnect, ct);
                if (ct.IsCancellationRequested) return;
                url = resolved.Url;
                actual = resolved.ActualQuality ?? quality;
                if (string.IsNullOrEmpty(url))
                {
                    error = quality >= AudioQuality.Lossless
                        ? "无法获取播放地址：该歌曲可能需要会员权益或暂无版权"
                        : "无法获取播放地址：该歌曲暂无版权或需要登录";
                }
            }
            else
            {
                if (!_qq.HasCookie)
                {
                    ShowToast("播放 QQ 音乐歌曲前请先登录 QQ 音乐账号");
                    ShowLoginOverlay(MusicSource.QQ);
                    return;
                }
                var quality = _player.Quality;
                var result = await _qq.GetSongUrlAsync(track.ExternalId, quality, track.MediaMid, ct);
                if (ct.IsCancellationRequested) return;
                url = result.Url;
                error = result.Error;
                actual = result.ActualQuality ?? quality;
                if (string.IsNullOrEmpty(url))
                {
                    // Upstream parity: when QQ's CDN refuses to hand out a plain URL (VIP-limited tracks),
                    // try matching the same song on NetEase with the user's NetEase quality preference.
                    var fallback = await TryNeteaseFallbackForQqAsync(track, ct);
                    if (fallback.Url != null)
                    {
                        url = fallback.Url;
                        actual = fallback.ActualQuality ?? GetPreferredQuality(MusicSource.Netease);
                        error = null;
                        ShowToast("QQ 音乐该曲受限，已自动匹配网易云音源播放", 3);
                    }
                }
                if (string.IsNullOrEmpty(url) && string.IsNullOrEmpty(error)) error = "QQ 音乐没有返回可播放地址";
            }

            if (ct.IsCancellationRequested || _currentTrack != track) return;
            if (string.IsNullOrEmpty(url))
            {
                ShowToast(error ?? "无法播放这首歌曲", 3.6);
                UpdatePlayButton();
                return;
            }

            _currentActualQuality = actual ?? _player.Quality;
            UpdatePlayerBarVisuals();
            bool ok = await _player.PlayUrlAsync(track, url, isLocal, 0, cancellationToken: ct,
                startPosition: startSeconds > 0.2 ? TimeSpan.FromSeconds(startSeconds) : null);
            if (!ok && !ct.IsCancellationRequested && ReferenceEquals(_currentTrack, track))
            {
                // One automatic fresh-URL retry covers expired signed CDN links.
                if (!reconnect && track.Source != MusicSource.Local)
                {
                    await ReconnectTrackAsync(track, TimeSpan.FromSeconds(startSeconds));
                }
                else
                {
                    ShowToast("播放失败，音频流无法打开", 3.2);
                    UpdatePlayButton();
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Playback", $"Start track {track.Name} failed", ex);
            ShowToast("播放失败，请检查网络后重试", 3.2);
            UpdatePlayButton();
        }
    }

    /// <summary>Resolves NetEase cloud-disk IDs with upstream's cloudSongId -> songId fallback.</summary>
    private async Task<(string? Url, AudioQuality? ActualQuality, string? Level)> ResolveNeteaseUrlAsync(TrackItem track, AudioQuality quality, bool forceRefresh, CancellationToken ct)
    {
        var ids = new List<long>(2);
        if (track.CloudSongId > 0) ids.Add(track.CloudSongId);
        if (track.Id > 0 && track.Id != track.CloudSongId) ids.Add(track.Id);
        if (ids.Count == 0) return (null, null, null);
        string? lastLevel = null;
        foreach (long id in ids)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var result = forceRefresh
                    ? await _api.RefreshSongUrlAsync(id, quality, ct)
                    : await _api.GetSongUrlAsync(id, quality, ct);
                if (!string.IsNullOrEmpty(result.Url))
                {
                    return (result.Url, AudioQualityExtensions.FromApiLevel(result.Level) ?? quality, result.Level);
                }
                lastLevel = result.Level ?? lastLevel;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                DiagnosticLogger.Warn("NeteaseUrl", ex.Message);
            }
        }
        return (null, null, lastLevel);
    }

    private static string NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;
        var chars = title.ToLowerInvariant().Where(c => !char.IsWhiteSpace(c) && c is not ('(' or ')' or '（' or '）' or '-' or '—')).ToArray();
        return new string(chars);
    }

    private async Task<(string? Url, AudioQuality? ActualQuality)> TryNeteaseFallbackForQqAsync(TrackItem qqTrack, CancellationToken ct)
    {
        try
        {
            string keyword = $"{qqTrack.Name} {qqTrack.PrimaryArtistName}".Trim();
            if (keyword.Length == 0) return (null, null);
            var results = await _api.SearchSongsAsync(keyword, 5, ct);
            string wanted = NormalizeTitle(qqTrack.Name);
            var match = results.FirstOrDefault(r => r.Id > 0 && NormalizeTitle(r.Name) == wanted &&
                (r.DurationMs <= 0 || qqTrack.DurationMs <= 0 || Math.Abs(r.DurationMs - qqTrack.DurationMs) < 6000));
            if (match == null) return (null, null);
            var quality = GetPreferredQuality(MusicSource.Netease);
            var (url, actual, _) = await ResolveNeteaseUrlAsync(match, quality, false, ct);
            return (url, actual);
        }
        catch (OperationCanceledException) { return (null, null); }
        catch (Exception ex) { DiagnosticLogger.Warn("QQFallback", ex.Message); return (null, null); }
    }

    private async Task ReconnectTrackAsync(TrackItem track, TimeSpan resumePos)
    {
        if (_reconnecting) return;
        _reconnecting = true;
        try
        {
            if (_currentTrack == null || !SameTrack(_currentTrack, track)) return;
            await StartTrackAsync(track, Math.Max(0, resumePos.TotalSeconds - 0.5), reconnect: true);
        }
        finally { _reconnecting = false; }
    }

    private async Task PrefetchNextAsync(TrackItem next)
    {
        try
        {
            _prefetchCts?.Cancel();
            _prefetchCts?.Dispose();
            var cts = new CancellationTokenSource();
            _prefetchCts = cts;
            var ct = cts.Token;
            string? url = null;
            bool isLocal = false;
            if (next.Source == MusicSource.Local) { url = next.ExternalId; isLocal = true; }
            else if (next.Source == MusicSource.Netease)
            {
                url = (await ResolveNeteaseUrlAsync(next, _player.Quality, false, ct)).Url;
            }
            else if (_qq.HasCookie)
            {
                url = (await _qq.GetSongUrlAsync(next.ExternalId, _player.Quality, next.MediaMid, ct)).Url;
            }
            if (ct.IsCancellationRequested || string.IsNullOrEmpty(url)) return;
            _player.PreloadNextUrl(next, url, isLocal, () =>
            {
                var upcoming = _player.PeekNextTrack(1);
                return upcoming != null && SameTrack(upcoming, next);
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { DiagnosticLogger.Warn("Prefetch", ex.Message); }
    }

    // =====================================================================
    // Transport controls
    // =====================================================================
    private async Task TogglePlayPauseAsync()
    {
        if (_currentTrack == null)
        {
            var first = _allTracksInView.FirstOrDefault();
            if (first != null)
            {
                await PlayTracksAsync(_currentTracks.Count > 0 ? _currentTracks.ToList() : _allTracksInView.ToList(), _currentQueueName, 0);
            }
            else
            {
                ShowToast("先从列表中选择一首歌曲开始播放");
            }
            return;
        }

        var engineTrack = _player.CurrentTrack;
        if (engineTrack == null || !SameTrack(engineTrack, _currentTrack))
        {
            await StartTrackAsync(_currentTrack, _settings.LastPositionSeconds > 0 ? _settings.LastPositionSeconds : 0);
            return;
        }
        _player.TogglePlayPause();
        UpdatePlayButton();
        UpdateNowPlaying();
        RefreshDesktopLyrics();
        SaveLastPlaybackState();
    }

    private void SeekRelative(int seconds)
    {
        if (_currentTrack == null) return;
        var dur = EffectiveDuration();
        if (dur <= TimeSpan.Zero) return;
        var target = _player.Position + TimeSpan.FromSeconds(seconds);
        if (target < TimeSpan.Zero) target = TimeSpan.Zero;
        if (target > dur) target = dur;
        _player.Seek(target);
        ShowToast(seconds > 0 ? $"快进 {seconds} 秒" : $"快退 {-seconds} 秒", 1.1);
    }

    private async Task NextTrackAsync()
    {
        var next = _player.GetNextTrack(manual: true);
        if (next == null)
        {
            ShowToast("播放队列为空");
            return;
        }
        await StartTrackAsync(next, 0);
    }

    private async Task PreviousTrackAsync()
    {
        if (_player.Queue.Count == 0)
        {
            ShowToast("播放队列为空");
            return;
        }
        if (_player.Position > TimeSpan.FromSeconds(4))
        {
            _player.Seek(TimeSpan.Zero);
            return;
        }
        var prev = _player.GetPreviousTrack();
        if (prev != null) await StartTrackAsync(prev, 0);
    }

    private void EnsureSleepTimer()
    {
        if (_sleepTimer != null) return;
        _sleepTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _sleepTimer.Tick += (_, _) => TickSleepTimer();
        _sleepTimer.Start();
    }

    private void TickSleepTimer()
    {
        if (_sleepTimerEndUtc is not { } end)
        {
            if (_sleepAtTrackEnd) UpdateTrayToolTip();
            return;
        }
        var remaining = end - DateTime.UtcNow;
        if (remaining > TimeSpan.Zero)
        {
            if (_player.IsPlaying && !_sleepFadeActive && remaining.TotalSeconds <= SleepFadeLeadSeconds)
                StartSleepFade(remaining);
            else if (!_player.IsPlaying && _sleepFadeActive)
                CancelSleepFade(restoreVolume: true);
            UpdateSleepIndicator();
            if (_isSettingsOpen && _settingsTab == "playback" && _sleepStatusText != null)
                _sleepStatusText.Text = SleepTimerStatusText();
            UpdateTrayToolTip();
            return;
        }
        FinishSleepTimer(expired: true);
    }

    private void StartSleepFade(TimeSpan remaining)
    {
        CancelSleepFade(restoreVolume: true);
        _sleepFadeActive = true;
        _sleepFadeOriginalVolume = _player.Volume;
        var cts = new CancellationTokenSource();
        _sleepFadeCts = cts;
        _ = RunSleepFadeAsync(remaining, cts.Token, _sleepFadeOriginalVolume);
    }

    private async Task RunSleepFadeAsync(TimeSpan remaining, CancellationToken ct, double originalVolume)
    {
        var watch = Stopwatch.StartNew();
        double totalMs = Math.Max(300, remaining.TotalMilliseconds);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                double t = Math.Clamp(watch.Elapsed.TotalMilliseconds / totalMs, 0, 1);
                double eased = t * t * (3 - 2 * t);
                double vol = Math.Max(0, originalVolume * (1 - eased));
                _player.Volume = vol;
                if (_volumeSlider != null)
                {
                    _syncingVolume = true;
                    _volumeSlider.Value = vol;
                    _syncingVolume = false;
                }
                if (t >= 1) break;
                await Task.Delay(100, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private void RestoreSleepFadeVolume(double volume)
    {
        _player.Volume = volume;
        if (_volumeSlider != null)
        {
            _syncingVolume = true;
            _volumeSlider.Value = volume;
            _syncingVolume = false;
        }
    }

    private void CancelSleepFade(bool restoreVolume)
    {
        _sleepFadeCts?.Cancel();
        _sleepFadeCts?.Dispose();
        _sleepFadeCts = null;
        bool wasActive = _sleepFadeActive;
        _sleepFadeActive = false;
        if (restoreVolume && wasActive && _sleepFadeOriginalVolume >= 0)
            RestoreSleepFadeVolume(_sleepFadeOriginalVolume);
        _sleepFadeOriginalVolume = -1;
    }

    private void FinishSleepTimer(bool expired)
    {
        double restoreVolume = _sleepFadeActive ? _sleepFadeOriginalVolume : -1;
        CancelSleepFade(restoreVolume: false);
        _sleepTimerEndUtc = null;
        _sleepTimerMinutes = 0;
        _sleepAtTrackEnd = false;
        _player.SetStopAfterCurrent(false);
        UpdateSleepIndicator();
        UpdateTrayToolTip();
        bool paused = false;
        if (expired && _player.IsPlaying)
        {
            _player.TogglePlayPause();
            UpdatePlayButton();
            UpdateNowPlaying();
            RefreshDesktopLyrics();
            UpdateImmersivePlayState();
            paused = true;
        }
        if (restoreVolume >= 0) RestoreSleepFadeVolume(restoreVolume);
        if (expired) ShowToast(paused ? "定时关闭：已暂停播放" : "定时关闭时间已到", 2.6);
        if (_isSettingsOpen && _settingsTab == "playback" && _sleepStatusText != null)
            _sleepStatusText.Text = SleepTimerStatusText();
    }

    private static string FormatSleepMinutes(int minutes) =>
        minutes >= 60 ? (minutes % 60 == 0 ? $"{minutes / 60} 小时" : $"{minutes / 60.0:0.#} 小时") : $"{minutes} 分钟";

    internal void StartSleepTimer(int minutes)
    {
        if (minutes <= 0) return;
        EnsureSleepTimer();
        CancelSleepFade(restoreVolume: true);
        _sleepAtTrackEnd = false;
        _player.SetStopAfterCurrent(false);
        _sleepTimerMinutes = minutes;
        _sleepTimerEndUtc = DateTime.UtcNow.AddMinutes(minutes);
        UpdateSleepIndicator();
        UpdateTrayToolTip();
        ShowToast($"定时关闭：将在 {FormatSleepMinutes(minutes)}后暂停播放", 2.2);
        if (_isSettingsOpen && _settingsTab == "playback" && _sleepStatusText != null)
            _sleepStatusText.Text = SleepTimerStatusText();
    }

    internal void SetSleepAtTrackEnd()
    {
        EnsureSleepTimer();
        if (_currentTrack == null) { ShowToast("还没有播放歌曲"); return; }
        CancelSleepFade(restoreVolume: true);
        _sleepTimerEndUtc = null;
        _sleepTimerMinutes = 0;
        _sleepAtTrackEnd = true;
        _player.SetStopAfterCurrent(true);
        UpdateSleepIndicator();
        UpdateTrayToolTip();
        ShowToast("定时关闭：当前歌曲播放结束后将暂停", 2.4);
        if (_isSettingsOpen && _settingsTab == "playback" && _sleepStatusText != null)
            _sleepStatusText.Text = SleepTimerStatusText();
    }

    internal void CancelSleepTimer()
    {
        bool had = _sleepTimerEndUtc != null || _sleepAtTrackEnd;
        CancelSleepFade(restoreVolume: true);
        _sleepTimerEndUtc = null;
        _sleepTimerMinutes = 0;
        _sleepAtTrackEnd = false;
        _player.SetStopAfterCurrent(false);
        UpdateSleepIndicator();
        UpdateTrayToolTip();
        if (had) ShowToast("已取消定时关闭", 1.8);
        if (_isSettingsOpen && _settingsTab == "playback" && _sleepStatusText != null)
            _sleepStatusText.Text = SleepTimerStatusText();
    }

    private void OnSleepAtTrackEndReached()
    {
        if (!_sleepAtTrackEnd) return;
        _sleepAtTrackEnd = false;
        _sleepTimerEndUtc = null;
        _sleepTimerMinutes = 0;
        UpdateSleepIndicator();
        UpdateTrayToolTip();
        ShowToast("定时关闭：当前歌曲已播放完毕，已暂停播放", 2.8);
        if (_isSettingsOpen && _settingsTab == "playback" && _sleepStatusText != null)
            _sleepStatusText.Text = SleepTimerStatusText();
    }

    internal string SleepTimerStatusText()
    {
        if (_sleepTimerEndUtc is { } end)
        {
            var remain = end - DateTime.UtcNow;
            if (remain < TimeSpan.Zero) remain = TimeSpan.Zero;
            int totalSec = (int)Math.Ceiling(remain.TotalSeconds);
            return $"当前：剩余 {totalSec / 60:00}:{totalSec % 60:00} 后暂停播放" + (_sleepFadeActive ? "（音量渐弱中）" : string.Empty);
        }
        return _sleepAtTrackEnd ? "当前：播放完当前歌曲后暂停" : "当前：未开启定时关闭";
    }

    private void UpdateSleepIndicator()
    {
        if (_sleepIndicatorTopBtn == null || _sleepIndicatorText == null) return;
        if (_sleepTimerEndUtc is { } end)
        {
            var remain = end - DateTime.UtcNow;
            if (remain < TimeSpan.Zero) remain = TimeSpan.Zero;
            int totalSec = (int)Math.Ceiling(remain.TotalSeconds);
            _sleepIndicatorTopBtn.IsVisible = true;
            _sleepIndicatorText.Text = $"{totalSec / 60:00}:{totalSec % 60:00}";
            ToolTip.SetTip(_sleepIndicatorTopBtn, "定时关闭进行中，点击取消");
        }
        else if (_sleepAtTrackEnd)
        {
            _sleepIndicatorTopBtn.IsVisible = true;
            _sleepIndicatorText.Text = "播完暂停";
            ToolTip.SetTip(_sleepIndicatorTopBtn, "当前歌曲播放结束后暂停，点击取消");
        }
        else
        {
            _sleepIndicatorTopBtn.IsVisible = false;
        }
    }

    private void ShowQualityMenu()
    {
        var t = AppTheme.Current;
        var flyout = new MenuFlyout();
        if (_activeSource == MusicSource.QQ)
        {
            foreach (var q in new[] { AudioQuality.Standard, AudioQuality.Higher, AudioQuality.ExHigh, AudioQuality.Lossless, AudioQuality.HiRes, AudioQuality.Spatial, AudioQuality.Master })
            {
                var quality = q;
                string label = quality.ToDisplayName(MusicSource.QQ) + (quality == _player.Quality ? "  ✓" : string.Empty);
                flyout.Items.Add(Ui.Menu(label, () => _ = ChangeQualityAsync(quality)));
            }
        }
        else
        {
            foreach (var q in new[]
            {
                AudioQuality.Standard, AudioQuality.Higher, AudioQuality.ExHigh, AudioQuality.Lossless,
                AudioQuality.HiRes, AudioQuality.Spatial, AudioQuality.Dolby, AudioQuality.Sky, AudioQuality.Master
            })
            {
                var quality = q;
                string label = quality.ToDisplayName(MusicSource.Netease) + (quality == _player.Quality ? "  ✓" : string.Empty);
                flyout.Items.Add(Ui.Menu(label, () => _ = ChangeQualityAsync(quality)));
            }
        }
        flyout.ShowAt((Control?)_qualityText ?? _playerHost);
    }

    private async Task ChangeQualityAsync(AudioQuality quality)
    {
        if (_player.Quality == quality && _currentActualQuality == quality) return;
        _player.Quality = quality;
        if (_activeSource == MusicSource.QQ) _settings.QQQuality = quality;
        else _settings.Quality = quality;
        _currentActualQuality = quality;
        SaveSettings();
        ShowToast($"已切换音质：{quality.ToDisplayName(_activeSource)}");
        UpdatePlayerBarVisuals();
        if (_currentTrack == null) return;

        var track = _currentTrack;
        var playing = _player.IsPlaying;
        var pos = _player.Position;
        bool wasLocal = track.Source == MusicSource.Local;
        if (wasLocal) return;

        _playCts?.Cancel();
        _playCts?.Dispose();
        var cts = new CancellationTokenSource();
        _playCts = cts;
        try
        {
            string? url = null;
            AudioQuality? actual = quality;
            if (track.Source == MusicSource.Netease)
            {
                var resolved = await ResolveNeteaseUrlAsync(track, quality, false, cts.Token);
                url = resolved.Url;
                actual = resolved.ActualQuality ?? quality;
                if (string.IsNullOrEmpty(url)) { ShowToast("当前音质暂不可用，已保留原音质"); return; }
            }
            else if (_qq.HasCookie)
            {
                var (u, q, err) = await _qq.GetSongUrlAsync(track.ExternalId, quality, track.MediaMid, cts.Token);
                url = u; actual = q ?? quality;
                if (string.IsNullOrEmpty(url)) { ShowToast(err ?? "当前音质不可用"); return; }
            }
            if (cts.IsCancellationRequested || _currentTrack != track) return;
            if (string.IsNullOrEmpty(url)) { ShowToast("当前音质暂不可用，已保留原音质"); return; }
            _currentActualQuality = actual ?? quality;
            UpdatePlayerBarVisuals();
            bool ok = await _player.SwitchQualityKeepingPositionAsync(track, url, pos, playing, isLocalFile: false);
            if (!ok) ShowToast("音质切换失败，请稍后重试");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { DiagnosticLogger.Error("Quality", "Switch quality failed", ex); ShowToast("音质切换失败"); }
    }

    private void ToggleMute()
    {
        _player.IsMuted = !_player.IsMuted;
        bool muted = _player.IsMuted;
        if (_volumeSlider != null)
        {
            _syncingVolume = true;
            _volumeSlider.Value = muted ? 0 : _player.Volume;
            _syncingVolume = false;
        }
        if (_muteBtn != null)
        {
            var t = AppTheme.Current;
            _muteBtn.Content = Ui.Icon(muted ? Icons.Mute : Icons.Volume, 18, Ui.B(t.TextSecondary));
            ToolTip.SetTip(_muteBtn, muted ? "取消静音" : "静音");
        }
        SaveSettings();
    }

    private void AdjustVolume(double delta)
    {
        double vol = Math.Clamp(_player.Volume + delta, 0, 1);
        _player.Volume = vol;
        if (_player.IsMuted && vol > 0.001)
        {
            _player.IsMuted = false;
            if (_muteBtn != null) _muteBtn.Content = Ui.Icon(Icons.Volume, 18, Ui.B(AppTheme.Current.TextSecondary));
        }
        if (_volumeSlider != null)
        {
            _syncingVolume = true;
            _volumeSlider.Value = vol;
            _syncingVolume = false;
        }
        SaveSettings();
        ShowToast($"音量 {Math.Round(vol * 100)}%", 1.2);
    }

    // =====================================================================
    // Lyrics loading / tracking
    // =====================================================================
    private async Task LoadLyricsAsync(TrackItem track)
    {
        _trackLoadCts?.Cancel();
        _trackLoadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _trackLoadCts = cts;
        _lyrics = new List<LyricLine>();
        _lyricsLoading = true;
        _activeLyric = -1;
        if (_isLyricsOpen) RenderLyricsIntoHost();
        try
        {
            List<LyricLine> lines;
            if (track.Source == MusicSource.Local)
                lines = LocalMusicService.TryLoadLocalLyrics(track.ExternalId);
            else if (track.Source == MusicSource.QQ)
                lines = await _qq.GetLyricsAsync(track.ExternalId, Math.Abs(track.Id), cts.Token);
            else
                lines = await _api.GetLyricsAsync(track.CloudSongId > 0 ? track.CloudSongId : track.Id, cts.Token);
            if (cts.IsCancellationRequested || _currentTrack != track) return;
            _lyrics = lines ?? new List<LyricLine>();
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Lyrics", ex.Message);
            _lyrics = new List<LyricLine>();
        }
        finally
        {
            if (ReferenceEquals(_trackLoadCts, cts)) _lyricsLoading = false;
        }
        if (cts.IsCancellationRequested || _currentTrack != track) return;
        _activeLyric = -1;
        UpdateActiveLyric(_player.Position);
        if (_isLyricsOpen)
        {
            RenderLyricsIntoHost();
            UpdateLyricsToggleButtons();
        }
        RefreshDesktopLyrics();
    }

    private int FindActiveLyric(TimeSpan pos)
    {
        if (_lyrics.Count == 0) return -1;
        double ms = (pos + TimeSpan.FromMilliseconds(_settings.LyricsOffsetMs)).TotalMilliseconds;
        int lo = 0, hi = _lyrics.Count - 1, result = 0;
        if (ms < _lyrics[0].Time.TotalMilliseconds) return 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (_lyrics[mid].Time.TotalMilliseconds <= ms) { result = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return result;
    }

    private void UpdateActiveLyric(TimeSpan pos)
    {
        int idx = FindActiveLyric(pos);
        if (idx == _activeLyric) return;
        _activeLyric = idx;
        if (_isLyricsOpen) UpdateLyricsHighlight(pos);
        RefreshDesktopLyrics();
        RefreshMiniPlayer();
    }

    public LyricLine? CurrentLyric => _activeLyric >= 0 && _activeLyric < _lyrics.Count ? _lyrics[_activeLyric] : null;
    public LyricLine? NextLyric => _activeLyric >= 0 && _activeLyric + 1 < _lyrics.Count ? _lyrics[_activeLyric + 1] : null;
    public IReadOnlyList<LyricLine> Lyrics => _lyrics;
    public bool LyricsLoading => _lyricsLoading;
    public TrackItem? CurrentTrack => _currentTrack;
    public AudioPlayerService Player => _player;
    public AppSettings Settings => _settings;

    // =====================================================================
    // Likes
    // =====================================================================
    private static string TrackKey(TrackItem t) => t.Source switch
    {
        MusicSource.QQ => $"QQ:{(string.IsNullOrEmpty(t.ExternalId) ? t.Id.ToString() : t.ExternalId)}",
        MusicSource.Local => $"LOCAL:{t.Id}",
        _ => $"NE:{t.Id}"
    };

    private bool IsTrackLiked(TrackItem track) => _likedKeys.Contains(TrackKey(track));

    private void RemoveLikedKeys(Func<string, bool> predicate)
    {
        foreach (var key in _likedKeys.Where(predicate).ToList()) _likedKeys.Remove(key);
    }

    private async Task ToggleLikeCurrentAsync()
    {
        if (_currentTrack == null) { ShowToast("还没有播放歌曲"); return; }
        await ToggleLikeAsync(_currentTrack);
    }

    private async Task ToggleLikeAsync(TrackItem track)
    {
        if (track.Source == MusicSource.Local) { ShowToast("本地歌曲不支持云端收藏"); return; }
        if (!IsLoggedIn(track.Source))
        {
            ShowToast("请先登录账号后再收藏歌曲");
            ShowLoginOverlay(track.Source);
            return;
        }
        bool target = !IsTrackLiked(track);
        bool ok;
        if (track.Source == MusicSource.QQ)
            ok = await _qq.SetSongLikedAsync(Math.Abs(track.Id), 0, target);
        else
            ok = await _api.ToggleLikeSongAsync(track.Id, target);

        if (!ok) { ShowToast(target ? "收藏失败，请稍后重试" : "取消收藏失败，请稍后重试"); return; }
        string key = TrackKey(track);
        if (target) _likedKeys.Add(key); else _likedKeys.Remove(key);
        if (track.Source == MusicSource.QQ)
        {
            if (target) _qqLikedIds.Add(track.ExternalId); else _qqLikedIds.Remove(track.ExternalId);
        }
        _playlistCache.Clear();
        ShowToast(target ? "已添加到我喜欢的音乐" : "已取消喜欢");
        UpdatePlayerBarVisuals();
        LikeStateChanged?.Invoke();
        RefreshSidebar();
        if (_isLyricsOpen) RenderImmersive();
    }

    // =====================================================================
    // Window lifecycle / keyboard shortcuts
    // =====================================================================
    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_isReallyQuitting) return;
        e.Cancel = true;
        SaveLastPlaybackState();
        HideToTray();
    }

    public void HideToTray()
    {
        RememberWindowBounds();
        SaveLastPlaybackState();
        SaveSettings();
        Hide();
        // Hiding the whole app (not just the window) makes a Dock-icon click / Cmd-Tab trigger
        // didBecomeActive, which our native observer uses to restore the window. When a floating
        // desktop-lyrics window is visible we keep the app active so it stays on screen.
        if (_desktopLyrics?.IsVisible != true) MacNative.HideApp();
    }

    public void RestoreFromTray()
    {
        MacNative.ShowApp();
        Show();
        WindowState = WindowState.Normal;
        Activate();
        if (_settings.DesktopLyricsOnMinimize == true && _desktopLyrics != null)
            _desktopLyrics.IsVisible = true;
        UpdateNowPlaying();
    }

    public void QuitApplication(bool fromSystem = false)
    {
        if (_isReallyQuitting) return;
        _isReallyQuitting = true;
        try
        {
            RememberWindowBounds();
            SaveLastPlaybackState();
            AppSettingsService.Save(_settings);
            _desktopLyrics?.ForceClose();
            _miniPlayer?.ForceClose();
            ReleaseExclusiveAudio();
            _updateDownloadCts?.Cancel();
            _updateDownloadCts?.Dispose();
            _updateService.Dispose();
            DisposeMac();
            _player.Dispose();
            _api.Dispose();
            _qq.Dispose();
            AppSettingsService.CleanupAllStreamTempFiles(_settings.CustomTempCacheDir);
        }
        catch (Exception ex) { DiagnosticLogger.Error("Quit", "Cleanup failed", ex); }
        if (fromSystem) return; // the lifetime is already shutting down via Cmd+Q / logout
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
        else
            Close();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (_hotkeyCaptureKind != null && CaptureHotkeyFromKey(e)) return;
        NotifyImmersiveChromeActivity();
        bool typing = FocusManager?.GetFocusedElement() is TextBox;
        if (e.Key == Key.Escape)
        {
            if (_dialogHost.IsVisible) { CloseDialog(); e.Handled = true; return; }
            if (_isQueueOpen) { ToggleQueue(); e.Handled = true; return; }
            if (_isLyricsOpen)
            {
                if (WindowState == WindowState.FullScreen) { ToggleFullscreen(); e.Handled = true; return; }
                CloseLyricsView();
                e.Handled = true;
                return;
            }
            if (WindowState == WindowState.FullScreen) { ToggleFullscreen(); e.Handled = true; }
            return;
        }
        if (typing) return;

        if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }
        bool command = e.KeyModifiers == KeyModifiers.Meta || e.KeyModifiers == KeyModifiers.Control;
        if (e.Key == Key.M && (e.KeyModifiers == (KeyModifiers.Meta | KeyModifiers.Shift) || e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift)))
        {
            ToggleMiniPlayer();
            e.Handled = true;
        }
        else if (e.Key == Key.Space)
        {
            _ = TogglePlayPauseAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Left && e.KeyModifiers == KeyModifiers.None)
        {
            _ = PreviousTrackAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Right && e.KeyModifiers == KeyModifiers.None)
        {
            _ = NextTrackAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Left && e.KeyModifiers == KeyModifiers.Shift)
        {
            SeekRelative(-5);
            e.Handled = true;
        }
        else if (e.Key == Key.Right && e.KeyModifiers == KeyModifiers.Shift)
        {
            SeekRelative(5);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && (e.KeyModifiers == KeyModifiers.None || command))
        {
            AdjustVolume(0.05);
            e.Handled = true;
        }
        else if (e.Key == Key.Down && (e.KeyModifiers == KeyModifiers.None || command))
        {
            AdjustVolume(-0.05);
            e.Handled = true;
        }
        else if (e.Key == Key.F && command)
        {
            _searchBox?.Focus();
            _searchBox?.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.L && command)
        {
            if (!_isLyricsOpen) OpenLyricsView();
            e.Handled = true;
        }
        else if (e.Key == Key.OemComma && command)
        {
            if (!_dialogHost.IsVisible) OpenSettings();
            e.Handled = true;
        }
        else if (e.Key == Key.D1 && command)
        {
            HideSearchSuggest();
            _ = NavigateNavAsync("discover");
            e.Handled = true;
        }
        else if (e.Key == Key.D2 && command)
        {
            HideSearchSuggest();
            _ = NavigateNavAsync("recent");
            e.Handled = true;
        }
        else if (e.Key == Key.D3 && command)
        {
            HideSearchSuggest();
            _ = NavigateNavAsync("local");
            e.Handled = true;
        }
        else if (e.Key == Key.OemOpenBrackets && e.KeyModifiers == KeyModifiers.None)
        {
            ShiftLyricsOffset(-500);
            e.Handled = true;
        }
        else if (e.Key == Key.OemCloseBrackets && e.KeyModifiers == KeyModifiers.None)
        {
            ShiftLyricsOffset(500);
            e.Handled = true;
        }
    }
}
