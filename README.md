# MVLC 多屏播放器

**中文** | [English](README.en.md)

Windows 桌面多屏播放器：一个窗口同时播放多路视频，每个格子独立 mpv 进程，支持拖放、每格播放列表、倍速热键、文件浏览器（SMB / WebDAV 网络位置与缩略图）、收藏夹分组、局部放大、右键菜单、最前端方式、启动密码、多实例、深色/浅色皮肤。

![MVLC 多屏播放器](docs/images/mvlc.png)

## 下载（绿色版）

前往 [Releases](../../releases/latest) 下载 `MVLC-v1.6-win-x64.zip`：

1. 解压到任意文件夹。
2. 双击 `MVLC.exe` 即可运行（目标机器需安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)）。
3. 需要 Windows 10 / 11 x64。

## 目录结构

```
MVLC\                    仓库根目录（源码）
  MVLC.csproj
  App.xaml(.cs)          启动入口：OLE 初始化、Job Object、主题、配置加载
  MainWindow.xaml(.cs)   主窗口：工具栏、布局网格、快捷键、托盘、老板键、全局静音、右键菜单、最前端方式
  Models\                布局定义与 10 种预置布局、媒体条目
  Mpv\                   mpv 子进程 + 命名管道 IPC 客户端
  Controls\              视频格子（MpvHost / VideoCellControl）、文件浏览器、播放列表、布局预览、空格预览面板（PreviewPanel）
  Views\                 设置窗口、悬浮操作栏、漂浮标题、框选放大选框、网络位置对话框、输入对话框
  Services\              配置、收藏夹、网络位置（SMB/WebDAV）、九宫格预览（GridPreviewService）、小缩略图（PreviewService）、密码、主题、快捷键、托盘、拖放、日志
  Themes\                Controls.xaml（样式）+ Dark.xaml / Light.xaml（调色板）
  third_party\mpv\       mpv 运行时（mpv.exe 不随源码仓库分发，见下方说明）
  CHANGELOG.md           版本记录（内嵌到程序，设置 → 版本记录 显示）
  build.ps1              发布脚本
  docs\images\           界面截图
```

> 发布输出默认写到仓库同级的 `..\EXE\v<版本>\` 目录（不提交到仓库）。

## 构建与发布

需要 .NET 8 SDK（Windows）。

> 源码仓库不包含 `third_party\mpv\mpv.exe`（约 120MB，超过 GitHub 单文件限制）。从源码构建前，请下载 mpv Windows 构建（如 [mpv-player-windows](https://github.com/zhongfly/mpv-winbuild/releases) 或 [shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake/releases)），把 `mpv.exe` 放到 `third_party\mpv\mpv.exe`，`mpv\fonts.conf` 已在仓库中。

```powershell
# 开发构建（输出到 bin\Release\net8.0-windows）
dotnet build MVLC.csproj -c Release

