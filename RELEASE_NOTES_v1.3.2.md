# PureTune for Mac v1.3.2 (arm64)

## 品牌与文件更名
- 应用名称统一为 **PureTune for Mac**：窗口标题、侧边栏品牌、设置侧栏、关于页、菜单栏图标菜单、系统「正在播放」空闲信息、桌面歌词窗口标题。
- 应用包：`PureTune for Mac.app`（`/Applications/PureTune for Mac.app`）。
- 安装镜像：`PureTune-for-Mac-v1.3.2-arm64.dmg`。
- 源码工程：`PureTuneForMac/PureTuneForMac.csproj`（原 `PureTune.Mac/PureTune.Mac.csproj`），解决方案、脚本、测试引用与文档同步更新。
- GitHub 仓库：`Demiannnn0417/PureTune-for-Mac`（原 `puretune`，旧链接由 GitHub 自动重定向）。
- 保留用户数据目录 `~/Library/Application Support/PureTune/` 与 Bundle ID `com.puretune.mac`，原登录状态、设置、缓存和队列无缝继承。

## 更新相关
- 应用内更新检查与下载指向新仓库 `PureTune-for-Mac`，自动识别 `PureTune-for-Mac-v<版本>-arm64.dmg` 资产命名。
- 更新安装助手支持任意 `PureTune*.app` 包名，可正确替换 `PureTune for Mac.app`。
- 保留国内加速镜像回退（gh-proxy / ghfast / ghproxy.net）与 `.sha256` 伴随校验。

## 包含 v1.3.1 的修复
- 修复虚拟化歌曲列表滚动/筛选重建时 `NullReferenceException` 导致的闪退。
- 队列与统计列表空值保护、UI 线程异常恢复提示、玻璃快照延迟释放、筛选防抖。
- 网易云 / QQ 音乐切换严格 50% / 50% 等分。
- 横向卡片翻页按钮、最小窗口播放栏适配、新歌速递自适应换行、设置弹窗留白与输出设备去重。
