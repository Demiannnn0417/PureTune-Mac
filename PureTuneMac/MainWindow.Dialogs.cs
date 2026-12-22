using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CloudLitePlayer.Models;
using CloudLitePlayer.Services;
using PureTune.Mac.Services;
using QRCoder;

namespace PureTune.Mac;

public sealed partial class MainWindow
{
    // =====================================================================
    // Login overlay (NetEase QR / QQ QR / WeChat QR / QQ cookie)
    // =====================================================================
    private MusicSource _loginSource;
    private int _loginGeneration;
    private CancellationTokenSource? _loginCts;
    private byte[]? _loginQrBytes;
    private string? _loginKey;
    private string _loginStatus = string.Empty;
    private string _qqLoginMode = "qq";
    private TextBlock? _loginStatusText;
    private string _qqCookieInput = string.Empty;

    private void ShowLoginOverlay(MusicSource source)
    {
        _loginCts?.Cancel();
        _loginCts?.Dispose();
        _loginCts = new CancellationTokenSource();
        _loginGeneration++;
        int gen = _loginGeneration;
        _loginSource = source;
        _loginQrBytes = null;
        _loginKey = null;
        if (source == MusicSource.QQ) _qqLoginMode = "qq";
        _loginStatus = "正在生成登录二维码…";
        _isAccountDialogOpen = false; _isSettingsOpen = false; _isCreatePlaylistOpen = false;
        RenderLoginDialog();
        _ = FetchLoginQrAsync(gen);
    }

