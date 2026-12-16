# PureTune Mac v1.3.3 (arm64)

## 统一命名：PureTune Mac
- 项目正式定名为 **PureTune Mac**：比 `PureTune for Mac` 更简洁，适合作为 Dock 名称、应用包、仓库与镜像文件名，同时保留 PureTune 品牌与 Mac 平台标识。
- 应用包：`PureTune Mac.app`（`/Applications/PureTune Mac.app`）。
- 安装镜像：`PureTune-Mac-v1.3.3-arm64.dmg`。
- 源码工程：`PureTuneMac/PureTuneMac.csproj`；仓库：`Demiannnn0417/PureTune-Mac`。
- 保留 Bundle ID `com.puretune.mac` 与数据目录 `~/Library/Application Support/PureTune/`，设置、登录状态、缓存与播放队列无缝继承。

## 播放栏对齐修复
- 为播放栏滑块实现紧凑的水平滑块模板，修复默认 Fluent 模板在受限高度下导致的进度条/音量条滑块被底部裁切、轨道与时间文本错位问题。
- 左侧封面/歌曲信息、中间播放控制与进度区、右侧音质/音量/队列三列整体垂直居中对齐。
- 中间进度区与播放控制严格位于悬浮播放栏水平中心，左右列等宽对称。

## 点击封面进入歌词页 + 切换动画
- 底部播放栏专辑封面变为可点击入口：悬停显示歌词图标，点击直接进入沉浸歌词页；原歌词按钮、快捷键与菜单栏入口保留。
- 进入歌词页：340ms 淡入 + 轻微上移 + 缩放回弹（cubic ease-out）。
- 收起歌词页：220ms 淡出 + 下移 + 微缩（cubic ease-in）；快速重复打开/关闭时按代次取消旧动画，不残留图层。

## 包含之前的修复
- 包含 v1.3.2 品牌升级、v1.3.1 闪退/页面/更新下载加速修复。
