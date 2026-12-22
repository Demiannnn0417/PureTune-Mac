using CloudLitePlayer.Models;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    private MiniPlayerWindow? _miniPlayer;

    public void MiniTogglePlayPause() => _ = TogglePlayPauseAsync();
    public void MiniNext() => _ = NextTrackAsync();
    public void MiniPrevious() => _ = PreviousTrackAsync();
    public void MiniSeek(TimeSpan position) => _player.Seek(position);

    public void ToggleMiniPlayer()
    {
        if (_miniPlayer?.IsVisible == true)
        {
            HideMiniPlayer();
            return;
        }
        if (_miniPlayer == null)
            _miniPlayer = new MiniPlayerWindow(this);
        _miniPlayer.Show();
        _miniPlayer.Activate();
        _miniPlayer.Refresh(force: true);
        RefreshMiniPlayer();
        ShowToast("已打开迷你播放器 · ⌘⇧M 切换", 1.8);
    }

    public void HideMiniPlayerFromWindow() => HideMiniPlayer();

    public void HideMiniPlayer(bool savePosition = true)
    {
        if (_miniPlayer == null) return;
        if (savePosition && _miniPlayer.IsVisible)
        {
            _settings.MiniPlayerLeft = _miniPlayer.Position.X;
            _settings.MiniPlayerTop = _miniPlayer.Position.Y;
            SaveSettings();
        }
        _miniPlayer.Hide();
    }

    public void RestoreMainFromMini()
    {
        HideMiniPlayer();
        RestoreFromTray();
    }

    private void RefreshMiniPlayer()
    {
        if (_miniPlayer?.IsVisible == true) _miniPlayer.Refresh();
    }

    internal void DebugShowMiniPlayer()
    {
        if (_miniPlayer?.IsVisible != true) ToggleMiniPlayer();
    }
}