    private static byte[] GenerateQrPng(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data);
        return png.GetGraphic(12);
    }

    private async Task FetchLoginQrAsync(int gen)
    {
        var ct = _loginCts?.Token ?? CancellationToken.None;
        try
        {
            _loginQrBytes = null;
            if (_loginSource == MusicSource.Netease)
            {
                _loginStatus = "正在生成二维码…";
                UpdateLoginStatusText();
                var key = await _api.CreateQrKeyAsync(ct);
                if (gen != _loginGeneration || ct.IsCancellationRequested) return;
                if (string.IsNullOrWhiteSpace(key))
                {
                    _loginStatus = "二维码生成失败，请点击刷新重试";
                    RenderLoginDialog();
                    return;
                }
                _loginKey = key;
                _loginQrBytes = GenerateQrPng(NeteaseApiClient.GetQrLoginUrl(key));
                _loginStatus = "请使用网易云音乐 App 扫码登录";
                RenderLoginDialog();
                _ = PollNeteaseLoginAsync(gen, key, ct);
            }
            else
            {
                bool wechat = _qqLoginMode == "wx";
                _loginStatus = wechat ? "正在生成微信登录二维码…" : "正在生成 QQ 登录二维码…";
                UpdateLoginStatusText();
                var bytes = wechat ? await _qq.CreateWeChatLoginQrAsync(ct) : await _qq.CreateLoginQrAsync(ct);
                if (gen != _loginGeneration || ct.IsCancellationRequested) return;
                if (bytes == null || bytes.Length == 0)
                {
                    _loginStatus = "二维码生成失败，请点击刷新重试（也可改用 Cookie 登录）";
                    RenderLoginDialog();
                    return;
                }
                _loginQrBytes = bytes;
                _loginStatus = wechat ? "请使用手机微信扫码登录" : "请使用手机 QQ 扫码登录";
                RenderLoginDialog();
                _ = PollQqLoginAsync(gen, wechat, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Login", "Fetch QR failed", ex);
            if (gen != _loginGeneration) return;
            _loginStatus = "二维码生成失败，请检查网络后点击刷新";
            RenderLoginDialog();
        }
    }

    private void UpdateLoginStatusText()
    {
        if (_loginStatusText != null) _loginStatusText.Text = _loginStatus;
    }

    private async Task PollNeteaseLoginAsync(int gen, string key, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && gen == _loginGeneration)
            {
                await Task.Delay(2000, ct);
                if (gen != _loginGeneration) return;
                var (code, message) = await _api.CheckQrStatusAsync(key, ct);
                if (gen != _loginGeneration) return;
                switch (code)
                {
                    case 800:
                        _loginStatus = "二维码已过期，请点击「刷新二维码」";
                        UpdateLoginStatusText();
                        return;
                    case 801:
                        _loginStatus = "请使用网易云音乐 App 扫码登录";
                        break;
                    case 802:
                        _loginStatus = "已扫码，请在手机上确认登录";
                        break;
                    case 8821:
                        _loginStatus = "请在手机上完成安全验证";
                        break;
                    case 803:
                        _loginStatus = "登录成功，正在同步账号数据…";
                        UpdateLoginStatusText();
                        await OnLoginSucceededAsync(MusicSource.Netease);
                        return;
                    default:
                        _loginStatus = string.IsNullOrWhiteSpace(message) ? "等待扫码确认…" : message;
                        break;
                }
                UpdateLoginStatusText();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Login", ex.Message);
            if (gen == _loginGeneration)
            {
                _loginStatus = "登录状态查询中断，请点击刷新重试";
                UpdateLoginStatusText();
            }
        }
    }

    private async Task PollQqLoginAsync(int gen, bool wechat, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && gen == _loginGeneration)
            {
                await Task.Delay(wechat ? 300 : 1400, ct);
                QqQrState state = wechat ? await _qq.PollWeChatQrLoginAsync(ct) : await _qq.PollQrLoginAsync(ct);
                if (gen != _loginGeneration) return;
                _loginStatus = state.Message;
                switch (state.Status)
                {
                    case QqQrStatus.Success:
                        _loginStatus = "登录成功，正在同步账号数据…";
                        UpdateLoginStatusText();
                        await OnLoginSucceededAsync(MusicSource.QQ);
                        return;
                    case QqQrStatus.Expired:
                    case QqQrStatus.Failed:
                        UpdateLoginStatusText();
                        return;
                    default:
                        UpdateLoginStatusText();
                        break;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Login", ex.Message);
            if (gen == _loginGeneration)
            {
                _loginStatus = "登录状态查询中断，请点击刷新重试";
                UpdateLoginStatusText();
            }
        }
    }

    private async Task OnLoginSucceededAsync(MusicSource source)
    {
        try
        {
            if (source == MusicSource.QQ)
            {
                await _qq.LoadProfileAsync();
            }
            else
            {
                await _api.RefreshUserProfileAsync();
            }
            _loginCts?.Cancel();
            CloseDialog();
            UpdateGreeting();
            ShowToast("登录成功，正在同步你的歌单与推荐");
            _libraryLoadedForSource = false;
            _playlistCache.Clear();
            await LoadSourceDataAsync(_activeSource, initial: false);
            if (_activeViewKey == "discover") RenderDiscover();
            UpdatePlayerBarVisuals();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Login", "Post-login sync failed", ex);
            ShowToast("登录成功，但同步数据时出现问题，请稍后重试");
        }
    }

    private void SwitchQqLoginMode(string mode)
    {
        if (_qqLoginMode == mode) return;
        _qqLoginMode = mode;
        if (mode == "cookie")
        {
            _loginCts?.Cancel();
            _loginGeneration++;
            _loginStatus = "粘贴包含 qm_keyst / qqmusic_key 的 Cookie 即可登录";
            RenderLoginDialog();
            return;
        }
        _loginCts?.Cancel();
        _loginCts?.Dispose();
        _loginCts = new CancellationTokenSource();
        _loginGeneration++;
        int gen = _loginGeneration;
        _loginQrBytes = null;
        _loginStatus = "正在生成登录二维码…";
        RenderLoginDialog();
        _ = FetchLoginQrAsync(gen);
    }

    private void SaveQqCookieFromInput(string raw)
    {
        _qqCookieInput = raw;
        if (string.IsNullOrWhiteSpace(raw)) { _loginStatus = "请先粘贴 Cookie"; UpdateLoginStatusText(); return; }
        bool ok = _qq.SaveCookieString(raw.Trim());
        if (!ok)
        {
            _loginStatus = "Cookie 无效：需要包含 qm_keyst 或 qqmusic_key 等音乐站票据";
            UpdateLoginStatusText();
            return;
        }
        _loginStatus = "Cookie 已保存，正在同步账号…";
        UpdateLoginStatusText();
        _ = OnLoginSucceededAsync(MusicSource.QQ);
    }

    private static Color OpaqueColor(Color c) => Color.FromRgb(c.R, c.G, c.B);

    private static Color DialogSurface(ThemePalette t) =>
        t.IsDark ? OpaqueColor(AppTheme.Mix(t.Card, AppTheme.C("#20212B"), 0.82)) : OpaqueColor(AppTheme.Mix(t.Card, Colors.White, 0.80));

    private void RenderLoginDialog()
    {
        var t = AppTheme.Current;
        bool isQq = _loginSource == MusicSource.QQ;
        var card = new Border
        {
            Width = 430,
            Background = Ui.B(OpaqueColor(AppTheme.Mix(DialogSurface(t), isQq ? t.Swatch2 : t.Accent, 0.035))),
            BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(26), Padding = new Thickness(26, 22),
            BoxShadow = Ui.Shadow(t.IsDark ? (byte)110 : (byte)48, 44, 18)
        };
        var root = new StackPanel { Orientation = Orientation.Vertical, Spacing = 12 };

        // Header
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var brand = Ui.Row(10);
        brand.Children.Add(new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(12),
            Background = Ui.B(isQq ? t.Swatch2 : t.Accent), Child = Ui.Icon(Icons.Person, 19, Ui.B(t.OnAccent))
        });
        brand.Children.Add(Ui.Col(1, Ui.Text(isQq ? "登录 QQ 音乐" : "登录网易云音乐", 18, FontWeight.Bold),
            Ui.Muted(isQq ? "扫码或粘贴 Cookie，同步歌单与会员音质" : "使用网易云音乐 App 扫码，同步歌单与每日推荐", 11.5)));
        header.Children.Add(brand);
        var close = Ui.IconButton(Icons.Close, "关闭", CloseDialog, 32, 17, t.TextSecondary, t.Hover, 10);
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        root.Children.Add(header);

        if (isQq)
        {
            // Mode tabs
            var seg = new Border { Background = Ui.B(t.Surface), CornerRadius = new CornerRadius(12), Padding = new Thickness(3), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1) };
            var tabs = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
            var modes = new[] { ("qq", "QQ 扫码"), ("wx", "微信扫码"), ("cookie", "Cookie") };
            for (int i = 0; i < modes.Length; i++)
            {
                bool active = _qqLoginMode == modes[i].Item1;
                var mode = modes[i].Item1;
                var tab = Ui.Btn(Ui.Text(modes[i].Item2, 12.5, FontWeight.SemiBold, Ui.B(active ? t.OnAccent : t.TextSecondary)),
                    () => SwitchQqLoginMode(mode), "chip", bg: active ? Ui.B(t.Swatch2) : Brushes.Transparent,
                    radius: 9, height: 30, padding: new Thickness(0));
                Grid.SetColumn(tab, i);
                tabs.Children.Add(tab);
            }
            seg.Child = tabs;
            root.Children.Add(seg);
        }

        if (isQq && _qqLoginMode == "cookie")
        {
            var box = BuildInputBox("qm_keyst=...; qqmusic_key=...; uin=...", _qqCookieInput, 360, 86, multiline: true);
            box.TextChanged += (_, _) => _qqCookieInput = box.Text ?? string.Empty;
            root.Children.Add(new Border { Child = box, Margin = new Thickness(0, 4, 0, 0) });
            root.Children.Add(Ui.Muted("在浏览器登录 y.qq.com 后，从开发者工具复制 music.qq.com 或 y.qq.com 的 Cookie 请求头粘贴到这里。Cookie 只保存在本机应用数据目录。", 11.5, wrap: true, maxLines: 3));
            _loginStatusText = null;
            var save = Ui.LabeledButton("保存 Cookie 并登录", Icons.Check, () => SaveQqCookieFromInput(box.Text ?? string.Empty), primary: true, height: 40);
            save.HorizontalAlignment = HorizontalAlignment.Stretch;
            root.Children.Add(save);
            if (!string.IsNullOrEmpty(_loginStatus) && !_loginStatus.StartsWith("粘贴", StringComparison.Ordinal))
                root.Children.Add(Ui.Text(_loginStatus, 12, FontWeight.Medium, Ui.B(t.Accent), wrap: true, maxLines: 2, align: TextAlignment.Center));
        }
        else
        {
            // QR image
            var qrBorder = new Border
            {
                Width = 224, Height = 224, CornerRadius = new CornerRadius(18), Background = Brushes.White,
                BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center, ClipToBounds = true, Margin = new Thickness(0, 4, 0, 0)
            };
            if (_loginQrBytes != null)
            {
                try
                {
                    using var ms = new MemoryStream(_loginQrBytes);
                    qrBorder.Child = new Image { Source = new Bitmap(ms), Stretch = Stretch.Uniform, Margin = new Thickness(14) };
                }
                catch { qrBorder.Child = Ui.Icon(Icons.Person, 64, Ui.B(t.TextMuted)); }
            }
            else
            {
                qrBorder.Child = new StackPanel
                {
                    Orientation = Orientation.Vertical, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new ProgressBar { IsIndeterminate = true, Width = 100, Height = 4, Foreground = Ui.B(isQq ? t.Swatch2 : t.Accent) },
                        Ui.Text("正在生成二维码…", 12, fg: Ui.B(t.TextSecondary))
                    }
                };
            }
            root.Children.Add(qrBorder);

            _loginStatusText = Ui.Text(_loginStatus, 12.5, FontWeight.Medium, Ui.B(t.TextPrimary), wrap: true, maxLines: 2, align: TextAlignment.Center);
            root.Children.Add(_loginStatusText);

            var hint = _loginSource == MusicSource.Netease
                ? "打开网易云音乐 App → 左上角菜单 → 扫一扫。二维码约 2 分钟有效。"
                : (_qqLoginMode == "wx" ? "打开手机微信 → 扫一扫，确认后自动同步 QQ 音乐登录态。" : "打开手机 QQ → 扫一扫，确认后自动同步 QQ 音乐登录态。");
            root.Children.Add(Ui.Muted(hint, 11.5, wrap: true, maxLines: 2));

            var actions = Ui.Row(10,
                Ui.LabeledButton("刷新二维码", Icons.Refresh, RefreshLoginQr, height: 38),
                Ui.LabeledButton("取消", null, CloseDialog, height: 38));
            actions.HorizontalAlignment = HorizontalAlignment.Center;
            root.Children.Add(actions);
        }

        card.Child = root;
        ShowDialogCard(card);
    }

    private void RefreshLoginQr()
    {
        _loginCts?.Cancel();
        _loginCts?.Dispose();
        _loginCts = new CancellationTokenSource();
        _loginGeneration++;
        _loginQrBytes = null;
        _loginKey = null;
        _loginStatus = "正在生成登录二维码…";
        RenderLoginDialog();
        _ = FetchLoginQrAsync(_loginGeneration);
    }

    private TextBox BuildInputBox(string watermark, string text, double width, double height = 38, bool multiline = false)
    {
        var t = AppTheme.Current;
        return new TextBox
        {
            Watermark = watermark, Text = text, Width = width, Height = height, MinHeight = height,
            Background = Ui.B(t.InputBg), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            Foreground = Ui.B(t.TextPrimary), CaretBrush = Ui.B(t.Accent), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 9), FontSize = 13,
            AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center
        };
    }

    // =====================================================================
    // Account dialog / logout
    // =====================================================================
    private void RenderAccountDialog()
    {
        _isAccountDialogOpen = true;
        var t = AppTheme.Current;
        bool isQq = _activeSource == MusicSource.QQ;
        string name = isQq ? (string.IsNullOrWhiteSpace(_qq.Nickname) ? "QQ 音乐用户" : _qq.Nickname)
            : (string.IsNullOrWhiteSpace(_api.CurrentUser.Nickname) ? "网易云用户" : _api.CurrentUser.Nickname);
        string avatar = isQq ? _qq.AvatarUrl : _api.CurrentUser.AvatarUrl;
        string vip = isQq
            ? (string.IsNullOrWhiteSpace(_qq.VipLabel) ? "已登录" : _qq.VipLabel)
            : (_api.CurrentUser.VipType > 0 ? $"黑胶会员 · VIP{_api.CurrentUser.VipType}" : "已登录");
        var card = new Border
        {
            Width = 372, Background = Ui.B(DialogSurface(t)), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(24), Padding = new Thickness(24, 22),
            BoxShadow = Ui.Shadow(t.IsDark ? (byte)110 : (byte)46, 40, 16)
        };
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 10 };
        stack.Children.Add(Ui.Text(isQq ? "QQ 音乐账号" : "网易云音乐账号", 12.5, FontWeight.SemiBold, Ui.B(t.TextSecondary)));
        var av = Ui.Cover(avatar, 76, 38, Icons.Person);
        av.HorizontalAlignment = HorizontalAlignment.Center;
        av.Margin = new Thickness(0, 6, 0, 4);
        stack.Children.Add(av);
        var nameText = Ui.Text(name, 20, FontWeight.Bold, align: TextAlignment.Center);
        nameText.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(nameText);
        var badge = Ui.Pill(vip, isQq ? AppTheme.WithAlpha(t.Swatch2, 0.18) : AppTheme.WithAlpha(t.Accent, 0.16), isQq ? t.Swatch2 : t.Accent, 11.5, 24, 11);
        badge.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(badge);
        stack.Children.Add(Ui.Muted("歌单、收藏与播放记录已同步到本机。", 12, wrap: true, maxLines: 2));
        var actions = Ui.Row(10,
            Ui.LabeledButton("退出登录", Icons.Logout, () => _ = LogoutAsync(), height: 38),
            Ui.LabeledButton("关闭", null, CloseDialog, primary: true, height: 38));
        actions.HorizontalAlignment = HorizontalAlignment.Center;
        actions.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(actions);
        card.Child = stack;
        ShowDialogCard(card);
    }

    private async Task LogoutAsync()
    {
        var source = _activeSource;
        if (source == MusicSource.QQ)
        {
            _qq.ClearCookie();
            _qqLikedIds.Clear();
        }
        else
        {
            _api.Logout();
        }
        RemoveLikedKeys(k => k.StartsWith(source == MusicSource.QQ ? "QQ:" : "NE:", StringComparison.Ordinal));
        _playlistCache.Clear();
        _createdPlaylists.Clear();
        _favPlaylists.Clear();
        _favAlbums.Clear();
        _libraryLoadedForSource = false;
        CloseDialog();
        RefreshSidebar();
        UpdateGreeting();
        ShowToast("已退出登录");
        if (_activeViewKey == "discover") RenderDiscover();
        await LoadSourceDataAsync(_activeSource, initial: false);
    }

    // =====================================================================
    // Create playlist dialog
    // =====================================================================
    private void OpenCreatePlaylistDialog()
    {
        if (!IsLoggedIn(_activeSource))
        {
            ShowToast("请先登录账号后再创建歌单");
            ShowLoginOverlay(_activeSource);
            return;
        }
        _isCreatePlaylistOpen = true;
        RenderCreatePlaylistDialog();
    }

    private TextBox? _createPlaylistNameBox;

    private void RenderCreatePlaylistDialog()
    {
        var t = AppTheme.Current;
        var card = new Border
        {
            Width = 390, Background = Ui.B(DialogSurface(t)), BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(24), Padding = new Thickness(24, 22),
            BoxShadow = Ui.Shadow(t.IsDark ? (byte)110 : (byte)46, 40, 16)
        };
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 12 };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(Ui.Text(_activeSource == MusicSource.QQ ? "新建 QQ 音乐歌单" : "新建网易云音乐歌单", 18, FontWeight.Bold));
        var close = Ui.IconButton(Icons.Close, "关闭", CloseDialog, 30, 16, t.TextSecondary, t.Hover, 9);
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        stack.Children.Add(header);
        _createPlaylistNameBox = BuildInputBox("歌单名称（例如：深夜循环）", string.Empty, 342, 40);
        stack.Children.Add(_createPlaylistNameBox);
        stack.Children.Add(Ui.Muted("新歌单会显示在侧边栏「创建的歌单」中，可稍后从歌曲菜单添加歌曲。", 11.5, wrap: true, maxLines: 2));
        var actions = Ui.Row(10,
            Ui.LabeledButton("取消", null, CloseDialog, height: 38),
            Ui.LabeledButton("创建歌单", Icons.Add, () => _ = CreatePlaylistAsync(_createPlaylistNameBox?.Text ?? string.Empty), primary: true, height: 38));
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        stack.Children.Add(actions);
        card.Child = stack;
        _createPlaylistNameBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; _ = CreatePlaylistAsync(_createPlaylistNameBox?.Text ?? string.Empty); }
        };
        ShowDialogCard(card);
    }

    private bool _creatingPlaylist;
    private async Task CreatePlaylistAsync(string rawName)
    {
        if (_creatingPlaylist) return;
        string name = (rawName ?? string.Empty).Trim();
        if (name.Length == 0) { ShowToast("请输入歌单名称"); return; }
        if (_createdPlaylists.Any(p => p.IsMine && p.Name == name)) { ShowToast("已有同名歌单"); return; }
        _creatingPlaylist = true;
        try
        {
            long id = _activeSource == MusicSource.QQ ? await _qq.CreatePlaylistAsync(name) : await _api.CreatePlaylistAsync(name);
            if (id <= 0)
            {
                ShowToast("歌单创建失败或平台未确认，请稍后刷新核对");
                return;
            }
            CloseDialog();
            ShowToast($"已创建歌单「{name}」");
            _playlistCache.Clear();
            _libraryLoadedForSource = false;
            await LoadSourceDataAsync(_activeSource, initial: false);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Playlist", "Create playlist failed", ex);
            ShowToast("歌单创建失败，请稍后重试");
        }
        finally { _creatingPlaylist = false; }
    }

    // =====================================================================
    // Settings dialog
    // =====================================================================
    private void OpenSettings(string tab = "appearance")
    {
        HideSearchSuggest();
        _isSettingsOpen = true;
        _isAccountDialogOpen = false;
        _isCreatePlaylistOpen = false;
        _settingsTab = tab;
        RenderSettingsDialog();
    }

    private void RenderSettingsDialog()
    {
        _isSettingsOpen = true;
        var t = AppTheme.Current;
        var card = new Border
        {
            Width = 900, Height = 660, Background = Ui.B(DialogSurface(t)),
            BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(26), ClipToBounds = true,
            BoxShadow = Ui.Shadow(t.IsDark ? (byte)130 : (byte)58, 52, 22)
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("198,*") };

        // Left tab column
        var tabsDef = new (string Key, string Label, string Icon)[]
        {
            ("appearance", "外观", Icons.Palette),
            ("playback", "播放", Icons.Speaker),
            ("lyrics", "歌词", Icons.Lyrics),
            ("desktop", "桌面歌词", Icons.Desktop),
            ("hotkeys", "快捷键", Icons.Keyboard),
            ("about", "关于", Icons.Info),
        };
        var left = new Border
        {
            Background = AppTheme.Brush(t.Surface, 0.7),
            BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(0, 0, 1, 0),
            Child = new StackPanel
            {
                Orientation = Orientation.Vertical, Spacing = 3, Margin = new Thickness(14, 46, 14, 16),
                Children =
                {
                    BuildSettingsTabs(tabsDef),
                    new Border
                    {
                        Margin = new Thickness(6, 16, 6, 0),
                        Child = Ui.Col(2,
                            Ui.Text("PureTune Mac", 14, FontWeight.Bold, Ui.B(t.TextPrimary)),
                            Ui.Muted("macOS 适配版 v" + AppSettings.CurrentAppVersion, 11))
                    }
                }
            }
        };
        grid.Children.Add(left);

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(26, 42, 26, 20) };
        var title = tabsDef.First(x => x.Key == _settingsTab);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 10) };
        header.Children.Add(Ui.Text(title.Label, 20, FontWeight.Bold));
        var close = Ui.IconButton(Icons.Close, "关闭设置", CloseDialog, 34, 18, t.TextSecondary, t.Hover, 10);
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        right.Children.Add(header);

        Control content = _settingsTab switch
        {
            "playback" => BuildPlaybackSettings(),
            "lyrics" => BuildLyricsSettings(),
            "desktop" => BuildDesktopSettings(),
            "hotkeys" => BuildHotkeySettings(),
            "about" => BuildAboutSettings(),
            _ => BuildAppearanceSettings()
        };
        var scroll = new ScrollViewer
        {
            Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 10, 26)
        };
        Grid.SetRow(scroll, 1);
        right.Children.Add(scroll);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        card.Child = grid;
        ShowDialogCard(card);
    }

    private Control BuildSettingsTabs((string Key, string Label, string Icon)[] tabs)
    {
        var t = AppTheme.Current;
        var panel = new StackPanel { Orientation = Orientation.Vertical, Spacing = 3 };
        foreach (var tab in tabs)
        {
            bool active = _settingsTab == tab.Key;
            var key = tab.Key;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10, Height = 24 };
            row.Children.Add(Ui.Icon(tab.Icon, 18, Ui.B(active ? t.Accent : t.TextSecondary)));
            var txt = Ui.Text(tab.Label, 13.5, active ? FontWeight.SemiBold : FontWeight.Medium, Ui.B(active ? t.Accent : t.TextPrimary));
            Grid.SetColumn(txt, 1);
            row.Children.Add(txt);
            var btn = Ui.Btn(row, () => { _settingsTab = key; RenderSettingsDialog(); }, "nav",
                bg: active ? Ui.B(t.AccentSoft) : Brushes.Transparent, radius: 11, padding: new Thickness(12, 0),
                height: 40, width: 168);
            btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            panel.Children.Add(btn);
        }
        return panel;
    }

    private TextBlock SettingsSection(string text)
    {
        var tb = Ui.Text(text, 12.5, FontWeight.SemiBold, Ui.B(AppTheme.Current.TextSecondary));
        tb.Margin = new Thickness(0, 14, 0, 4);
        return tb;
    }

    private Button ChoiceChip(string label, bool active, Action click, double height = 30)
    {
        var t = AppTheme.Current;
        var btn = Ui.Btn(Ui.Text(label, 12.5, FontWeight.SemiBold, Ui.B(active ? t.OnAccent : t.TextPrimary)), click, "chip",
            bg: active ? Ui.B(t.Accent) : Ui.B(t.Surface), radius: height / 2, padding: new Thickness(14, 0), height: height);
        btn.BorderBrush = active ? Brushes.Transparent : Ui.B(t.Border);
        btn.BorderThickness = new Thickness(1);
        return btn;
    }

    private WrapPanel ChipsWrap(params Control[] children)
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) { c.Margin = new Thickness(0, 0, 8, 8); wrap.Children.Add(c); }
        return wrap;
    }

    private Control BuildAppearanceSettings()
    {
        var t = AppTheme.Current;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
        stack.Children.Add(Ui.Muted("以 Apple Music 的纯白 / 深空层次与 Spotify 的黑绿声场为参考重新调校配色；支持浅色与深色外观并即时切换。", 12.5, wrap: true, maxLines: 2));
        stack.Children.Add(SettingsSection("外观模式"));
        stack.Children.Add(Ui.SettingRow("跟随系统深浅色",
            $"当前 macOS 外观：{(CurrentSystemIsDark() ? "深色" : "浅色")}。开启后自动在配对浅色 / 深色主题之间切换。",
            Ui.ToggleSwitch(_settings.ThemeFollowSystem, v =>
            {
                _settings.ThemeFollowSystem = v;
                SaveSettings();
                ApplyThemeFromSettings();
            })));
        if (_settings.ThemeFollowSystem)
        {
            string family = AppTheme.NormalizeAutoFamily(_settings.ThemeAutoFamily);
            stack.Children.Add(Ui.SettingRow("自动主题风格", "选择跟随系统时使用的主题家族：Apple Music 或 Spotify。",
                Ui.Row(8,
                    ChoiceChip("Apple Music", family == "AppleMusic", () =>
                    {
                        _settings.ThemeAutoFamily = "AppleMusic";
                        SaveSettings();
                        ApplyThemeFromSettings();
                    }),
                    ChoiceChip("Spotify", family == "Spotify", () =>
                    {
                        _settings.ThemeAutoFamily = "Spotify";
                        SaveSettings();
                        ApplyThemeFromSettings();
                    }))));
        }
        stack.Children.Add(SettingsSection("主题配色"));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 12, RowSpacing = 12 };
        for (int i = 0; i < AppTheme.Order.Count; i++)
        {
            string key = AppTheme.Order[i];
            ThemePalette p = AppTheme.Preview(key);
            string normalizedPreset = AppTheme.NormalizeKey(_settings.ThemePreset);
            bool active = _settings.ThemeFollowSystem
                ? string.Equals(AppTheme.Current.Key, p.Key, StringComparison.OrdinalIgnoreCase)
                : string.Equals(normalizedPreset, key, StringComparison.OrdinalIgnoreCase) ||
                  (key == "Dynamic" && AppTheme.Current.Key == "Dynamic");
            var preview = new Border
            {
                Height = 66, CornerRadius = new CornerRadius(12),
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(p.Bg1, 0), new GradientStop(p.Bg2, 0.55), new GradientStop(p.Accent, 1) }
                },
                Child = new Border
                {
                    Width = 52, Height = 28, CornerRadius = new CornerRadius(8), Background = Ui.B(p.Card),
                    BorderBrush = Ui.B(p.Border), BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8),
                    Child = new Border { Width = 18, Height = 5, CornerRadius = new CornerRadius(3), Background = Ui.B(p.Accent), Margin = new Thickness(5, 0), HorizontalAlignment = HorizontalAlignment.Left }
                }
            };
            var text = Ui.Col(1, Ui.Text(p.Name, 13.5, FontWeight.SemiBold, Ui.B(active ? t.Accent : t.TextPrimary)), Ui.Text(p.Tagline, 11, fg: Ui.B(t.TextMuted)));
            var body = Ui.Col(7, preview, text);
            var holder = new Border
            {
                CornerRadius = new CornerRadius(16), Padding = new Thickness(8), Cursor = new Cursor(StandardCursorType.Hand),
                Background = active ? Ui.B(t.AccentSoft) : Ui.B(t.Surface),
                BorderBrush = active ? Ui.B(t.Accent) : Ui.B(t.Border), BorderThickness = new Thickness(active ? 1.6 : 1),
                Child = body
            };
            holder.PointerPressed += (_, _) =>
            {
                _settings.ThemeFollowSystem = false;
                _settings.ThemePreset = key;
                SaveSettings();
                ApplyThemeFromSettings();
            };
            Grid.SetColumn(holder, i % 3);
            Grid.SetRow(holder, i / 3);
            grid.Children.Add(holder);
        }
        stack.Children.Add(grid);

        stack.Children.Add(SettingsSection("强调色"));
        stack.Children.Add(Ui.Muted("选择自定义强调色会覆盖当前主题的默认强调色（按钮、选中态、滑杆与图标同步变化）；选择「主题默认」恢复各主题自带配色。", 12, wrap: true, maxLines: 2));
        var accentChips = new List<Control>();
        void AddAccentChip(string? hex, string label)
        {
            string current = (_settings.CustomAccent ?? string.Empty).Trim();
            bool active = string.IsNullOrEmpty(hex) ? current.Length == 0 : string.Equals(current, hex, StringComparison.OrdinalIgnoreCase);
            Color swatch = string.IsNullOrEmpty(hex) ? t.Accent : AppTheme.C(hex);
            var swatchDot = new Border
            {
                Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Ui.B(swatch),
                BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center
            };
            var chipContent = Ui.Row(6, swatchDot, Ui.Text(label, 12, FontWeight.SemiBold, Ui.B(t.TextPrimary)));
            var chip = Ui.Btn(chipContent, () =>
            {
                _settings.CustomAccent = hex ?? string.Empty;
                SaveSettings();
                ApplyThemeFromSettings();
            }, "chip", bg: active ? Ui.B(t.AccentSoft) : Ui.B(t.Surface), radius: 14, padding: new Thickness(10, 0), height: 28);
            chip.BorderBrush = Ui.B(active ? t.Accent : t.Border);
            chip.BorderThickness = new Thickness(active ? 1.6 : 1);
            accentChips.Add(chip);
        }
        AddAccentChip(null, "主题默认");
        AddAccentChip("#FA2D48", "苹果红");
        AddAccentChip("#FF7A45", "珊瑚橙");
        AddAccentChip("#F5A623", "琥珀黄");
        AddAccentChip("#2FD178", "薄荷绿");
        AddAccentChip("#36BFFA", "天青蓝");
        AddAccentChip("#5E5CE6", "靛蓝");
        AddAccentChip("#AF52DE", "紫罗兰");
        AddAccentChip("#FF4F9A", "玫红");
        stack.Children.Add(ChipsWrap(accentChips.ToArray()));

        stack.Children.Add(SettingsSection("液态毛玻璃"));
        var glassNow = NormalizeGlassIntensity(_settings.GlassIntensity);
        stack.Children.Add(Ui.Muted("「强」档对底部悬浮播放栏实施实时封面/内容取景折射：边缘透镜放大、多抽头磨砂、液态波纹、色散描边与玻璃高光（由 Skia 图像滤镜分层渲染）。", 12, wrap: true, maxLines: 3));
        stack.Children.Add(ChipsWrap(
            ChoiceChip("关", glassNow == "Off", () => SetGlassIntensity("Off")),
            ChoiceChip("标准", glassNow == "Standard", () => SetGlassIntensity("Standard")),
            ChoiceChip("强", glassNow == "High", () => SetGlassIntensity("High"))));
        stack.Children.Add(Ui.SettingRow("毛玻璃不透明度", "调整玻璃底层色调遮罩的不透明度（0.2 – 1.0）；「强」档会透出更多实时取景折射。", Ui.ModernSlider(0.2, 1.0, Math.Clamp(_settings.GlassOpacity, 0.2, 1.0), v =>
        {
            _settings.GlassOpacity = Math.Round(v, 2);
            _settings.GlassQualityUserCustomized = true;
            SaveSettings();
            ApplyGlassOpacityLive();
        }, 180)));
        stack.Children.Add(SettingsSection("主页与背景"));
        stack.Children.Add(Ui.SettingRow("封面氛围透出主页", "将当前播放歌曲封面的主色柔和透出到主页与玻璃面板背景。", Ui.ToggleSwitch(_settings.CoverAmbientOnHome, v =>
        {
            _settings.CoverAmbientOnHome = v;
            SaveSettings();
            RefreshAmbientLayer();
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("背景流光动效", "保留背景氛围光斑与渐变层次，关闭后以更安静的静态背景显示。", Ui.ToggleSwitch(_settings.EnableAmbientMotion, v =>
        {
            _settings.EnableAmbientMotion = v;
            SaveSettings();
            RefreshAmbientLayer();
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("折叠侧边栏", "仅显示图标导航，为歌单与歌词留出更多空间。", Ui.ToggleSwitch(_isSidebarCollapsed, v =>
        {
            _isSidebarCollapsed = v;
            _settings.IsSidebarCollapsed = v;
            SaveSettings();
            RefreshSidebar();
        })));
        return stack;
    }

    private void SetGlassIntensity(string intensity)
    {
        _settings.GlassIntensity = intensity;
        _settings.GlassQualityUserCustomized = true;
        SaveSettings();
        RebuildUi();
    }

    private Control BuildPlaybackSettings()
    {
        var t = AppTheme.Current;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
        stack.Children.Add(SettingsSection("在线播放音质"));
        stack.Children.Add(Ui.Muted("实际音质以账号会员权益为准，无权限时服务端会自动降级并显示真实音质。", 12, wrap: true, maxLines: 2));
        stack.Children.Add(Ui.Text("网易云音乐音质", 13, FontWeight.SemiBold, Ui.B(t.TextPrimary)));
        var neChips = new List<Control>();
        foreach (var q in new[]
        {
            AudioQuality.Standard, AudioQuality.Higher, AudioQuality.ExHigh, AudioQuality.Lossless,
            AudioQuality.HiRes, AudioQuality.Spatial, AudioQuality.Dolby, AudioQuality.Sky, AudioQuality.Master
        })
        {
            var quality = q;
            neChips.Add(ChoiceChip(quality.ToDisplayName(MusicSource.Netease), _settings.Quality == quality, () =>
            {
                _settings.Quality = quality;
                if (_activeSource == MusicSource.Netease) { _player.Quality = quality; _currentActualQuality = quality; UpdatePlayerBarVisuals(); }
                SaveSettings();
                RenderSettingsDialog();
            }));
        }
        stack.Children.Add(ChipsWrap(neChips.ToArray()));

        stack.Children.Add(SettingsSection("QQ 音乐音质"));
        var qqChips = new List<Control>();
        foreach (var q in new[]
        {
            AudioQuality.Standard, AudioQuality.Higher, AudioQuality.ExHigh, AudioQuality.Lossless,
            AudioQuality.HiRes, AudioQuality.Spatial, AudioQuality.Master
        })
        {
            var quality = q;
            qqChips.Add(ChoiceChip(quality.ToDisplayName(MusicSource.QQ), _settings.QQQuality == quality, () =>
            {
                _settings.QQQuality = quality;
                if (_activeSource == MusicSource.QQ) { _player.Quality = quality; _currentActualQuality = quality; UpdatePlayerBarVisuals(); }
                SaveSettings();
                RenderSettingsDialog();
            }));
        }
        stack.Children.Add(ChipsWrap(qqChips.ToArray()));

        stack.Children.Add(SettingsSection("暂停柔和淡出"));
        stack.Children.Add(ChipsWrap(
            ChoiceChip("关闭", _settings.PauseFadeMs <= 0, () => SetPauseFade(0)),
            ChoiceChip("0.4 秒", _settings.PauseFadeMs == 400, () => SetPauseFade(400)),
            ChoiceChip("0.65 秒", _settings.PauseFadeMs == 650, () => SetPauseFade(650)),
            ChoiceChip("1.0 秒", _settings.PauseFadeMs == 1000, () => SetPauseFade(1000))));

        stack.Children.Add(SettingsSection("均衡器（7 段）"));
        stack.Children.Add(Ui.Muted("基于 BASS DX8 ParamEQ 的 7 段图形均衡器，实时作用于输出混音链；拖动任意滑块会自动切换为「自定义」。", 12, wrap: true, maxLines: 2));
        var eqGains = EqualizerPresets.GetGains(_settings.EqualizerPreset, _settings.EqualizerGains);
        string eqPreset = _settings.EqualizerPreset ?? "Off";
        var eqChips = new List<Control>();
        foreach (var preset in EqualizerPresets.All)
        {
            var pKey = preset.Key;
            eqChips.Add(ChoiceChip(preset.Name, string.Equals(eqPreset, pKey, StringComparison.OrdinalIgnoreCase), () =>
            {
                var gains = EqualizerPresets.GetGains(pKey, _settings.EqualizerGains);
                _settings.EqualizerPreset = pKey;
                _settings.EqualizerGains = gains.Select(g => (double)g).ToArray();
                _player.SetEqualizer(gains);
                SaveSettings();
                ShowToast(pKey == "Off" ? "已关闭均衡器" : $"均衡器：{EqualizerPresets.DisplayName(pKey)}", 1.4);
                RenderSettingsDialog();
            }));
        }
        stack.Children.Add(ChipsWrap(eqChips.ToArray()));
        var eqBands = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2, Margin = new Thickness(0, 2, 0, 4) };
        for (int band = 0; band < EqualizerPresets.BandCount; band++)
        {
            int idx = band;
            var bandLabel = Ui.Text(EqualizerPresets.BandLabels[idx], 12, FontWeight.Medium, Ui.B(t.TextSecondary));
            bandLabel.Width = 54;
            var gainLabel = Ui.Text(FormatEqGain(eqGains[idx]), 12, FontWeight.SemiBold, Ui.B(t.Accent));
            gainLabel.Width = 54;
            gainLabel.TextAlignment = TextAlignment.Right;
            var slider = Ui.ModernSlider(EqualizerPresets.MinGain, EqualizerPresets.MaxGain, eqGains[idx], v =>
            {
                var next = EqualizerPresets.GetGains(_settings.EqualizerPreset, _settings.EqualizerGains);
                next[idx] = (float)Math.Round(v * 2) / 2f;
                _settings.EqualizerPreset = "Custom";
                _settings.EqualizerGains = next.Select(g => (double)g).ToArray();
                _player.SetEqualizer(next);
                gainLabel.Text = FormatEqGain(next[idx]);
                SaveSettings();
            }, 260);
            slider.PointerReleased += (_, _) =>
            {
                if (string.Equals(_settings.EqualizerPreset, "Custom", StringComparison.OrdinalIgnoreCase))
                    RenderSettingsDialog();
            };
            var row = Ui.Row(10, bandLabel, slider, gainLabel);
            row.Margin = new Thickness(0, 0, 0, 2);
            eqBands.Children.Add(row);
        }
        stack.Children.Add(eqBands);

        stack.Children.Add(SettingsSection("音频输出设备"));
        var deviceWrap = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };
        List<AudioOutputDevice> devices;
        try { devices = _player.GetOutputDevices(); }
        catch { devices = new List<AudioOutputDevice> { new(-1, "系统默认输出设备", true, true) }; }
        var deviceChips = new List<Control>();
        foreach (var dev in devices)
        {
            var device = dev;
            deviceChips.Add(ChoiceChip(device.Name + (device.IsCurrent ? " ✓" : string.Empty), device.IsCurrent || (string.IsNullOrWhiteSpace(_settings.PreferredAudioDeviceName) && device.Index < 0), () =>
            {
                bool wasHogged = MacNative.IsExclusiveAudioActive();
                if (wasHogged) ReleaseExclusiveAudio();
                bool ok = _player.SwitchOutputDevice(device.Index, device.Index < 0 ? null : device.Name);
                if (ok)
                {
                    _settings.PreferredAudioDeviceName = device.Index < 0 ? string.Empty : device.Name;
                    SaveSettings();
                    if (_settings.EnableExclusiveOutput && _player.IsPlaying) AcquireExclusiveAudio(announce: false);
                    ShowToast($"已切换音频输出：{device.Name}");
                }
                else
                {
                    if (wasHogged && _settings.EnableExclusiveOutput && _player.IsPlaying) AcquireExclusiveAudio(announce: false);
                    ShowToast("切换输出设备失败，已保留当前设备");
                }
                RenderSettingsDialog();
            }));
        }
        deviceWrap.Children.Add(ChipsWrap(deviceChips.ToArray()));
        deviceWrap.Children.Add(Ui.LabeledButton("刷新设备列表", Icons.Refresh, RenderSettingsDialog, height: 32));
        stack.Children.Add(deviceWrap);

        stack.Children.Add(SettingsSection("独占音频输出"));
        stack.Children.Add(Ui.SettingRow("启用独占输出（Core Audio Hog Mode）",
            "播放时通过 macOS CoreAudio Hog Mode 独占当前输出设备，阻止其他应用同时向该设备发声；暂停、切歌停止或退出时自动释放。若设备已被其他应用独占则自动回退共享输出。",
            Ui.ToggleSwitch(_settings.EnableExclusiveOutput, v =>
            {
                _settings.EnableExclusiveOutput = v;
                SaveSettings();
                if (v && _player.IsPlaying) AcquireExclusiveAudio(announce: true);
                else if (!v) ReleaseExclusiveAudio();
                UpdateExclusiveStatusText();
                RenderSettingsDialog();
            })));
        _exclusiveStatusText = Ui.Text(ExclusiveStatusString(), 12, FontWeight.Medium,
            Ui.B(MacNative.IsExclusiveAudioActive() ? t.Good : t.TextSecondary), wrap: true, maxLines: 2);
        stack.Children.Add(_exclusiveStatusText);

        stack.Children.Add(SettingsSection("定时关闭"));
        _sleepStatusText = Ui.Muted(SleepTimerStatusText(), 12, wrap: true, maxLines: 2);
        stack.Children.Add(_sleepStatusText);
        var sleepChips = new List<Control>();
        sleepChips.Add(ChoiceChip("关闭", _sleepTimerEndUtc == null && !_sleepAtTrackEnd, () => CancelSleepTimer()));
        foreach (int mins in new[] { 15, 30, 45, 60, 90 })
        {
            int m = mins;
            sleepChips.Add(ChoiceChip($"{mins} 分钟", _sleepTimerEndUtc != null && _sleepTimerMinutes == mins, () => StartSleepTimer(m)));
        }
        sleepChips.Add(ChoiceChip("播完当前歌曲", _sleepAtTrackEnd, SetSleepAtTrackEnd));
        stack.Children.Add(ChipsWrap(sleepChips.ToArray()));
        var customMinutesBox = new TextBox
        {
            Width = 76, Watermark = "分钟", FontSize = 12.5, MinHeight = 28, Padding = new Thickness(10, 5),
            Background = Ui.B(t.InputBg), Foreground = Ui.B(t.TextPrimary),
            BorderBrush = Ui.B(t.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9),
            Text = _sleepTimerMinutes > 0 ? _sleepTimerMinutes.ToString() : string.Empty
        };
        Button StartCustomSleep()
        {
            var btn = Ui.Btn(Ui.Text("开始", 12, FontWeight.SemiBold, Ui.B(t.TextPrimary)),
                () =>
                {
                    if (int.TryParse((customMinutesBox.Text ?? string.Empty).Trim(), out int mins) && mins is >= 1 and <= 720)
                        StartSleepTimer(mins);
                    else
                        ShowToast("请输入 1–720 之间的分钟数", 1.8);
                }, "chip", bg: Ui.B(t.Surface), radius: 9, padding: new Thickness(12, 0), height: 28);
            btn.BorderBrush = Ui.B(t.Border);
            btn.BorderThickness = new Thickness(1);
            return btn;
        }
        stack.Children.Add(Ui.SettingRow("自定义时长", "输入 1–720 分钟后点击开始；到点前 8 秒音量会平滑渐弱，再暂停播放。", Ui.Row(8, customMinutesBox, StartCustomSleep())));

        stack.Children.Add(SettingsSection("启动与后台"));
        stack.Children.Add(Ui.SettingRow("登录时自动启动 PureTune Mac", "在 macOS 用户级 LaunchAgents 中注册 PureTune Mac，下次登录自动运行。", Ui.ToggleSwitch(AppSettingsService.IsLaunchAtStartupEnabled(), v =>
        {
            bool ok = AppSettingsService.SetLaunchAtStartup(v, AppSettingsService.IsLaunchAtStartupSilent());
            ShowToast(ok ? (v ? "已开启登录时自动启动" : "已关闭登录时自动启动") : "无法更新登录项（请将应用放入「应用程序」文件夹后重试）");
            RenderSettingsDialog();
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("自动启动时静默到后台", "启动时不显示主窗口，仅保留菜单栏与桌面歌词。", Ui.ToggleSwitch(AppSettingsService.IsLaunchAtStartupSilent(), v =>
        {
            if (!AppSettingsService.IsLaunchAtStartupEnabled()) { ShowToast("请先开启「登录时自动启动」"); RenderSettingsDialog(); return; }
            bool ok = AppSettingsService.SetLaunchAtStartup(true, v);
            ShowToast(ok ? (v ? "已开启静默启动" : "已关闭静默启动") : "无法更新登录项");
            RenderSettingsDialog();
        })));
        return stack;
    }

    private static string FormatEqGain(float gain) =>
        Math.Abs(gain) < 0.05f ? "0 dB" : $"{(gain > 0 ? "+" : string.Empty)}{gain:0.#} dB";

    private void SetPauseFade(int ms)
    {
        _settings.PauseFadeMs = ms;
        _player.PauseFadeMs = ms;
        SaveSettings();
        ShowToast(ms <= 0 ? "已关闭暂停淡出" : $"暂停淡出已设为 {ms / 1000.0:0.##} 秒", 1.6);
        RenderSettingsDialog();
    }

    private Control BuildLyricsSettings()
    {
        var t = AppTheme.Current;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
        stack.Children.Add(Ui.Muted("设置沉浸歌词页与桌面悬浮歌词的显示方式。网易云逐词歌词（YRC）与 QQ 音乐双语歌词均可自动解析。", 12.5, wrap: true, maxLines: 3));
        stack.Children.Add(SettingsSection("歌词显示"));
        stack.Children.Add(Ui.SettingRow("显示歌词翻译", "当歌曲提供官方译文时，在原文下方显示翻译。", Ui.ToggleSwitch(_settings.ShowLyricsTranslation, v =>
        {
            _settings.ShowLyricsTranslation = v; SaveSettings();
            UpdateLyricsToggleButtons();
            RefreshLyricsDisplay();
            RefreshDesktopLyrics();
            RenderSettingsDialog();
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("显示音译 / 罗马音", "当歌曲提供音译（罗马音、粤拼等）时，在歌词下方显示注音。", Ui.ToggleSwitch(_settings.ShowLyricsRomaji, v =>
        {
            _settings.ShowLyricsRomaji = v; SaveSettings();
            UpdateLyricsToggleButtons();
            RefreshLyricsDisplay();
            RefreshDesktopLyrics();
            NotifyIfLyricsAuxiliaryMissing(v, "roma");
            RenderSettingsDialog();
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("逐词高亮歌词", "按 YRC 逐词时间戳或 LRC 分词时间轴对当前句进行卡拉 OK 式逐词着色。", Ui.ToggleSwitch(_settings.EnableWordByWordLyrics, v =>
        {
            _settings.EnableWordByWordLyrics = v; SaveSettings();
            if (_isLyricsOpen) { RenderImmersive(); }
            RenderSettingsDialog();
        })));
        stack.Children.Add(Ui.Separator(2));
        Button OffsetBtn(string label, int delta, bool enabled = true)
        {
            var btn = Ui.Btn(Ui.Text(label, 12, FontWeight.SemiBold, Ui.B(t.TextPrimary)),
                () => { SetLyricsOffset(_settings.LyricsOffsetMs + delta); RenderSettingsDialog(); },
                "chip", bg: Ui.B(t.Surface), radius: 9, padding: new Thickness(10, 0), height: 28);
            btn.BorderBrush = Ui.B(t.Border);
            btn.BorderThickness = new Thickness(1);
            btn.IsEnabled = enabled;
            return btn;
        }
        string OffsetText() => _settings.LyricsOffsetMs == 0
            ? "0.0s"
            : $"{(_settings.LyricsOffsetMs > 0 ? "+" : string.Empty)}{_settings.LyricsOffsetMs / 1000.0:0.0}s";
        var offsetValue = Ui.Text(OffsetText(), 12.5, FontWeight.SemiBold, Ui.B(t.Accent));
        offsetValue.Width = 48;
        offsetValue.TextAlignment = TextAlignment.Center;
        var offsetControls = Ui.Row(6,
            OffsetBtn("延后 0.5s", -500),
            offsetValue,
            OffsetBtn("提前 0.5s", 500),
            OffsetBtn("重置", -_settings.LyricsOffsetMs, _settings.LyricsOffsetMs != 0));
        stack.Children.Add(Ui.SettingRow("歌词时间偏移", "歌词比音乐慢时选择「提前」，歌词比音乐快时选择「延后」；也可用快捷键 [ / ] 每次微调 0.5 秒。", offsetControls));
        stack.Children.Add(SettingsSection("沉浸歌词页"));
        var fontScaleValue = Ui.Text($"{Math.Clamp(_settings.LyricsFontScale <= 0 ? 1.0 : _settings.LyricsFontScale, 0.85, 1.30) * 100:0}%", 12.5, FontWeight.SemiBold, Ui.B(t.Accent));
        fontScaleValue.Width = 48;
        fontScaleValue.TextAlignment = TextAlignment.Right;
        var fontScaleSlider = Ui.ModernSlider(0.85, 1.30, Math.Clamp(_settings.LyricsFontScale <= 0 ? 1.0 : _settings.LyricsFontScale, 0.85, 1.30), v =>
        {
            _settings.LyricsFontScale = Math.Round(v, 2);
            fontScaleValue.Text = $"{_settings.LyricsFontScale * 100:0}%";
            SaveSettings();
            if (_isLyricsOpen) RefreshLyricsDisplay();
        }, 200);
        stack.Children.Add(Ui.SettingRow("歌词字号缩放", "调整沉浸歌词页的歌词、译文与音译字号（85% – 130%）。", Ui.Row(8, fontScaleSlider, fontScaleValue)));
        stack.Children.Add(Ui.Separator(2));
        string bgStyleNow = (_settings.LyricsBackgroundStyle ?? "Cinematic").Trim();
        stack.Children.Add(Ui.SettingRow("歌词页背景风格", "流光封面跟随当前封面主色；柔和暗色降低光斑强度；极简纯黑使用近乎纯黑的静态背景。",
            ChipsWrap(
                ChoiceChip("流光封面", bgStyleNow.Equals("Cinematic", StringComparison.OrdinalIgnoreCase), () =>
                {
                    _settings.LyricsBackgroundStyle = "Cinematic"; SaveSettings();
                    if (_isLyricsOpen) RenderImmersive();
                    RenderSettingsDialog();
                }),
                ChoiceChip("柔和暗色", bgStyleNow.Equals("Soft", StringComparison.OrdinalIgnoreCase), () =>
                {
                    _settings.LyricsBackgroundStyle = "Soft"; SaveSettings();
                    if (_isLyricsOpen) RenderImmersive();
                    RenderSettingsDialog();
                }),
                ChoiceChip("极简纯黑", bgStyleNow.Equals("Black", StringComparison.OrdinalIgnoreCase), () =>
                {
                    _settings.LyricsBackgroundStyle = "Black"; SaveSettings();
                    if (_isLyricsOpen) RenderImmersive();
                    RenderSettingsDialog();
                }))));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("实时频谱可视化", "在歌词页底部显示由 BASS FFT 驱动的柔焦对称频谱与海浪律动。", Ui.ToggleSwitch(_settings.EnableLyricsVisualizer, v =>
        {
            _settings.EnableLyricsVisualizer = v; SaveSettings();
            if (_isLyricsOpen) { RenderImmersive(); }
            RenderSettingsDialog();
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("自动隐藏歌词页控件", "进入歌词页约 3 秒无操作后自动淡出顶部与底部控件，移动鼠标或按键即可恢复显示。", Ui.ToggleSwitch(_settings.AutoHideImmersiveControls, v =>
        {
            _settings.AutoHideImmersiveControls = v;
            _settings.AutoHideOnLyricsPage = v;
            _settings.AutoHideOnCoverFocusPage = v;
            SaveSettings();
            if (_isLyricsOpen) ShowImmersiveChrome();
            RenderSettingsDialog();
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("进入歌词页时同步打开桌面歌词", "打开沉浸歌词页时自动显示桌面悬浮歌词窗口。", Ui.ToggleSwitch(_settings.DesktopLyricsOnMinimize == true, v =>
        {
            _settings.DesktopLyricsOnMinimize = v;
            if (v) ShowDesktopLyricsWindow();
            SaveSettings();
            RenderSettingsDialog();
        })));
        stack.Children.Add(Ui.Muted("小提示：在沉浸歌词页点击专辑封面可进入「纯享封面模式」，按 F11 全屏，按 Esc 退出，「[ / ]」微调歌词偏移。", 12, wrap: true, maxLines: 3));
        return stack;
    }

    private Control BuildDesktopSettings()
    {
        var t = AppTheme.Current;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
        bool open = _desktopLyrics?.IsVisible == true;
        stack.Children.Add(Ui.Muted("桌面歌词是悬浮在所有窗口之上的透明歌词条，支持多行沉浸与单行两种显示风格，可拖动到任意位置。", 12.5, wrap: true, maxLines: 3));
        stack.Children.Add(SettingsSection("桌面歌词窗口"));
        stack.Children.Add(Ui.SettingRow("显示桌面歌词", "在桌面上悬浮显示当前播放歌曲的同步歌词。", Ui.ToggleSwitch(open, v =>
        {
            if (v != (_desktopLyrics?.IsVisible == true)) ToggleDesktopLyrics();
            RenderSettingsDialog();
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("始终置顶", "关闭后桌面歌词不会覆盖其他应用全屏窗口。", Ui.ToggleSwitch(_settings.DesktopLyricsTopmost, v =>
        {
            _settings.DesktopLyricsTopmost = v; SaveSettings();
            if (_desktopLyrics != null) _desktopLyrics.Topmost = v;
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("鼠标穿透", "开启后桌面歌词不接收任何鼠标事件，点击会穿透到下层应用。可在本设置页关闭。", Ui.ToggleSwitch(_settings.DesktopLyricsClickThrough, v =>
        {
            _settings.DesktopLyricsClickThrough = v; SaveSettings();
            _desktopLyrics?.SetClickThrough(v);
        })));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("锁定位置", "开启后禁止拖动桌面歌词窗口，避免误触移动；关闭后可在窗口顶部或面板任意位置拖动。", Ui.ToggleSwitch(_settings.DesktopLyricsPositionLocked, v =>
        {
            _settings.DesktopLyricsPositionLocked = v; SaveSettings();
            _desktopLyrics?.ApplyStyleFromSettings();
            RenderSettingsDialog();
        })));
        string dlColor = string.Equals(_settings.DesktopLyricsColorTheme, "Light", StringComparison.OrdinalIgnoreCase) ? "Light"
            : string.Equals(_settings.DesktopLyricsColorTheme, "Theme", StringComparison.OrdinalIgnoreCase) ? "Theme" : "Dark";
        stack.Children.Add(Ui.SettingRow("卡片配色", "暗夜使用半透明深色卡片；晨光使用浅色卡片与深色文字；跟随主题根据当前应用主题明暗自动切换。",
            ChipsWrap(
                ChoiceChip("暗夜", dlColor == "Dark", () => { _settings.DesktopLyricsColorTheme = "Dark"; SaveSettings(); _desktopLyrics?.ApplyStyleFromSettings(); RenderSettingsDialog(); }),
                ChoiceChip("晨光", dlColor == "Light", () => { _settings.DesktopLyricsColorTheme = "Light"; SaveSettings(); _desktopLyrics?.ApplyStyleFromSettings(); RenderSettingsDialog(); }),
                ChoiceChip("跟随主题", dlColor == "Theme", () => { _settings.DesktopLyricsColorTheme = "Theme"; SaveSettings(); _desktopLyrics?.ApplyStyleFromSettings(); RenderSettingsDialog(); }))));
        stack.Children.Add(SettingsSection("显示样式"));
        stack.Children.Add(ChipsWrap(
            ChoiceChip("多行沉浸", _settings.DesktopLyricsStyle != "Classic", () => { _settings.DesktopLyricsStyle = "Immersive"; SaveSettings(); _desktopLyrics?.ApplyStyleFromSettings(); RenderSettingsDialog(); }),
            ChoiceChip("传统单行", _settings.DesktopLyricsStyle == "Classic", () => { _settings.DesktopLyricsStyle = "Classic"; SaveSettings(); _desktopLyrics?.ApplyStyleFromSettings(); RenderSettingsDialog(); })));
        stack.Children.Add(Ui.SettingRow("不透明度", "调整桌面歌词窗口与背景的透明度。", Ui.ModernSlider(0.3, 1.0, _settings.DesktopLyricsOpacity, v =>
        {
            _settings.DesktopLyricsOpacity = Math.Round(v, 2); SaveSettings(); _desktopLyrics?.ApplyStyleFromSettings();
        }, 180)));
        stack.Children.Add(Ui.Separator(2));
        stack.Children.Add(Ui.SettingRow("字号", "调整桌面歌词的字号大小。", Ui.ModernSlider(18, 40, _settings.DesktopLyricsStyle == "Classic" ? _settings.DesktopLyricsFontSize : _settings.DesktopLyricsImmersiveFontSize, v =>
        {
            if (_settings.DesktopLyricsStyle == "Classic") _settings.DesktopLyricsFontSize = Math.Round(v);
            else _settings.DesktopLyricsImmersiveFontSize = Math.Round(v);
            SaveSettings(); _desktopLyrics?.ApplyStyleFromSettings();
        }, 180)));
        stack.Children.Add(Ui.LabeledButton("重置桌面歌词位置", Icons.Refresh, () =>
        {
            _settings.DesktopLyricsLeft = null; _settings.DesktopLyricsTop = null; SaveSettings();
            _desktopLyrics?.ResetPosition();
            ShowToast("已重置桌面歌词位置");
        }, height: 34));
        return stack;
    }

    private HotkeyKind? _hotkeyCaptureKind;

    private enum HotkeyKind { PlayPause, Next, Prev, VolUp, VolDown }

    private string GetHotkeyValue(HotkeyKind kind) => kind switch
    {
        HotkeyKind.PlayPause => _settings.HotkeyPlayPause,
        HotkeyKind.Next => _settings.HotkeyNext,
        HotkeyKind.Prev => _settings.HotkeyPrev,
        HotkeyKind.VolUp => _settings.HotkeyVolUp,
        _ => _settings.HotkeyVolDown
    };

    private void SetHotkeyValue(HotkeyKind kind, string value)
    {
        switch (kind)
        {
            case HotkeyKind.PlayPause: _settings.HotkeyPlayPause = value; break;
            case HotkeyKind.Next: _settings.HotkeyNext = value; break;
            case HotkeyKind.Prev: _settings.HotkeyPrev = value; break;
            case HotkeyKind.VolUp: _settings.HotkeyVolUp = value; break;
            case HotkeyKind.VolDown: _settings.HotkeyVolDown = value; break;
        }
    }

    private string HotkeyDisplay(string raw) => raw.Replace("Cmd+", "⌘").Replace("Shift+", "⇧").Replace("Alt+", "⌥").Replace("Ctrl+", "⌃").Replace("Space", "空格").Replace("Right", "→").Replace("Left", "←").Replace("Up", "↑").Replace("Down", "↓");

    private Control BuildHotkeySettings()
    {
        var t = AppTheme.Current;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
        stack.Children.Add(Ui.Muted("全局快捷键在其他应用处于前台时也能控制 PureTune Mac。点击快捷键胶囊后直接按下新的组合键（需包含 ⌘ / ⌃ / ⌥ 之一）。", 12.5, wrap: true, maxLines: 3));
        stack.Children.Add(SettingsSection("全局快捷键"));
        stack.Children.Add(Ui.SettingRow("启用全局快捷键", "关闭后仅在 PureTune Mac 窗口聚焦时响应快捷键。", Ui.ToggleSwitch(_settings.EnableGlobalHotkeys, v =>
        {
            _settings.EnableGlobalHotkeys = v; SaveSettings(); RefreshGlobalHotkeys();
            RenderSettingsDialog();
        })));
        var rows = new (HotkeyKind Kind, string Title, string Desc)[]
        {
            (HotkeyKind.PlayPause, "播放 / 暂停", "播放或暂停当前歌曲"),
            (HotkeyKind.Prev, "上一首", "切换到上一首歌曲"),
            (HotkeyKind.Next, "下一首", "切换到下一首歌曲"),
            (HotkeyKind.VolUp, "增大音量", "音量增加 5%"),
            (HotkeyKind.VolDown, "减小音量", "音量减少 5%")
        };
        foreach (var row in rows)
        {
            var kind = row.Kind;
            bool capturing = _hotkeyCaptureKind == kind;
            string label = capturing ? "请按下快捷键…" : HotkeyDisplay(GetHotkeyValue(kind));
            var chip = ChoiceChip(label, capturing, () =>
            {
                _hotkeyCaptureKind = capturing ? null : kind;
                RenderSettingsDialog();
            }, 32);
            stack.Children.Add(Ui.SettingRow(row.Title, row.Desc, chip));
        }
        if (_hotkeyCaptureKind == null)
        {
            var reset = Ui.LabeledButton("恢复默认快捷键", Icons.Refresh, () =>
            {
                _settings.HotkeyPlayPause = "Cmd+Shift+Space";
                _settings.HotkeyNext = "Cmd+Shift+Right";
                _settings.HotkeyPrev = "Cmd+Shift+Left";
                _settings.HotkeyVolUp = "Cmd+Shift+Up";
                _settings.HotkeyVolDown = "Cmd+Shift+Down";
                SaveSettings();
                RefreshGlobalHotkeys();
                RenderSettingsDialog();
                ShowToast("已恢复默认快捷键");
            }, height: 34);
            reset.Margin = new Thickness(0, 10, 0, 0);
            stack.Children.Add(reset);
        }
        return stack;
    }

    private bool CaptureHotkeyFromKey(KeyEventArgs e)
    {
        if (_hotkeyCaptureKind is not { } kind) return false;
        if (e.Key == Key.Escape) { _hotkeyCaptureKind = null; RenderSettingsDialog(); e.Handled = true; return true; }
        if (e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return true;
        var mods = e.KeyModifiers;
        bool hasMod = (mods & (KeyModifiers.Meta | KeyModifiers.Control | KeyModifiers.Alt)) != 0;
        if (!hasMod)
        {
            ShowToast("全局快捷键需要包含 ⌘、⌃ 或 ⌥ 修饰键");
            e.Handled = true;
            return true;
        }
        string keyName = e.Key switch
        {
            Key.Space => "Space",
            Key.Left => "Left",
            Key.Right => "Right",
            Key.Up => "Up",
            Key.Down => "Down",
            Key.Enter => "Return",
            _ => e.Key.ToString()
        };
        var parts = new List<string>();
        if ((mods & KeyModifiers.Meta) != 0) parts.Add("Cmd");
        if ((mods & KeyModifiers.Control) != 0) parts.Add("Ctrl");
        if ((mods & KeyModifiers.Alt) != 0) parts.Add("Alt");
        if ((mods & KeyModifiers.Shift) != 0) parts.Add("Shift");
        parts.Add(keyName);
        string combo = string.Join("+", parts);
        // Remove conflicts from other actions.
        foreach (var other in Enum.GetValues<HotkeyKind>())
            if (other != kind && string.Equals(GetHotkeyValue(other), combo, StringComparison.OrdinalIgnoreCase))
                SetHotkeyValue(other, string.Empty);
        SetHotkeyValue(kind, combo);
        _hotkeyCaptureKind = null;
        SaveSettings();
        RefreshGlobalHotkeys();
        ShowToast($"快捷键已设置为 {HotkeyDisplay(combo)}");
        RenderSettingsDialog();
        e.Handled = true;
        return true;
    }

    private Control BuildAboutSettings()
    {
        var t = AppTheme.Current;
        var stack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 10 };
        var logo = new Border
        {
            Width = 68, Height = 68, CornerRadius = new CornerRadius(20),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(t.Accent, 0), new GradientStop(t.AccentHover, 1) }
            },
            Child = Ui.Icon(Icons.Note, 34, Ui.B(t.OnAccent))
        };
        stack.Children.Add(logo);
        stack.Children.Add(Ui.Text("PureTune Mac", 22, FontWeight.Bold));
        stack.Children.Add(Ui.Muted($"版本 {AppSettings.CurrentAppVersion} · 基于上游 PureTune 移植的 macOS 原生体验版本", 12.5));
        stack.Children.Add(BuildUpdateCard());
        stack.Children.Add(Ui.Card(Ui.Col(7,
            Ui.Text("与 Windows 版的对应关系", 14, FontWeight.SemiBold),
            Ui.Muted("• WPF 界面 → Avalonia 跨平台界面（原生 macOS 窗口、菜单栏与 Dock 集成）\n• Windows 任务栏与系统托盘 → macOS 菜单栏 TrayIcon、Dock 右键菜单与「正在播放」控制中心\n• WASAPI 独占 → CoreAudio Hog Mode 独占输出 + BASS 无缝引擎\n• Win32 全局热键 → Carbon 全局快捷键（⌘⇧Space / 方向键）\n• 注册表开机自启 → ~/Library/LaunchAgents LaunchAgent\n• %AppData%\\CloudLitePlayer → ~/Library/Application Support/PureTune\n• 液态玻璃折射着色器 → Skia 取景折射毛玻璃（关 / 标准 / 强）\n• 实时频谱与逐词高亮 → BASS FFT 频谱海浪 + YRC/LRC 逐词卡拉 OK 着色\n• 应用内更新 → GitHub Releases 自动检查、下载校验与自动替换重启", 12.5, wrap: true, maxLines: 12, lineHeight: 20)),
            padding: new Thickness(16), radius: 16, bg: Ui.B(t.Surface)));
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        var b1 = Ui.LabeledButton("项目主页", Icons.Open, () => OpenExternal("https://github.com/Demiannnn0417/PureTune-Mac"), height: 36);
        var b1b = Ui.LabeledButton("上游项目", Icons.Open, () => OpenExternal("https://github.com/i-han9/PureTune"), height: 36);
        var b2 = Ui.LabeledButton("打开数据目录", Icons.Folder, () => OpenExternal(AppPaths.DataDirectory), height: 36);
        var b3 = Ui.LabeledButton("打开日志目录", Icons.Folder, () => OpenExternal(AppPaths.LogsDirectory), height: 36);
        var b4 = Ui.LabeledButton("清除封面缓存", Icons.Trash, () =>
        {
            int removed = CoverService.Shared.ClearDiskCache();
            ShowToast($"已清除 {removed} 个封面缓存文件");
        }, height: 36);
        foreach (var b in new[] { b1, b1b, b2, b3, b4 }) { b.Margin = new Thickness(0, 0, 8, 8); buttons.Children.Add(b); }
        stack.Children.Add(buttons);
        stack.Children.Add(Ui.Muted("BASS / BASSmix / BASSFLAC © Un4seen Developments Ltd.（仅限非商业用途）。本项目自身代码遵循 MIT License，与网易云音乐、QQ 音乐无任何官方关联。", 11.5, wrap: true, maxLines: 4, lineHeight: 18));
        return stack;
    }

    private static void OpenExternal(string target)
    {
        try { Process.Start(new ProcessStartInfo("open", $"\"{target}\"") { UseShellExecute = false }); }
        catch { }
    }

}
