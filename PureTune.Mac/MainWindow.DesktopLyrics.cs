using Avalonia;
using Avalonia.Controls;
using CloudLitePlayer.Models;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    private DesktopLyricsWindow? _desktopLyrics;

    public int CurrentLyricIndex => _activeLyric;

    private void ToggleDesktopLyrics()
    {
        if (_desktopLyrics?.IsVisible == true)
        {
            PersistDesktopLyricsPosition();
            _desktopLyrics.Hide();
            ShowToast("桌面歌词已隐藏", 1.6);
        }
        else
        {
            ShowDesktopLyricsWindow();
        }
        RefreshTopBarButtons();
        UpdatePlayerBarVisuals();
        if (_isLyricsOpen) RenderImmersive();
    }

    private void ShowDesktopLyricsWindow()
    {
        if (_desktopLyrics == null)
        {
            _desktopLyrics = new DesktopLyricsWindow(this);
            _desktopLyrics.Show();
        }
        else
        {
            if (!_desktopLyrics.IsVisible) _desktopLyrics.Show();
            _desktopLyrics.ApplyStyleFromSettings();
        }
        _desktopLyrics.Activate();
        RefreshDesktopLyrics();
        RefreshTopBarButtons();
    }

    public void HideDesktopLyricsFromWindow()
    {
        if (_desktopLyrics == null) return;
        PersistDesktopLyricsPosition();
        _desktopLyrics.Hide();
        ShowToast("桌面歌词已隐藏", 1.6);
        RefreshTopBarButtons();
        if (_isLyricsOpen) RenderImmersive();
    }

    private void PersistDesktopLyricsPosition()
    {
        if (_desktopLyrics == null) return;
        _settings.DesktopLyricsLeft = _desktopLyrics.Position.X;
        _settings.DesktopLyricsTop = _desktopLyrics.Position.Y;
        SaveSettings();
    }

    public void PersistDesktopLyricsSetting()
    {
        SaveSettings();
        _desktopLyrics?.ApplyStyleFromSettings();
    }

    private void RefreshDesktopLyrics()
    {
        if (_desktopLyrics?.IsVisible == true) _desktopLyrics.UpdateContent();
    }
}