# 发布某个版本到 ..\EXE\v<版本>（版本号取自 Services\AppInfo.cs）
powershell -ExecutionPolicy Bypass -File build.ps1
powershell -ExecutionPolicy Bypass -File build.ps1 -Version 1.6 -Force
```

发布目录自带 `mpv\mpv.exe`，整个 `v1.6` 文件夹可直接拷贝运行（目标机器需安装 .NET 8 Desktop Runtime）。

## 版本规则

- 版本号在 `Services/AppInfo.cs` 的 `Version` 常量中维护，从 1.0 开始，每次改动 +0.1。
- 每次发版在 `CHANGELOG.md` 顶部新增 `## 版本号` 段落，程序内「设置 → 版本记录」会按新到旧展示。
- 发布到 `EXE\v<版本>\`，旧版本目录保留不覆盖。

## 配置与数据

- 配置目录：`%AppData%\MVLC\`（所有实例、所有版本共享；若该目录不可写则回退到程序目录下的 `config\`）
  - `settings.json` 配置（多实例自动同步）
  - `favorites.json` 收藏夹分组
  - `network.json` 网络位置（SMB / WebDAV，密码用 Windows DPAPI 加密保存）
  - `tmp\` 九宫格生成时的临时帧目录（自动清理）
  - `lock.dat` 启动密码哈希（删除即可重置密码，默认不存在即不启用密码）
  - `logs\` 程序日志与每格 mpv 日志
  - `mpv-input.conf` mpv 鼠标绑定（单击选中格子、双击播放/暂停、右键菜单、滚轮调音量）

## 快捷键（均可在 设置 → 快捷键 中自定义）

| 按键 | 功能 |
|---|---|
| 空格 | 鼠标在格子上：播放 / 暂停；文件列表或播放列表选中文件：打开 / 收起预览面板 |
| 双击画面 | 播放 / 暂停（该格子） |
| 单击画面 | 选中该格子为当前格子 |
| Z / C / X | 减速 / 加速 / 还原 1.0x |
| ← / → | 快退 / 快进 5 秒（Ctrl 为 30 秒） |
| ↑ / ↓ / 滚轮 | 音量 +5 / -5 |
| M | 静音 |
| PageUp / PageDown | 上一个 / 下一个 |
| F / F11 / Esc | 放大单格 / 全屏 / 退出放大或全屏 |
| F3 / F4 | 文件浏览器 / 播放列表 |
| S | 截图 |
| Ctrl+O / Ctrl+N | 打开文件 / 新实例 |
| Ctrl+R / Ctrl+T | 全局静音 / 还原全局音量 |
| Ctrl+L | 老板键：全部静音并暂停，缩到右下角托盘图标 |
| Ctrl+左键拖动 | 框选画面局部放大（放大后按住左键拖动平移） |
| Ctrl+右键 | 还原画面缩放 |
| 右键画面 | 格子右键菜单（播放、倍速、截图、收藏、打开文件/文件夹、关闭、退出等） |

## 预览图 / 缩略图（`_previewimg`）

- 视频所在目录下的隐藏文件夹 `_previewimg`（旧目录 `_九宫格` 只读兼容）：
  - `视频文件名.jpg`：九宫格大图（3×3、2px 深灰缝、JPEG q3）。FolderDeck 等程序生成的直接展示；没有时在文件列表选中视频按空格现场生成（需要 ffmpeg，可在 设置 → 插件 中指定路径 / 自动检测 / 调整截图比例）。
  - `视频文件名.mini.jpg`：列表 / 缩略图视图用的小图（384 宽）。播放视频时自动截取，生成九宫格时顺带导出。
  - `index.json`：源文件 ↔ 图片 ↔ 大小 ↔ 修改时间索引（原子写入）。
- 不做后台预生成；`_previewimg` / `_九宫格` 默认在文件列表隐藏（设置 → 插件 可关闭隐藏）。
- 空格预览面板浮在视频格子区域上方（左侧文件列表保持可见）：默认适应高度，工具栏有「适应宽度」「适应高度」、缩放拖动条（10%–200%）和 50% / 75% / 100% / 125% / 150% / 200% 快捷比例；Ctrl+滚轮以鼠标为中心缩放；按住标题栏（或未放大时的图片区域）拖动移动面板，放大后按住图片拖动平移；双击在 100% 与适应高度之间切换；空格或 Esc 收起。
- 视频目录不可写（没有权限）时，九宫格和小缩略图自动改存到配置目录的 `gridcache` 下，不需要管理员运行。

## 布局

竖屏优先排列：3 竖屏、4 竖屏、5 竖屏、8 竖屏、4 横屏、6 横屏（3×2）、9 横屏（3×3）、12 横屏（3×4）、4 竖屏双层 + 2 横屏、2 竖屏 + 2 横屏。

## 致谢

- [mpv](https://github.com/mpv-player/mpv)（GPLv2+）：视频播放核心，详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)

## 许可证

[MIT](LICENSE)
