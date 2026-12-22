# PureTune Mac

> 当前版本：**v1.8.0（PureTune Mac）** · 轻量级 macOS 原生体验桌面音乐播放器 · 基于 **.NET 10 + Avalonia** 与 **BASS 0ms 无缝连播引擎**
> 上游作者：**i-han9** · 上游项目：[i-han9/PureTune](https://github.com/i-han9/PureTune)

PureTune 原本是一款基于 .NET 10 WPF 的 Windows 桌面音乐播放器。本仓库在保留上游核心能力（网易云音乐 / QQ 音乐双平台账号与曲库协议、BASS 无缝播放引擎、本地开放格式音乐与歌词）的基础上，将界面和系统集成层重写为 **macOS 原生体验版本**：

- **界面层**：Avalonia（Skia 渲染）替代 WPF，所有窗口、页面、弹窗与沉浸歌词页均针对 macOS 重新实现；
- **系统集成**：菜单栏 `TrayIcon`、Dock 右键菜单、正在播放（控制中心 / 媒体键）、Carbon 全局快捷键、CoreAudio Hog Mode 独占输出、LaunchAgent 登录自启、桌面悬浮歌词窗口；
- **核心复用**：网易云 / QQ 音乐协议、加密与地址校验、BASS 无缝混音引擎、歌词解析、本地音乐标签读取等核心代码从上游移植到跨平台 `PureTune.Core`。

> 原 Windows WPF 工程仍完整保留在 [`CloudLitePlayer/`](CloudLitePlayer/) 目录中，原始 Windows 版说明保留在 [`docs/README-Windows.md`](docs/README-Windows.md)，便于对照或继续维护 Windows 版本。macOS 版本的默认工程为 `PureTuneMac` + `PureTune.Core`。

---

## v1.8.0 更新（均衡器 · 本地音乐增强 · 歌词个性化 · 桌面歌词配色 · 迷你播放器 · 自定义强调色）

- **7 段均衡器（EQ）**：`设置 → 播放 → 均衡器`，基于 BASS DX8 ParamEQ 实时作用于混音输出；内置关闭 / 流行 / 摇滚 / 古典 / 爵士 / 人声 / 低音增强 / 自定义预设，每段 ±12 dB 可拖动滑块调节（拖动自动切换为自定义），设置自动保存。
- **本地音乐增强**：读取 MP3 `USLT/ULT` 与 FLAC / Vorbis `LYRICS` 内嵌歌词（无时间轴时自动合成均匀时间线，同目录 `.lrc` 仍优先）；本地音乐页新增「更多操作」菜单：导入 M3U / M3U8 歌单、导出当前列表为 M3U、重新扫描标签与歌词。
- **沉浸歌词页个性化**：新增「歌词字号缩放」（85%–130%）与「歌词页背景风格」（流光封面 / 柔和暗色 / 极简纯黑），实时调整歌词、译文、音译字号并保存。
- **桌面歌词增强**：新增「卡片配色」（暗夜 / 晨光 / 跟随当前应用主题明暗）、「锁定位置」防止误拖动；窗口位置在显示器变化或离屏时自动回到可见区域。
- **迷你播放器**：新增常驻置顶的紧凑迷你播放器窗口（封面、歌曲信息、当前歌词、上一首 / 播放暂停 / 下一首、进度拖动与时间、返回主窗口 / 隐藏）；支持托盘菜单「迷你播放器」与 `⌘⇧M` 切换，拖动歌曲信息可移动并记住位置，切换主题与切歌实时同步。
- **自定义强调色**：`设置 → 外观 → 强调色` 提供主题默认 / 苹果红 / 珊瑚橙 / 琥珀黄 / 薄荷绿 / 天青蓝 / 靛蓝 / 紫罗兰 / 玫红；自动计算按钮前景对比色并同步到全界面强调元素。
- 新增对应测试与截图模式（CoreChecks 46 项、ScreenshotHarness `extras` 模式）。

---

## v1.7.0 更新（最近播放 · 搜索升级 · 快捷键 · 跟随系统主题 · 睡眠定时增强 · 配置清理）

- **最近播放**：侧边栏新增「最近播放」视图，本地记录最近 200 首播放过的歌曲（同一首歌保留最新一次），支持播放全部、随机播放、列表筛选与清空记录；数据保存在本机 `recent_plays.json`。
- **搜索体验升级**：顶部搜索框新增搜索历史与联想下拉面板——聚焦显示搜索历史（可清空）、输入时防抖获取网易云 / QQ 音乐联想（歌曲 / 相关艺人 / 历史匹配）；搜索结果页按「相关艺人 · N」与「歌曲 · N 首」分类展示；搜索历史最多保留 12 条。
- **快捷键补全**：新增 `Shift+←/→` 快退 / 快进 5 秒、`⌘,` 打开设置、`⌘1/2/3` 切换发现音乐 / 最近播放 / 本地音乐、`⌘↑/↓` 音量微调；`⌘F` 聚焦搜索并全选文本。
- **跟随系统深浅色**：`设置 → 外观 → 外观模式` 可开启「跟随系统深浅色」，并选择自动主题风格（Apple Music 或 Spotify）：浅色使用 Apple Music 浅色 / Spotify 浅色，深色自动切换 Apple Music 深色 / Spotify 暗夜；监听 macOS 外观变化实时切换，点击具体主题卡片则自动退出跟随模式。
- **定时关闭增强**：新增 45 / 90 分钟预设与自定义时长（1–720 分钟）；到点前 8 秒平滑降低音量渐弱再暂停；顶部栏显示倒计时胶囊（点击即可取消）；设置页实时显示剩余时间；菜单栏菜单新增 30 分钟 / 播完当前歌曲 / 取消定时关闭快捷项。
- **清理无用配置与文档**：移除不再使用的旧配置字段（`LyricsBackgroundStyle`、`EnableCoverRhythm`、`EnableLyricBlur`、`UltraLowMemoryMode`、`TargetFps`、`DesktopLyricsHeight`）；同步更新测试说明与文档。

---

## v1.6.0 更新（参考主流音乐软件：定时关闭 · 队列管理 · 桌面歌词音译 · 菜单栏正在播放）

- **定时关闭（睡眠定时器）**：`设置 → 播放 → 定时关闭` 支持 15 / 30 / 60 分钟与「播完当前歌曲」；到点或当前曲目自然结束后自动暂停播放并提示。选择「播完当前歌曲」时会取消下一首预加载，确保不会无缝切到下一首。
- **播放队列增强**：歌曲「更多」菜单新增「添加到播放队列」；队列面板右上角新增清空待播按钮（保留当前播放曲目），空状态文案同步补充队列添加入口说明。
- **桌面歌词显示音译 / 罗马音**：多行沉浸桌面歌词新增独立音译行（罗马音 / 粤拼等），传统单行模式将音译与翻译合并为一行显示；与沉浸歌词页的「音」开关及设置页开关实时同步。
- **菜单栏正在播放提示**：菜单栏图标悬停提示实时显示「正在播放 / 已暂停：歌曲 — 歌手」，开启定时关闭时附带剩余倒计时或「播完当前歌曲后暂停」状态。

---

## v1.5.0 更新（体验优化：窗口记忆 · 歌词页自动隐藏控件 · 歌词偏移）

- **主窗口尺寸与位置记忆**：退出、隐藏到菜单栏或保存设置时记住窗口大小与屏幕位置，下次启动自动恢复并限制在当前显示器工作区内，避免窗口出现在屏幕外。
- **沉浸歌词页自动隐藏控件**：进入歌词页约 3.2 秒无操作后，顶部与底部控件平滑淡出为纯享歌词/封面画面；移动鼠标、点击或按任意键立即恢复。可在 `设置 → 歌词 → 自动隐藏歌词页控件` 开关，拖动进度条或鼠标停留在控件上时不会隐藏。
- **歌词时间偏移微调**：`设置 → 歌词 → 歌词时间偏移` 支持「延后 0.5s / 提前 0.5s / 重置」，也可在任意页面使用 `[` / `]` 快捷键每次调整 0.5 秒（范围 ±10 秒）；逐词高亮、桌面歌词同步生效，点击歌词行跳转时自动补偿偏移。
- 清理 `设置 → 歌词` 中的多余分隔线，并补充对应的设置说明。

---

## v1.4.0 更新（Apple Music × Spotify 主题外观升级）

- **六套主题重做为 Apple Music / Spotify 风格**：
  - **Apple Music 浅色（默认）**：纯白通透背景、浅灰系统层次与 Apple Music 红 `#FA2D48`，卡片采用 iOS / macOS 设置页式的柔和白底与细描边。
  - **Apple Music 深色**：深空黑底、`#1C1C1E` / `#2C2C2E` 卡片层次与 Apple Music 红。
  - **Spotify 暗夜**：`#121212` 画布、纯黑侧边栏、`#181818` 卡片与 Spotify 绿 `#1DB954`，绿色按钮配深色图标/文字。
  - **Spotify 浅色**：柔白纸感背景、森林绿强调色与清新绿色氛围光。
  - **流光沉浸**：保留随封面主色实时取色的动态主题。
  - **暖纸素白**：保留原有暖调纸感主题供偏好选择。
- 新增 `OnAccent` 前景色适配：Spotify 绿色按钮使用黑色图标/文字，Apple Music 红色按钮使用白色图标/文字，保证按钮与徽标对比度。
- 无歌曲播放时背景光斑使用当前主题原生氛围色（Apple Music 红 / Spotify 绿）；播放歌曲后仍可按设置透出封面主色，并针对新主题调整光斑强度与主页横幅渐变。
- 旧版主题键（RosePaper / Porcelain / Carbon / PureBlack）自动迁移到新的 Apple Music / Spotify 主题，用户设置无需手动修改。

---

## v1.3.5 更新（歌词翻译 / 音译按钮状态修复）

- **修复「译」「音」按钮始终显示红色**：点击切换后按钮立即在强调色（开启）与半透明底色（关闭）之间切换，并与设置页开关实时同步。
- **音译 / 罗马音按钮反馈增强**：当前歌词存在音译数据时在原文下方显示斜体注音；无音译数据时按钮降低不透明度并在点击开启时弹出「当前歌词暂无音译 / 罗马音」提示。
- 悬停提示实时显示开关状态及当前歌词是否具备译文 / 音译数据。
- 切换翻译 / 音译后立即刷新当前歌词高亮与滚动定位，不再丢失激活行；同时修复设置页切换后沉浸歌词页高亮未同步的问题。

---

## v1.3.4 更新（歌词页上拉 / 下收动画）

- 进入歌词页改为**向上拉起**：整页从窗口底部向上滑动进入（340ms，cubic ease-out），主页面随歌词页上移被自然覆盖。
- 收起歌词页改为**向下收起**：整页向下滑回窗口底部并露出主页面（240ms，cubic ease-in）。
- 动画层启用裁剪，滑入/滑出过程不会溢出窗口；快速重复开关时仍按代次取消旧动画，不残留图层。
- 保留点击专辑封面进入歌词页、播放栏对齐等 v1.3.3 的全部改进。

---

## v1.3.3 更新（PureTune Mac：交互、对齐与品牌定名）

- **项目统一命名为 PureTune Mac**：相比 `PureTune for Mac`，`PureTune Mac` 更短、更适合作为 Dock 名称、应用包名、仓库名与镜像文件名，同时保留 PureTune 品牌与 Mac 平台标识。
  - 应用包：`PureTune Mac.app`（`/Applications/PureTune Mac.app`），安装镜像：`PureTune-Mac-v1.3.3-arm64.dmg`。
  - 源码工程：`PureTuneMac/PureTuneMac.csproj`；GitHub 仓库：[`Demiannnn0417/PureTune-Mac`](https://github.com/Demiannnn0417/PureTune-Mac)（旧链接由 GitHub 自动重定向）。
  - 保留 Bundle ID `com.puretune.mac` 与数据目录 `~/Library/Application Support/PureTune/`，设置、登录状态、缓存与队列无缝继承。
- **播放栏对齐修复**：重做播放栏滑块模板，进度条与音量条不再被底部裁切，滑块与时长文本垂直居中对齐；左侧封面/歌曲信息、中间控制与进度、右侧音质/音量/队列整体居中对称，中间区域严格位于悬浮播放栏水平中心。
- **点击专辑封面进入歌词页**：底部播放栏的专辑封面改为可点击入口（悬停显示歌词图标与提示），点击即可进入沉浸歌词页；原歌词按钮与快捷键仍保留作为辅助入口。
- **歌词页切换动画**：进入歌词页采用 340ms 淡入 + 轻微上移 + 缩放回弹（cubic ease-out）；收起采用 220ms 淡出 + 下移 + 微缩（cubic ease-in），快速重复切换不会残留旧图层。
- 保留并包含 v1.3.2 / v1.3.1 的全部修复。

---

## v1.3.2 更新（品牌升级，后续统一为 PureTune Mac）

- 应用更名为 **PureTune for Mac**（v1.3.3 起统一为 **PureTune Mac**）：窗口标题、侧边栏品牌、设置/关于、菜单栏、正在播放空闲信息、桌面歌词标题同步更新。
- 应用包更名为 `PureTune for Mac.app`，DMG 更名为 `PureTune-for-Mac-v1.3.2-arm64.dmg`，仓库更名为 `Demiannnn0417/PureTune-for-Mac`（后统一为 `PureTune-Mac`）。
- 源码工程目录由 `PureTune.Mac/` 重命名为 `PureTuneForMac/`，项目文件为 `PureTuneForMac.csproj`；解决方案、脚本、测试引用与文档同步更新。
- 应用内更新同时适配新仓库名与新资产命名；自动更新安装助手可识别任意 `PureTune*.app` 名称，旧版数据目录 `~/Library/Application Support/PureTune` 完整保留。
- 保留并包含 v1.3.1 的全部闪退修复、页面修复与更新下载加速。

---

## v1.3.1 更新（稳定性与页面修复）

- **修复频繁闪退**：修复虚拟化歌曲列表在滚动/容器复用/筛选重建时，Avalonia 以 `null` 内容回调行模板导致 `NullReferenceException` 的核心崩溃（`IsCurrentTrack` / `BuildTrackRow`）；队列列表与听歌统计列表模板同步加入空值保护。
- **防崩溃兜底**：UI 线程未处理异常改为记录 `crash.log` 并弹出恢复提示，不再直接终止进程；筛选输入增加 160ms 防抖，切换页面时取消未完成的筛选定时器。
- **修复玻璃资源生命周期**：液态毛玻璃旧取景快照延迟 1.5 秒释放，避免重建界面时渲染器访问已释放的 Skia 图像。
- **网易云 / QQ 音乐切换等分**：侧边栏音源切换左右各占 50%，选中高亮胶囊铺满对应半区。
- **页面排版修复**：
  - 发现页横向歌单/榜单/新歌区去除占位滚动条，改为标题右侧左右翻页按钮并在必要时自动禁用；
  - 修复最小窗口（1040×680）下歌单卡片/箭头越界与播放栏控件挤压重叠，播放栏改为响应式列宽；
  - 新歌速递改为自适应换行（窄窗 5 列、宽窗自动增加），不再把内容撑出视口；
  - 歌单/专辑/搜索页头图与标题更紧凑，为歌曲列表留出更多空间；
  - 设置弹窗略微加高并增加底部留白；音频输出设备去除与「系统默认输出设备」重复的 `Default` 项。
- **更新下载加速**：DMG 下载自动优先尝试国内加速镜像（`gh-proxy.com` / `ghfast.top` / `ghproxy.net`，连接与读取停滞 20 秒自动切源），全部失败再回退 GitHub 官方直连；API 限流时通过 Release `.sha256` 附件完成完整性校验。

---

## 界面预览（macOS 版）

以下截图均由 macOS 界面在无头模式下实际渲染得到（`tests/ScreenshotHarness`）：

### 发现主页 / 播放歌单

| 发现主页 | 歌单播放与底部播放栏 |
| :---: | :---: |
| ![主页](docs/screenshots-macos/home.png) | ![歌单播放](docs/screenshots-macos/playing.png) |

### 沉浸歌词（实时频谱 + 逐词高亮）/ 液态毛玻璃

| 沉浸歌词页（实时频谱） | 逐词卡拉 OK 高亮 |
| :---: | :---: |
| ![沉浸歌词](docs/screenshots-macos/lyrics.png) | ![逐词高亮](docs/screenshots-macos/lyrics-words.png) |

| 液态毛玻璃「强」档（实时取景折射） | 纯享封面模式 |
| :---: | :---: |
| ![液态毛玻璃](docs/screenshots-macos/glass.png) | ![纯享封面](docs/screenshots-macos/cover-focus.png) |

| 设置（六套主题 + 毛玻璃档位） | 扫码登录 | 流光沉浸主题 |
| :---: | :---: | :---: |
| ![设置](docs/screenshots-macos/settings.png) | ![登录](docs/screenshots-macos/login.png) | ![流光](docs/screenshots-macos/dynamic.png) |

---

## 功能特性

### 1. 原生 macOS 体验与系统集成
- **菜单栏图标（TrayIcon）**：显示 PureTune Mac、播放/暂停、上一首、下一首、显示/隐藏桌面歌词、歌词页、设置、退出。
- **Dock 菜单**：在 Dock 图标上右键 / 长按弹出原生菜单（显示 PureTune Mac、播放/暂停、上一首、下一首、显示/隐藏桌面歌词、设置），实现 macOS 上等价于任务栏快捷操作的能力。
- **关闭窗口驻留后台**：点击红色关闭按钮后窗口隐藏，音乐不中断；通过菜单栏图标或再次点击 Dock 图标即可恢复窗口。
- **正在播放（Control Center / 媒体键）**：通过 `libPureTuneNative.dylib`（Swift + MediaPlayer 框架）向系统上报曲名、歌手、专辑、时长、播放进度与封面，支持控制中心、锁屏与键盘媒体键的播放/暂停/上一首/下一首。
- **全局快捷键**：基于 Carbon `RegisterEventHotKey`，无需辅助功能权限；默认 `⌘⇧Space` 播放/暂停、`⌘⇧←/→` 切歌、`⌘⇧↑/↓` 音量，可在设置中点击后重新录制。
- **桌面悬浮歌词**：透明无边框置顶窗口，支持多行沉浸 / 传统单行、同步显示翻译与音译 / 罗马音、不透明度与字号调节、暗夜 / 晨光 / 跟随主题卡片配色、锁定位置、离屏自动居中、拖动记忆位置、原生化「鼠标穿透」（`NSWindow.ignoresMouseEvents`）。
- **登录时自动启动**：使用用户级 `~/Library/LaunchAgents/com.puretune.mac.plist`，支持 `--silent` 静默启动。
- **数据目录遵循 macOS 规范**：`~/Library/Application Support/PureTune/`（不再使用 `%AppData%\CloudLitePlayer`）；新增 `recent_plays.json` 保存本地最近播放记录。
- **应用包与 DMG**：`scripts/package-macos.sh` 生成自包含的 `dist/PureTune Mac.app` 与可直接分发的 `dist/PureTune-Mac-v1.8.0-<arch>.dmg`（内含 Applications 快捷方式拖拽安装），包含 `.icns` 图标、`Info.plist` 并做 ad-hoc 签名，同时输出 `.sha256` 校验文件。
- **应用内自动更新**：`设置 → 关于 → 软件更新`（或启动后自动静默检查）会通过 GitHub Releases 检查新版本，按当前芯片（arm64 / x64）自动选择匹配的 `.dmg`，支持下载进度 / 网速显示、取消下载、SHA-256 摘要校验（Release API 提供 `digest` 时）与安装助手自动替换 `.app` 并重启。GitHub API 触发匿名限流（403/429）时会自动回退到解析 Release 页面 HTML，不依赖登录 Token。

### 2. 双平台音乐账号与曲库
- **网易云音乐**：App 扫码登录（二维码自动生成、状态轮询、过期刷新、会话落盘）；支持发现推荐、每日推荐、私人漫游/FM、我喜欢的音乐、个人歌单、收藏歌单/专辑、音乐云盘、搜索、歌手页、专辑页、听歌统计（全部时间 / 最近一周）、官方心动模式推荐队列、红心收藏、新建歌单、添加/移除歌单歌曲、关注歌手、收藏专辑。
- **QQ 音乐**：支持 **QQ 扫码 / 微信扫码 / 粘贴 Cookie** 三种登录方式；支持首页推荐、新歌速递、私人雷达、每日推荐、歌单/我喜欢、收藏专辑、搜索歌曲与歌手、歌手页与专辑页、听歌统计与好友日榜、红心收藏、新建歌单、添加/移除歌单歌曲。
- **QQ 音源兜底**：QQ 音乐某曲受限无法取得明文直链时，会按歌名与歌手在网易云搜索时长匹配的同一首歌并自动切换播放（与上游行为一致）。
- **音源切换**：网易云 / QQ 音乐拥有相互隔离的登录态、歌单、队列与音质偏好，侧边栏顶部一键切换并记忆上次使用的音源。

### 3. 播放与音质
- **BASS + BASSmix + BASSFLAC 无缝连播**：沿用上游采样级 0ms 无缝引擎，macOS 使用官方 universal `libbass.dylib / libbassmix.dylib / libbassflac.dylib`，48kHz Float32 常开混音器，切歌不断流。
- **在线音质**：网易云 9 档（标准 / 较高 / 极高 / 无损 / Hi-Res / 高清臻音 / 臻音全景 / 沉浸环绕声 / 超清母带），QQ 音乐 7 档（标准 / 高品 / HQ / SQ 无损 / Hi-Res / 全景声 / 臻品母带 2.0）；服务端降级时显示真实音质；播放中切换音质保持进度。
- **弱网保护**：剩余 14 秒按需预取下一首直链并预热解码；播放停滞看门狗触发刷新直链断点续连；网易云播放地址经域名白名单与 DNS 公网校验。
- **独占音频输出（CoreAudio Hog Mode）**：在 `设置 → 播放 → 独占音频输出` 开启后，播放时通过 macOS CoreAudio `kAudioDevicePropertyHogMode` 独占当前输出设备，阻止其他应用同时向该设备发声（避免被打断/混音）；暂停淡出结束后、停止或退出时自动释放，恢复播放时重新获取；设备已被其他进程占用时自动回退共享输出并提示。
- **播放细节**：列表循环 / 单曲循环 / 随机播放 / 心动模式（网易云）、暂停柔和淡出（关 / 0.4s / 0.65s / 1.0s）、定时关闭（15 / 30 / 45 / 60 / 90 分钟、自定义 1–720 分钟或播完当前歌曲，到点前 8 秒渐弱暂停，顶部栏倒计时胶囊与菜单栏快捷项）、音量与静音记忆、音频输出设备热切换、播放记录上报（网易云 Scrobble）在播放 15 秒后触发、退出/后台自动保存队列与进度、下次启动可续播（本地音乐同样支持跨重启恢复）。
- **播放队列**：右侧悬浮队列面板，显示正在播放与待播列表，可立即播放、从待播中移除或一键清空待播；歌曲「更多」菜单支持「下一首播放」与「添加到播放队列」。

### 4. 本地音乐
- 导入单个/多个文件或整个文件夹（`StorageProvider` 原生文件选择器），仅支持未加密开放格式：`.mp3 / .flac / .wav / .m4a / .aac / .ogg / .opus / .wma`。
- 自动读取 MP3（ID3v2）与 FLAC 的标题、歌手、专辑、时长及内嵌封面；无标签时回退到「歌手 - 歌名」文件名与目录解析。
- 自动加载同目录同名 `.lrc` 歌词，缺失时回退到内嵌歌词（MP3 `USLT/ULT`、FLAC/Vorbis `LYRICS`，无时间轴自动合成均匀滚动）；支持从本地曲库移除条目。

### 5. 歌词与视觉
- 沉浸式歌词页：从当前封面提取动态氛围背景、大封面与歌曲信息、歌词同步滚动与当前句居中高亮、点击歌词跳转播放进度、译文（`译`）与音译/罗马音（`音`）开关、纯享封面模式、`F11` 全屏；支持约 3 秒无操作后自动隐藏控件、歌词时间偏移微调（`[` / `]`）、字号缩放 85%–130% 与「流光封面 / 柔和暗色 / 极简纯黑」背景风格。
- **逐词高亮歌词**：复用上游 `LrcParser`（支持 LRC、双语翻译、罗马音与 YRC 逐词时间戳）；当前句按逐词时间轴进行卡拉 OK 式 16 级颜色渐变着色，`设置 → 歌词` 可开关。
- **实时频谱可视化**：歌词页右侧底部显示由 BASS FFT 驱动的对称圆角频谱柱 + 双层柔焦海浪曲线（与播放进度同步刷新；暂停时呈柔和静止波纹），`设置 → 歌词` 可开关。
- **液态毛玻璃（关 / 标准 / 强）**：`设置 → 外观 → 液态毛玻璃` 三档可选，「强」档对底部悬浮播放栏实施基于 Skia 图像滤镜的实时取景折射——背后内容经磨砂模糊、饱和度增强、5 层边缘透镜放大、液态波纹位移、红蓝色散与玻璃高光/描边处理；同时提供 0.2–1.0 不透明度滑杆。为兼顾轻量，暂停时玻璃动画静止，仅在播放时驱动液态波纹。
- 六套主题：**Apple Music 浅色（默认）/ Apple Music 深色 / Spotify 暗夜 / Spotify 浅色 / 流光沉浸 / 暖纸素白**（流光沉浸实时使用当前封面主色作为界面强调色与背景光斑；旧版主题设置会自动迁移到新目录）；支持「跟随系统深浅色」自动在 Apple Music 或 Spotify 浅 / 深主题间切换，并支持自定义强调色（9 种选项，自动适配前景对比色）。
- 封面氛围透出主页开关、侧边栏收起为图标窄栏、列表实时筛选、响应式窗口（最小 1040×680）、主窗口尺寸与位置自动记忆；内置 7 段均衡器与 8 组预设、常驻置顶迷你播放器（托盘菜单 / `⌘⇧M`）。

---

## 与 Windows 版的对应关系

| Windows（上游 WPF 版） | macOS（本适配版） |
| :--- | :--- |
| `.NET 10 WPF`（`net10.0-windows`） | `.NET 10` + `Avalonia 11`（`net10.0`） |
| 自绘 `WindowChrome`、WPF 动画与 Storyboard | 原生 macOS 标题栏融合（交通灯）+ Avalonia 布局与渐变 |
| Win32 托盘 `Shell_NotifyIconW` | Avalonia `TrayIcon`（macOS 菜单栏） |
| 任务栏右键跳转列表 / 缩略图按钮 | Dock 右键菜单（显示、播放/暂停、切歌、桌面歌词、设置）+ 系统「正在播放」 |
| `SmtcService`（Windows SMTC） | `MPNowPlayingInfoCenter` / `MPRemoteCommandCenter`（Swift 桥接） |
| `RegisterHotKey`（user32） | Carbon `RegisterEventHotKey`（无需辅助功能权限） |
| 注册表 `HKCU\...\Run` 开机自启 | `~/Library/LaunchAgents/com.puretune.mac.plist` |
| `%AppData%\CloudLitePlayer` | `~/Library/Application Support/PureTune` |
| `WS_EX_TRANSPARENT` 桌面歌词鼠标穿透 | `NSWindow.ignoresMouseEvents` |
| BASS + WASAPI 独占（`basswasapi.dll`） | BASS CoreAudio 输出 + `kAudioDevicePropertyHogMode` 独占（`libbass.dylib` 等） |
| 任务栏缩略图悬停播放按钮 / 实时预览（DWM） | 系统 Dock 预览无法由第三方定制按钮；改由 Dock 菜单 + 菜单栏 + 系统「正在播放」/媒体键提供等价操作 |
| 单文件自解压安装器、应用内自动更新 | 自包含 `PureTune Mac.app` + `PureTune-Mac-v1.8.0-<arch>.dmg`；应用内检查/下载/校验/自动替换重启 |
| 液态毛玻璃折射着色器（HLSL `.fx/.ps`） | Skia 图像滤镜分层取景折射毛玻璃（关 / 标准 / 强） |
| 实时频谱可视化 / 逐词着色 | BASS FFT 对称频谱 + 柔焦海浪；YRC / LRC 逐词卡拉 OK 高亮 |
| 全屏游戏遮挡检测与后台内存工作集裁剪 | 未移植（由 macOS 系统内存管理负责；窗口隐藏到后台时不再渲染玻璃取景） |

> 仍**未在 macOS 版实现**的上游细节：DirectX 全屏游戏遮挡检测与后台低功耗工作集裁剪、Windows 任务栏悬停缩略图自定义按钮（受 macOS Dock 限制，仅能以 Dock 菜单替代）、WASAPI 位完美整数模式（CoreAudio Hog Mode 提供独占访问，但不承诺绕过系统采样率转换的 bit-perfect 输出）。原 Windows 实现保留在 `CloudLitePlayer/` 中可继续使用或参考。

---

## 快捷键

### 应用内快捷键
| 快捷键 | 功能 |
| :--- | :--- |
| `Space` | 播放 / 暂停 |
| `←` / `→` | 上一首 / 下一首（播放超过 4 秒时 `←` 回到开头） |
| `Shift+←` / `Shift+→` | 快退 / 快进 5 秒 |
| `↑` / `↓`（或 `⌘↑/↓`） | 音量 +5% / -5% |
| `⌘1` / `⌘2` / `⌘3` | 切换发现音乐 / 最近播放 / 本地音乐 |
| `⌘,` | 打开设置 |
| `F11` | 切换全屏 |
| `Esc` | 关闭弹窗 / 退出歌词页 / 退出全屏 |
| `⌘F` | 聚焦顶部搜索框并全选 |
| `⌘L` | 打开沉浸歌词页 |
| `⌘⇧M` | 切换迷你播放器 |
| `[` / `]` | 歌词延后 / 提前 0.5 秒（微调歌词时间偏移） |
| `⌘Q` | 退出 PureTune Mac（触发保存与清理） |

### 全局快捷键（默认关闭，可在 设置 → 快捷键 中开启并自定义）
| 默认组合 | 功能 |
| :--- | :--- |
| `⌘⇧Space` | 播放 / 暂停 |
| `⌘⇧←` / `⌘⇧→` | 上一首 / 下一首 |
| `⌘⇧↑` / `⌘⇧↓` | 音量 +5% / -5% |

---

## 从源码构建与运行

### 环境要求
- macOS 12 Monterey 或更高版本（Apple Silicon 或 Intel）
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Xcode Command Line Tools（`xcode-select --install`）：仅在需要重新编译 Swift 原生桥接库 `libPureTuneNative.dylib` 时需要；仓库已包含预编译的 arm64 版本（`PureTuneMac/Native/libPureTuneNative.dylib`）。

> 脚本会优先使用 `PATH` 中的 `dotnet`，否则自动使用 `~/.dotnet/dotnet`。如果尚未安装 SDK：
> ```bash
> curl -fsSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0 --install-dir "$HOME/.dotnet"
> ```

### 一键构建并运行检查
```bash
git clone https://github.com/i-han9/PureTune.git
cd PureTune
./scripts/build-macos.sh     # 重新编译原生桥接 + Release 构建 + 运行 ProtocolChecks / CoreChecks
./scripts/run-macos.sh       # 从源码启动应用
```

也可以直接使用 dotnet 命令：
```bash
dotnet build PureTuneMac/PureTuneMac.csproj -c Release
dotnet run --project PureTuneMac/PureTuneMac.csproj -c Release
```

### 打包 `PureTune Mac.app`
```bash
./scripts/package-macos.sh              # 生成 `dist/PureTune Mac.app` + `dist/PureTune-Mac-v1.8.0-arm64.dmg`（自包含运行时）
SELF_CONTAINED=0 ./scripts/package-macos.sh   # 依赖本机已安装 .NET 10 运行时，包体更小
open "dist/PureTune Mac.app"
open dist/PureTune-Mac-v1.8.0-arm64.dmg     # 或分发 DMG 给其他 Mac 用户
```
脚本会：重新编译 Swift 原生桥接库、发布 `osx-<arch>`、把发布文件放入 `Contents/MacOS`、复制 `AppIcon.icns` 到 `Contents/Resources`、写入 `Info.plist`（`com.puretune.mac`、最低 macOS 12、禁止多开等）、执行 ad-hoc 代码签名，并用 `hdiutil` 制作带「应用程序」快捷方式的压缩 DMG 与 `.sha256` 校验文件。未做 Apple Developer ID 公证，分发给其他机器时对方首次打开可能需要在「系统设置 → 隐私与安全性」中放行。

**发布约定（应用内更新依赖）**：在 GitHub 仓库 `Demiannnn0417/PureTune-Mac` 创建 Release，上传 `PureTune-Mac-v<版本>-arm64.dmg`（Intel 版上传 `PureTune-Mac-v<版本>-x64.dmg` 或 `-universal.dmg`）作为 asset；应用会读取最新 Release 的 tag 与匹配资产的下载地址。

### 运行检查（macOS 可运行）
```bash
# 协议与加密检查（39 项，无真实网络/账号访问）
PURETUNE_DATA_DIR=$(mktemp -d) dotnet run --project tests/ProtocolChecks/ProtocolChecks.csproj -c Release

# 核心与音频检查（配置、LRC、本地曲库、更新服务、BASS/CoreAudio 播放 + Hog Mode 独占冒烟）
dotnet run --project tests/CoreChecks/CoreChecks.csproj -c Release

# 界面截图 / 交互流程冒烟（无头渲染，不访问真实账号）
PURETUNE_HEADLESS=1 dotnet run --project tests/ScreenshotHarness/ScreenshotHarness.csproj -c Debug -- /tmp/puretune-shots flow
```
完整说明见 [`tests/README.md`](tests/README.md)。

---

## 目录结构

```text
PureTune/
├── PureTune.Core/                 # 跨平台核心库（net10.0）
│   ├── Models/MusicModels.cs      # 曲目、歌单、歌词、氛围调色板等模型
│   └── Services/
│       ├── NeteaseApiClient.cs    # 网易云音乐协议（weapi / eapi、扫码、曲库、云盘、歌词、Scrobble）
│       ├── QQMusicApiClient.cs    # QQ 音乐协议（QQ/微信扫码、Cookie、歌单、直链、歌手、统计）
│       ├── NeteaseCrypto.cs / NeteaseAudioUrlPolicy.cs / ProxyFallbackHttpHandler.cs
│       ├── BassGaplessEngine.cs / AudioPlayerService.cs   # BASS 无缝引擎与队列/淡入淡出/重连
│       ├── AppPaths.cs            # macOS Application Support 数据目录
│       ├── AppSettingsService.cs  # 设置持久化、队列恢复、LaunchAgent 自启
│       ├── LrcParser.cs / LocalMusicService.cs / LocalMusicMetadataReader.cs
│       └── ...
├── PureTuneMac/                # PureTune Mac Avalonia 应用
│   ├── App.axaml(.cs) / Program.cs / Theme.cs / Icons.cs / Ui.cs
│   ├── DesktopLyricsWindow.cs     # 桌面悬浮歌词窗口
│   ├── Controls/                   # AsyncImage / SpectrumVisualizer / LiquidGlassPanel
│   ├── MainWindow.*.cs            # 界面外壳、主页、歌单与搜索、播放、歌词、队列、设置/登录、更新、macOS 集成
│   ├── Services/CoverService.cs   # 封面下载/磁盘缓存/主色提取
│   ├── MacNative/PureTuneNative.swift  # Swift 桥接：正在播放、全局快捷键、NSWindow 穿透、Dock 激活
│   ├── Native/                    # libbass*.dylib + libPureTuneNative.dylib（universal / host arch）
│   └── Assets/                    # app-icon.png / tray.png / AppIcon.icns
├── CloudLitePlayer/               # 上游 Windows WPF 工程（保留，不再作为 macOS 构建目标）
├── tests/
│   ├── ProtocolChecks/            # 跨平台协议检查（已迁移到 net10.0 + PureTune.Core）
│   ├── CoreChecks/                # 核心 / 本地曲库 / 更新服务 / BASS 播放 + CoreAudio Hog Mode 冒烟
│   ├── ScreenshotHarness/         # Avalonia Headless 截图与流程测试工具
│   └── PlaybackChecks/ UiChecks/ TaskbarChecks/   # 上游 Windows 专用检查（保留）
├── scripts/
│   ├── build-macos.sh / run-macos.sh / package-macos.sh
│   ├── build-native.sh / make-icon.swift / dotnet-env.sh
├── docs/
│   ├── README-Windows.md          # 上游 Windows 版 README 备份
│   └── screenshots-macos/         # macOS 版实际渲染截图
├── PureTune.sln
└── THIRD_PARTY_NOTICES.md
```

---

## 数据存储与隐私

所有用户数据仅保存在本机：
```text
~/Library/Application Support/PureTune/
├── settings.json        # 界面主题、均衡器、音质、音量、桌面歌词、快捷键、迷你窗口位置等设置
├── session.json         # 网易云登录 Cookie 会话
├── qq_cookie.txt        # QQ 音乐登录 Cookie
├── qq_profile.json      # QQ 音乐昵称/头像缓存
├── startup_cache.json   # 启动缓存
├── last_queue.json      # 上次播放队列（截取当前曲目附近最多 500 首）
├── recent_plays.json    # 最近播放记录（最多 200 首）
├── local_music.json     # 本地音乐文件路径
├── covers/              # 封面磁盘缓存与内嵌封面提取文件
├── updates/             # 应用内更新下载包、apply-update.sh 与安装日志
├── playlists/           # 歌单曲目缓存
└── logs/app.log         # 诊断日志（自动轮转，不记录 Cookie / Token 明文）
```
- 设置 `PURETUNE_DATA_DIR=/some/path` 可隔离测试或便携运行；
- 不包含任何遥测、统计或第三方上报；登录凭证只在本机使用；
- 退出时自动清理临时音频缓冲文件（默认位于系统临时目录下的 `PureTune/`）。

---

## macOS 版已知限制
- **未登录时**：网易云部分曲目 / 高音质以及 QQ 音乐歌单详情、VIP 曲目需要登录对应平台账号；未登录播放受限曲目时会提示并引导扫码。
- **QQ 音乐**：当前登录态依赖二维码轮换或 Cookie，平台接口策略可能随时调整；若二维码登录失败，可使用设置/登录弹窗里的「Cookie」方式。
- **独占输出**：CoreAudio Hog Mode 保证其他应用无法同时使用该输出设备，但 BASS 仍可经 CoreAudio 进行共享管线/采样率适配，不承诺绕过系统混音的 bit-perfect 整数输出；释放独占时 CoreAudio 会重置共享流，因此应用会延迟到暂停淡出结束后再释放，恢复播放时自动重连并重新独占。
- **Dock 缩略图**：macOS 不提供在 Dock 悬停预览中添加自定义按钮的公开 API，已用 Dock 右键菜单 + 菜单栏 + 正在播放替代；Dock 菜单在开启「辅助功能 → 显示器 → 将窗口最小化至应用程序图标」等系统设置下始终可用。
- **自动更新**：一键自动替换仅在从 `PureTune Mac.app` 运行且应用所在目录可写时生效；若从 DMG 直接运行（App Translocation）或从源码 `dotnet run` 运行，会提示并打开下载的更新包供手动拖入「应用程序」。未签名的 ad-hoc 版本更新后首次打开仍可能需在「隐私与安全性」放行；要求 Release 资产命名为 `PureTune-Mac-v<版本>-arm64.dmg`（Intel 为 `PureTune-Mac-v<版本>-x64.dmg`）。
- **Intel 构建**：`ARCH=x64 ./scripts/package-macos.sh` 会尝试构建 x64 `.app`/DMG；Swift 原生桥接库需要可用的 x86_64 Swift 工具链（部分仅安装 Command Line Tools 的 Intel 环境可能需完整 Xcode），BASS dylib 本身为 universal。
- **未移植项**：DirectX/全屏游戏遮挡自动低功耗与工作集裁剪。其余上游 Windows 功能均已找到 macOS 等价实现或替代交互。
- 首次访问网络或媒体键时，macOS 可能弹出系统权限提示（如网络、自动化/媒体控制），请按系统提示允许。

---

## 第三方组件与许可

- 本项目沿用上游源代码的 **MIT License**（见 [`LICENSE`](LICENSE)，Copyright © 2026 i-han9）。
- **BASS / BASSmix / BASSFLAC**（© Un4seen Developments Ltd.，https://www.un4seen.com/）：本项目使用其 macOS 官方动态库（`libbass.dylib`、`libbassmix.dylib`、`libbassflac.dylib`），**仅限免费、非商业用途**；商业使用须向 Un4seen Developments 购买授权。MIT 许可不涵盖 BASS 原生库。
- **Avalonia**（MIT）、**ManagedBass / ManagedBass.Mix**（MIT）、**QRCoder**（MIT）、**.NET 10**（MIT）。
- 详见 [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md)。

### 免责声明（摘录自上游，务必阅读）
1. 本项目为个人学习与开源交流项目，免费、非商业，不提供 VIP 破解、加密音频解密、付费内容绕过或第三方音源劫持；所有受版权保护的音频、歌词、封面与歌单数据均由用户通过本人合法账号直接访问官方接口获取，本项目不托管、不存储、不分发任何版权内容。
2. 请使用本人合法账号并遵守所在地区法律法规及网易云音乐、QQ 音乐的用户协议；因使用本项目产生的一切后果由使用者自行承担。
3. 软件中出现的第三方平台名称与标识仅用于区分音源，其商标与知识产权归各自权利人所有；本项目与网易云音乐、QQ 音乐无任何官方关联。
4. 完整条款请见 [`docs/README-Windows.md`](docs/README-Windows.md) 中的免责声明章节（与上游保持一致）。

---

## 致谢

- 感谢上游作者 **[i-han9](https://github.com/i-han9/PureTune)** 及贡献者（包括 PR #12 的 @ShenFengDev）完成 PureTune 的协议、音频引擎与界面设计，本 macOS 版直接复用了其核心代码与产品思路；
- 感谢 **Un4seen Developments** 提供 BASS 音频引擎、**Avalonia** 提供跨平台原生界面框架；
- 上游交流群：`1137872891`（QQ 群）；macOS 适配相关问题请优先在本仓库提交 Issue。
