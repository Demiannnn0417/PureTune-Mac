using System.Diagnostics;
using System.IO;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CloudLitePlayer.Services;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    private readonly MacUpdateService _updateService = new();
    private MacUpdateInfo? _latestRelease;
    private bool _updateAvailable;
    private CancellationTokenSource? _updateDownloadCts;
    private bool _updateDownloading;
    private string _updateStatus = "尚未检查更新";
    private double _updateProgressValue;
    private string _updateProgressDetail = string.Empty;
    private Button? _updateTopBtn;
    private TextBlock? _updateStatusText;
    private ProgressBar? _updateProgressBar;
    private TextBlock? _updateProgressText;
    private Button? _updateInstallBtn;

    private void ScheduleUpdateCheck()
    {
        DispatcherTimer.RunOnce(async () =>
        {
            try { await CheckForUpdatesAsync(silent: true); }
            catch (Exception ex) { DiagnosticLogger.Warn("Update", ex.Message); }
        }, TimeSpan.FromSeconds(4));
    }

    private async Task CheckForUpdatesAsync(bool silent)
    {
        if (_updateDownloading) return;
        if (!silent)
        {
            _updateStatus = "正在检查更新…";
            UpdateUpdateStatusText();
            if (_isSettingsOpen && _settingsTab == "about") RenderSettingsDialog();
        }
        try
        {
            var info = await _updateService.GetLatestReleaseAsync(MacUpdateService.CurrentArchitecture);
            var current = MacUpdateService.ParseVersion(AppSettings.CurrentAppVersion);
            if (info == null)
            {
                _latestRelease = null;
                _updateAvailable = false;
                _updateStatus = "暂未找到已发布的 macOS 版本（GitHub 仓库尚无 Release）";
            }
            else if (info.Version > current)
            {
                _latestRelease = info;
                _updateAvailable = true;
                _updateStatus = info.Asset != null
                    ? $"发现新版本 v{info.Version}（当前 v{AppSettings.CurrentAppVersion}）"
                    : $"发现新版本 v{info.Version}，但该版本没有适用于 {ArchitectureLabel()} 的安装包";
                if (silent) ShowToast($"发现新版本 v{info.Version}，可在「设置 → 关于」中下载更新", 3.4);
                DiagnosticLogger.Info("Update", $"Update available: {info.Tag} asset={info.Asset?.Name}");
            }
            else
            {
                _latestRelease = info;
                _updateAvailable = false;
                _updateStatus = $"已是最新版本（v{AppSettings.CurrentAppVersion}）";
                if (!silent) ShowToast("当前已是最新版本", 2.2);
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Update", ex.Message);
            _updateAvailable = false;
            _updateStatus = $"检查更新失败：{ex.Message}";
            if (!silent) ShowToast("检查更新失败，请检查网络后重试", 2.8);
        }
        DiagnosticLogger.Info("Update", "Check finished: " + _updateStatus);
        RefreshTopBarButtons();
        if (_isSettingsOpen && _settingsTab == "about" && !_updateDownloading) RenderSettingsDialog();
        else UpdateUpdateStatusText();
    }

    private static string ArchitectureLabel() => MacUpdateService.CurrentArchitecture == "arm64" ? "Apple Silicon (arm64)" : "Intel (x64)";

    private void UpdateUpdateStatusText()
    {
        if (_updateStatusText != null) _updateStatusText.Text = _updateStatus;
    }

    private Control BuildUpdateCard()
    {
        var t = AppTheme.Current;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 9 };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        header.Children.Add(new Border
        {
            Width = 38, Height = 38, CornerRadius = new CornerRadius(12), Background = Ui.B(AppTheme.WithAlpha(t.Accent, 0.15)),
            Child = Ui.Icon(Icons.Download, 19, Ui.B(t.Accent))
        });
        var titleCol = Ui.Col(1, Ui.Text("软件更新", 15, FontWeight.SemiBold), Ui.Muted($"当前版本 v{AppSettings.CurrentAppVersion} · macOS {MacUpdateService.CurrentArchitecture}", 11.5));
        titleCol.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(titleCol, 1);
        header.Children.Add(titleCol);
        var badge = Ui.Pill("GitHub Releases", AppTheme.WithAlpha(t.Swatch2, 0.16), t.Swatch2, 10.5, 22, 9);
        Grid.SetColumn(badge, 2);
        header.Children.Add(badge);
        stack.Children.Add(header);

        _updateStatusText = Ui.Text(_updateStatus, 12.5, FontWeight.Medium,
            Ui.B(_updateAvailable ? t.Accent : t.TextSecondary), wrap: true, maxLines: 3);
        stack.Children.Add(_updateStatusText);

        var info = _latestRelease;
        if (_updateAvailable && info != null)
        {
            stack.Children.Add(Ui.Separator(2));
            stack.Children.Add(Ui.Text($"v{info.Version} · {info.Tag}", 16, FontWeight.Bold));
            if (!string.IsNullOrWhiteSpace(info.Notes))
            {
                string notes = info.Notes.Trim();
                if (notes.Length > 700) notes = notes[..700] + "…";
                stack.Children.Add(Ui.Muted(notes, 12, wrap: true, maxLines: 7, lineHeight: 18));
            }
            if (info.Asset != null)
            {
                string sizeText = info.Asset.Size > 0 ? $" · {FormatBytes(info.Asset.Size)}" : string.Empty;
                stack.Children.Add(Ui.Muted($"{info.Asset.Name}{sizeText} · 下载完成后将校验并自动替换应用后重启", 11.5, wrap: true, maxLines: 2));
                _updateProgressBar = new ProgressBar
                {
                    Minimum = 0, Maximum = 1, Value = _updateProgressValue, Height = 6,
                    IsVisible = _updateDownloading, Foreground = Ui.B(t.Accent), Background = Ui.B(t.Track),
                    Margin = new Thickness(0, 2, 0, 0)
                };
                stack.Children.Add(_updateProgressBar);
                _updateProgressText = Ui.Text(_updateProgressDetail, 11.5, fg: Ui.B(t.TextSecondary), wrap: true, maxLines: 2);
                _updateProgressText.IsVisible = _updateDownloading && !string.IsNullOrEmpty(_updateProgressDetail);
                stack.Children.Add(_updateProgressText);
                var buttons = Ui.Row(8);
                _updateInstallBtn = Ui.LabeledButton(_updateDownloading ? "正在下载更新…" : "下载并安装更新", Icons.Download,
                    () => _ = StartUpdateDownloadAsync(), primary: true, height: 36);
                _updateInstallBtn.IsEnabled = !_updateDownloading;
                buttons.Children.Add(_updateInstallBtn);
                if (_updateDownloading)
                    buttons.Children.Add(Ui.LabeledButton("取消下载", null, CancelUpdateDownload, height: 36));
                buttons.Margin = new Thickness(0, 2, 0, 0);
                stack.Children.Add(buttons);
            }
            else
            {
                stack.Children.Add(Ui.Muted("该 Release 暂未附带适用于当前芯片架构的 .dmg 安装包，可前往发布页面手动查看。", 12, wrap: true, maxLines: 2));
                stack.Children.Add(Ui.LabeledButton("打开发布页面", Icons.Open, () => OpenExternal(info.ReleasePageUrl), height: 34));
            }
        }
        else
        {
            var buttons = Ui.Row(8);
            buttons.Children.Add(Ui.LabeledButton("检查更新", Icons.Refresh, () => _ = CheckForUpdatesAsync(silent: false), height: 34));
            if (info != null && !string.IsNullOrWhiteSpace(info.ReleasePageUrl))
                buttons.Children.Add(Ui.LabeledButton("打开发布页面", Icons.Open, () => OpenExternal(info.ReleasePageUrl), height: 34));
            stack.Children.Add(buttons);
        }

        var card = Ui.Card(stack, padding: new Thickness(16), radius: 16, bg: Ui.B(t.Surface));
        card.Margin = new Thickness(0, 0, 0, 4);
        return card;
    }

    private async Task StartUpdateDownloadAsync()
    {
        if (_updateDownloading || _latestRelease?.Asset is not { } asset) return;
        var info = _latestRelease;
        _updateDownloadCts?.Cancel();
        _updateDownloadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _updateDownloadCts = cts;
        _updateDownloading = true;
        _updateProgressValue = 0;
        _updateProgressDetail = "正在连接更新服务器…";
        _updateStatus = $"正在下载 v{info.Version} 更新包…";
        if (_isSettingsOpen && _settingsTab == "about") RenderSettingsDialog();
        else UpdateUpdateStatusText();

        string ext = asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? ".zip" : ".dmg";
        string updatesDir = Path.Combine(AppPaths.DataDirectory, "updates");
        Directory.CreateDirectory(updatesDir);
        foreach (var old in Directory.GetFiles(updatesDir, "PureTune-update-*")) { try { File.Delete(old); } catch { } }
        string downloadPath = Path.Combine(updatesDir, $"PureTune-update-{info.Tag}{ext}");

        var progress = new Progress<MacDownloadProgress>(p =>
        {
            _updateProgressValue = p.Percent;
            double receivedMb = p.BytesReceived / 1048576.0;
            double totalMb = (p.TotalBytes > 0 ? p.TotalBytes : asset.Size) / 1048576.0;
            double speedMb = p.BytesPerSecond / 1048576.0;
            _updateProgressDetail = totalMb > 0
                ? $"{p.Percent * 100:0}% · {receivedMb:0.0} / {totalMb:0.0} MB · {speedMb:0.0} MB/s"
                : $"{receivedMb:0.0} MB · {speedMb:0.0} MB/s";
            if (_updateProgressBar != null) _updateProgressBar.Value = p.Percent;
            if (_updateProgressText != null) { _updateProgressText.Text = _updateProgressDetail; _updateProgressText.IsVisible = true; }
        });

        try
        {
            await _updateService.DownloadAsync(asset, downloadPath, progress, cts.Token);
            if (cts.IsCancellationRequested) throw new OperationCanceledException(cts.Token);
            _updateDownloading = false;
            _updateStatus = "下载完成并已通过校验，正在准备安装…";
            _updateProgressDetail = "正在启动安装助手…";
            if (_isSettingsOpen && _settingsTab == "about") RenderSettingsDialog();
            await PrepareUpdateInstallAsync(downloadPath, info);
        }
        catch (OperationCanceledException)
        {
            _updateDownloading = false;
            _updateStatus = "已取消下载更新";
            _updateProgressDetail = string.Empty;
            if (_isSettingsOpen && _settingsTab == "about") RenderSettingsDialog();
            else UpdateUpdateStatusText();
            ShowToast("已取消下载更新", 1.8);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Update", "Download failed", ex);
            _updateDownloading = false;
            _updateStatus = $"更新下载失败：{ex.Message}";
            _updateProgressDetail = string.Empty;
            if (_isSettingsOpen && _settingsTab == "about") RenderSettingsDialog();
            else UpdateUpdateStatusText();
            ShowToast("更新下载失败，请检查网络后重试", 3);
        }
    }

    private void CancelUpdateDownload()
    {
        try { _updateDownloadCts?.Cancel(); } catch { }
    }

    private static string? FindCurrentAppBundle()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe)) return null;
        var dir = new DirectoryInfo(Path.GetDirectoryName(exe)!);
        while (dir != null)
        {
            if (dir.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    private async Task PrepareUpdateInstallAsync(string packagePath, MacUpdateInfo info)
    {
        string? appPath = FindCurrentAppBundle();
        if (appPath == null)
        {
            _updateStatus = "更新包已下载，但当前是从源码运行（非 PureTune for Mac.app），无法自动替换。已为你打开更新包所在目录，可手动安装。";
            ShowToast("已下载更新包，可手动安装", 3);
            OpenExternal(Path.GetDirectoryName(packagePath)!);
            if (_isSettingsOpen && _settingsTab == "about") RenderSettingsDialog();
            await Task.CompletedTask;
            return;
        }

        string parent = Path.GetDirectoryName(appPath) ?? "/Applications";
        bool writable = true;
        try
        {
            string probe = Path.Combine(parent, $".puretune-write-test-{Environment.ProcessId}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch { writable = false; }
        if (appPath.Contains("/AppTranslocation/", StringComparison.OrdinalIgnoreCase) || !writable || File.Exists(appPath))
        {
            _updateStatus = "当前应用位置不可自动替换（可能正在从 DMG 或下载目录隔离运行）。请将 PureTune for Mac.app 拖入「应用程序」后再使用一键更新，已为你打开更新包。";
            ShowToast("无法自动替换应用，已打开下载的更新包", 3.2);
            OpenExternal(packagePath);
            if (_isSettingsOpen && _settingsTab == "about") RenderSettingsDialog();
            return;
        }

        string updatesDir = Path.Combine(AppPaths.DataDirectory, "updates");
        Directory.CreateDirectory(updatesDir);
        string scriptPath = Path.Combine(updatesDir, "apply-update.sh");
        string logPath = Path.Combine(updatesDir, "apply-update.log");
        File.WriteAllText(scriptPath, UpdateHelperScript, new UTF8Encoding(false));
        if (!OperatingSystem.IsWindows())
        {
            try { File.SetUnixFileMode(scriptPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } catch { }
        }
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "/bin/sh",
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = updatesDir
            };
            psi.ArgumentList.Add(scriptPath);
            psi.ArgumentList.Add(Environment.ProcessId.ToString());
            psi.ArgumentList.Add(appPath);
            psi.ArgumentList.Add(packagePath);
            psi.ArgumentList.Add(logPath);
            Process.Start(psi);
            _updateStatus = $"即将退出并自动安装 v{info.Version}，安装完成后会自动重新打开 PureTune for Mac…";
            _updateProgressDetail = "安装助手已启动，等待应用退出后替换应用…";
            if (_isSettingsOpen && _settingsTab == "about") RenderSettingsDialog();
            DiagnosticLogger.Info("Update", $"Update helper started | pkg={packagePath} app={appPath}");
            SaveSettings(sync: true);
            DispatcherTimer.RunOnce(() => QuitApplication(), TimeSpan.FromMilliseconds(1100));
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Update", "Failed to launch update helper", ex);
            _updateStatus = $"无法启动安装助手：{ex.Message}";
            if (_isSettingsOpen && _settingsTab == "about") RenderSettingsDialog();
        }
    }

    private const string UpdateHelperScript = """
#!/bin/bash
# PureTune for Mac update helper.
# Usage: apply-update.sh <pid> <app-bundle> <dmg-or-zip> <log-file>
PID="$1"; APP="$2"; PKG="$3"; LOG="$4"
exec >>"$LOG" 2>&1
echo "=== PureTune for Mac update helper $(date) ==="
echo "pid=$PID app=$APP pkg=$PKG"
# Wait for the running app to exit (up to 25 seconds).
for i in $(seq 1 80); do
  if ! kill -0 "$PID" 2>/dev/null; then break; fi
  sleep 0.3
done
if kill -0 "$PID" 2>/dev/null; then
  echo "Old process still alive; aborting."
  exit 1
fi
MOUNT="$(mktemp -d "${TMPDIR:-/tmp}/puretune-update-mount.XXXXXX")"
STAGE="$(mktemp -d "${TMPDIR:-/tmp}/puretune-update-stage.XXXXXX")"
cleanup() {
  if [ -d "$MOUNT" ]; then hdiutil detach "$MOUNT" -quiet -force >/dev/null 2>&1 || true; fi
  rm -rf "$MOUNT" "$STAGE"
}
trap cleanup EXIT
SRC=""
case "$PKG" in
  *.dmg)
    hdiutil attach "$PKG" -nobrowse -readonly -mountpoint "$MOUNT" >/dev/null || { echo "hdiutil attach failed"; exit 1; }
    SRC="$(find "$MOUNT" -maxdepth 2 -name 'PureTune*.app' -type d | head -n 1)"
    ;;
  *.zip)
    mkdir -p "$STAGE/unzip"
    ditto -x -k "$PKG" "$STAGE/unzip" || { echo "ditto extract failed"; exit 1; }
    SRC="$(find "$STAGE/unzip" -maxdepth 3 -name 'PureTune*.app' -type d | head -n 1)"
    ;;
  *)
    echo "Unsupported package type"; exit 1 ;;
esac
if [ -z "$SRC" ] || [ ! -d "$SRC" ]; then echo "PureTune for Mac.app not found inside update package"; exit 1; fi
if ! codesign --verify --deep --strict "$SRC" >/dev/null 2>&1; then
  echo "WARNING: codesign verification failed for new app; continuing with ad-hoc build"
fi
NEW="$(dirname "$APP")/.PureTune.new.$$"
OLD="${APP}.old.$$"
rm -rf "$NEW" "$OLD"
ditto "$SRC" "$NEW" || { echo "copy new app failed"; exit 1; }
xattr -dr com.apple.quarantine "$NEW" >/dev/null 2>&1 || true
if ! mv "$APP" "$OLD" 2>/dev/null; then
  echo "cannot move old app (permission denied?)"
  rm -rf "$NEW"
  open "$PKG" >/dev/null 2>&1 || true
  exit 1
fi
if ! mv "$NEW" "$APP" 2>/dev/null; then
  echo "cannot install new app; restoring old app"
  mv "$OLD" "$APP" 2>/dev/null || true
  rm -rf "$NEW"
  exit 1
fi
rm -rf "$OLD" >/dev/null 2>&1 || true
rm -f "$PKG" >/dev/null 2>&1 || true
echo "Update installed successfully; reopening $APP"
open "$APP"
exit 0
""";
}
