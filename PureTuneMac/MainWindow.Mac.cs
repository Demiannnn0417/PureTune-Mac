using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;
using PureTune.Mac.Services;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    private TrayIcon? _trayIcon;
    private bool _macInitialized;

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        if (_macInitialized) return;
        _macInitialized = true;
        RestoreAndClampWindowBounds();
        try { if (PlatformSettings is { } platformSettings) platformSettings.ColorValuesChanged += OnPlatformColorValuesChanged; } catch { }
        if (Environment.GetEnvironmentVariable("PURETUNE_HEADLESS") == "1") return;
        try
        {
            MacNative.EnsureInitialized();
            MacNative.MediaCommand += OnMacMediaCommand;
            MacNative.HotkeyAction += OnMacGlobalHotkey;
            MacNative.DockMenuAction += OnMacDockMenuAction;
            MacNative.Activated += OnMacAppActivated;
            SetupTrayIcon();
            bool dockMenu = MacNative.InstallDockMenu();
            RefreshGlobalHotkeys();
            UpdateNowPlaying();
            DiagnosticLogger.Info("Mac", $"Native bridge initialized | nowPlayingInfo={MacNative.HasNowPlayingInfo()} | dockMenu={dockMenu} items={MacNative.DockMenuItemCount()}");
            ScheduleUpdateCheck();
            if (Environment.GetEnvironmentVariable("PURETUNE_SELFTEST_AUTOPLAY") == "1")
                _ = RunAutoPlaySelfTestAsync();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Mac", "macOS integration init failed", ex);
        }

        if (_settings.DesktopLyricsOnMinimize == true)
            ShowDesktopLyricsWindow();

        var args = Environment.GetCommandLineArgs();
        if (args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase) || a.Equals("--minimized", StringComparison.OrdinalIgnoreCase)))
        {
            HideToTray();
        }
    }

    /// <summary>Packaged-app integration self-test: play the restored local track with exclusive output,
    /// log playback / Hog Mode / Now Playing / glass / Dock menu state, then quit cleanly.</summary>
    private async Task RunAutoPlaySelfTestAsync()
    {
        await Task.Delay(1600);
        if (_currentTrack == null) { DiagnosticLogger.Info("SelfTest", "no restored track"); return; }
        await StartTrackAsync(_currentTrack, 0);
        await Task.Delay(3600);
        DiagnosticLogger.Info("SelfTest",
            $"playing={_player.IsPlaying} pos={_player.Position.TotalSeconds:F2} hog={MacNative.IsExclusiveAudioActive()} " +
            $"hogDevice='{MacNative.ExclusiveAudioDeviceName()}' nowPlaying={MacNative.HasNowPlayingInfo()} " +
            $"glass={(_playerGlass != null)} dockItems={MacNative.DockMenuItemCount()} proc={Environment.ProcessPath}");
        QuitApplication();
    }


    private void SetupTrayIcon()
    {
        try
        {
            var menu = new NativeMenu();
            menu.Add(Item("显示 PureTune Mac", () => RestoreFromTray()));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(Item("播放 / 暂停", () => _ = TogglePlayPauseAsync()));
            menu.Add(Item("上一首", () => _ = PreviousTrackAsync()));
            menu.Add(Item("下一首", () => _ = NextTrackAsync()));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(Item("显示 / 隐藏桌面歌词", ToggleDesktopLyrics));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(Item("定时关闭 30 分钟", () => StartSleepTimer(30)));
            menu.Add(Item("播完当前歌曲后暂停", SetSleepAtTrackEnd));
            menu.Add(Item("取消定时关闭", CancelSleepTimer));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(Item("歌词页", () => { RestoreFromTray(); if (!_isLyricsOpen) OpenLyricsView(); }));
            menu.Add(Item("迷你播放器 (⌘⇧M)", ToggleMiniPlayer));
            menu.Add(Item("设置…", () => { RestoreFromTray(); OpenSettings(); }));
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(Item("退出 PureTune Mac", () => QuitApplication()));

            var icon = new WindowIcon(AssetLocator.Open("tray.png"));
            _trayIcon = new TrayIcon
            {
                Icon = icon,
                ToolTipText = "PureTune Mac — 轻量原生音乐播放器",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => RestoreFromTray();
            TrayIcon.SetIcons(Application.Current!, new TrayIcons { _trayIcon });
            UpdateTrayToolTip();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("MacTray", ex.Message);
        }
    }

    private static NativeMenuItem Item(string header, Action click)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => click();
        return item;
    }

    private void OnMacMediaCommand(int command)
    {
        RunOnUi(() =>
        {
            switch (command)
            {
                case 1: if (!_player.IsPlaying) _ = TogglePlayPauseAsync(); break; // play
                case 2: if (_player.IsPlaying) _ = TogglePlayPauseAsync(); break;  // pause
                case 3: _ = TogglePlayPauseAsync(); break;                        // toggle
                case 4: _ = NextTrackAsync(); break;
                case 5: _ = PreviousTrackAsync(); break;
            }
        });
    }

    private void OnMacDockMenuAction(int action)
    {
        RunOnUi(() =>
        {
            switch (action)
            {
                case 1: RestoreFromTray(); break;
                case 2: _ = TogglePlayPauseAsync(); break;
                case 3: _ = NextTrackAsync(); break;
                case 4: _ = PreviousTrackAsync(); break;
                case 5: ToggleDesktopLyrics(); break;
                case 6: RestoreFromTray(); OpenSettings(); break;
            }
        });
    }

    private void OnMacGlobalHotkey(int id)
    {
        RunOnUi(() =>
        {
            switch (id)
            {
                case 0: _ = TogglePlayPauseAsync(); break;
                case 1: _ = NextTrackAsync(); break;
                case 2: _ = PreviousTrackAsync(); break;
                case 3: AdjustVolume(0.05); break;
                case 4: AdjustVolume(-0.05); break;
            }
        });
    }

    private void OnMacAppActivated()
    {
        RunOnUi(() =>
        {
            if (!IsVisible) RestoreFromTray();
        });
    }

    private void RefreshGlobalHotkeys()
    {
        try
        {
            if (!_settings.EnableGlobalHotkeys)
            {
                MacNative.ClearHotkeys();
                return;
            }
            var combos = new List<(int Id, string Combo)>
            {
                (0, _settings.HotkeyPlayPause),
                (1, _settings.HotkeyNext),
                (2, _settings.HotkeyPrev),
                (3, _settings.HotkeyVolUp),
                (4, _settings.HotkeyVolDown)
            };
            int count = MacNative.RegisterHotkeys(combos, out var failed);
            if (_macInitialized) DiagnosticLogger.Info("Hotkeys", $"Registered {count}/{combos.Count} global hotkeys; failed=[{string.Join(",", failed)}]");
            if (count == 0 && _macInitialized)
                ShowToast("全局快捷键注册失败，可能与其他应用冲突", 2.6);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Hotkeys", ex.Message);
        }
    }

    private void UpdateTrayToolTip()
    {
        if (_trayIcon == null) return;
        string text;
        if (_currentTrack == null)
            text = "PureTune Mac — 轻量原生音乐播放器";
        else
            text = $"{(_player.IsPlaying ? "正在播放" : "已暂停")}：{_currentTrack.Name} — {_currentTrack.Artists}";
        if (_sleepTimerEndUtc is { } end)
        {
            var remain = end - DateTime.UtcNow;
            if (remain < TimeSpan.Zero) remain = TimeSpan.Zero;
            int totalSec = (int)Math.Ceiling(remain.TotalSeconds);
            text += $" · 定时关闭 {totalSec / 60:00}:{totalSec % 60:00}";
        }
        else if (_sleepAtTrackEnd)
        {
            text += " · 播完当前歌曲后暂停";
        }
        try { _trayIcon.ToolTipText = text; } catch { }
    }

    private void UpdateNowPlaying()
    {
        UpdateTrayToolTip();
        try
        {
            if (_currentTrack == null)
            {
                MacNative.UpdateNowPlaying("PureTune Mac", "轻量原生音乐播放器", string.Empty, 0, 0, false, null);
                return;
            }
            double duration = Math.Max(0, EffectiveDuration().TotalSeconds);
            double elapsed = Math.Clamp(_player.Position.TotalSeconds, 0, Math.Max(0, duration));
            string? artwork = CoverService.Shared.ExistingArtworkPath(_currentTrack.CoverUrl, 500)
                              ?? CoverService.Shared.ExistingArtworkPath(_currentTrack.CoverUrl, 300)
                              ?? CoverService.Shared.ExistingArtworkPath(_currentTrack.CoverUrl, 150);
            MacNative.UpdateNowPlaying(_currentTrack.Name, _currentTrack.Artists, _currentTrack.Album, duration, elapsed, _player.IsPlaying, artwork);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("NowPlaying", ex.Message);
        }
    }

    private void UpdateNowPlayingThrottled(double pos, double dur)
    {
        long sec = (long)pos;
        if (sec == _lastNowPlayingSecond) return;
        _lastNowPlayingSecond = sec;
        UpdateNowPlaying();
    }

    private void OnPlatformColorValuesChanged(object? sender, PlatformColorValues e)
    {
        if (!_settings.ThemeFollowSystem) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_settings.ThemeFollowSystem) return;
            string target = AppTheme.ResolveAutoTheme(_settings.ThemeAutoFamily, e.ThemeVariant == PlatformThemeVariant.Dark);
            if (string.Equals(AppTheme.Current.Key, target, StringComparison.OrdinalIgnoreCase)) return;
            AppTheme.Apply(target, AppTheme.Palette, _settings.CustomAccent);
            RebuildUi();
            _desktopLyrics?.ApplyStyleFromSettings();
            RefreshMiniPlayer();
            if (_isSettingsOpen && _settingsTab == "appearance") RenderSettingsDialog();
        });
    }

    private void DisposeMac()
    {
        try { if (PlatformSettings is { } platformSettings) platformSettings.ColorValuesChanged -= OnPlatformColorValuesChanged; } catch { }
        MacNative.MediaCommand -= OnMacMediaCommand;
        MacNative.HotkeyAction -= OnMacGlobalHotkey;
        MacNative.DockMenuAction -= OnMacDockMenuAction;
        MacNative.Activated -= OnMacAppActivated;
        MacNative.ClearHotkeys();
        try { _trayIcon?.Dispose(); } catch { }
        _trayIcon = null;
    }
}
