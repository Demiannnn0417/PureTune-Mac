# PureTune 回归检查

本仓库包含两套测试：

## macOS 版（默认，跨平台 net10.0）

以下命令在仓库根目录执行（脚本会优先使用 `PATH` 或 `~/.dotnet` 中的 .NET 10）：

```bash
dotnet run --project tests/ProtocolChecks/ProtocolChecks.csproj -c Release
dotnet run --project tests/CoreChecks/CoreChecks.csproj -c Release
```

- **ProtocolChecks**：链接 `PureTune.Core`，使用内存 HTTP 处理器及注入的 DNS、连接工厂，覆盖七档网易云音质、EAPI 加密载荷和 PC 身份、经典接口实际发送的码率顺序、服务端降档、试听与限流、5xx 有限回退、超时与主动取消、二维码候选会话隔离及登录票据、资料刷新与会话轮换、歌单创建/编辑协议、QQ 直链每次重新申请 vkey，以及音频域名、地址、连接与逐跳重定向校验。检查不访问真实音乐服务或账号。
- **CoreChecks**（46 项）：覆盖 macOS 数据目录、设置与队列 JSON 持久化（含窗口尺寸位置、歌词偏移、跟随系统主题、搜索历史）、最近播放去重/时间戳/清空、LRC / YRC 解析、本地曲库导入/移除/同名歌词/内嵌 ID3 USLT 歌词/M3U8 导入导出、应用内更新服务（版本解析、按芯片选择 DMG、Release API / HTML 回退、加速镜像回退、`.sha256` 伴随校验、下载与摘要校验）、均衡器预设与带 EQ 的 BASS + CoreAudio 本地 WAV 播放（初始化、播放进度、暂停/恢复、队列身份、队列追加/清空待播、播完当前歌曲停止）以及 **CoreAudio Hog Mode 独占输出**（获取独占、独占期间播放继续推进、释放后恢复）。需要可用的 CoreAudio 输出设备；测试期间请避免主应用同时播放音频以免独占设备冲突。

可选的界面工具：

```bash
# 无头渲染整套界面截图（主页、设置各页、扫码登录、歌词页、封面模式、桌面歌词、队列）
PURETUNE_HEADLESS=1 dotnet run --project tests/ScreenshotHarness/ScreenshotHarness.csproj -c Debug -- /tmp/puretune-shots all

# 真实网络流程：打开推荐歌单 → 选非 VIP 歌曲流式播放 → 歌词页（实时频谱/封面） → 搜索 → 本地音乐页
PURETUNE_HEADLESS=1 dotnet run --project tests/ScreenshotHarness/ScreenshotHarness.csproj -c Debug -- /tmp/puretune-shots flow

# 液态毛玻璃：标准 / 强（真实取景折射）
PURETUNE_HEADLESS=1 dotnet run --project tests/ScreenshotHarness/ScreenshotHarness.csproj -c Debug -- /tmp/puretune-shots glass

# 深色与流光沉浸主题
PURETUNE_HEADLESS=1 dotnet run --project tests/ScreenshotHarness/ScreenshotHarness.csproj -c Debug -- /tmp/puretune-shots dark

# 其余无头验证模式：verify（封面点击/歌词动画）、toggles（翻译/音译开关）、themes（六套主题）、
# improvements（窗口记忆/歌词偏移/自动隐藏控件）、mainstream（队列/睡眠定时/桌面歌词音译）、
# audit（最近播放/搜索下拉/快捷键/跟随系统主题/睡眠倒计时）
PURETUNE_HEADLESS=1 dotnet run --project tests/ScreenshotHarness/ScreenshotHarness.csproj -c Debug -- /tmp/puretune-shots audit

# extras（均衡器/歌词个性化/桌面歌词配色/迷你播放器/自定义强调色）
PURETUNE_HEADLESS=1 dotnet run --project tests/ScreenshotHarness/ScreenshotHarness.csproj -c Debug -- /tmp/puretune-shots extras
```
`ScreenshotHarness` 会访问真实网易云公开接口（不登录账号），并依赖系统图形/字体环境进行无头 Skia 渲染；结果与日志写入所传输出目录以及 `/tmp/harness-debug.log`。

## 上游 Windows 专用检查（保留在仓库中，未在本机执行）

`CloudLitePlayer/` 仍保留上游 WPF 工程，以下检查依赖 Windows 与 WPF，不随 macOS 构建运行：

- `tests/PlaybackChecks`：复用 WPF 版 `AudioPlayerService` 与 BASS 原生边界，测试并发与重连契约（`net10.0-windows`、`UseWPF`）。
- `tests/UiChecks`：加载生产 WPF 资源与真实窗口方法（需要 Windows 桌面）。
- `tests/TaskbarChecks`：检查 DWM 任务栏缩略图与实时预览（需要 Windows DWM）。

它们当前未加入 `PureTune.sln`，因为 macOS 上无法还原 `net10.0-windows` WPF 引用。上游完整说明见 `docs/README-Windows.md`。
