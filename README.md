# MVLC 分屏/多屏播放器

**中文** | [English](README.en.md)

一屏同时播放多路视频的多屏播放器，提供 **Windows 桌面版** 和 **Android 版** 两个版本，源码在同一个仓库里：

| 版本 | 技术栈 | 平台 | 源码位置 | 安装包 |
| --- | --- | --- | --- | --- |
| **Windows 桌面版 v1.6** | C# / .NET 8 / WPF + mpv | Windows 10 / 11 x64 | 仓库根目录 | [MVLC-v1.6-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.6/MVLC-v1.6-win-x64.zip) |
| **Android 版 v1.0.0** | Kotlin + Media3 / ExoPlayer 1.5.1 | Android 8.0+（API 26） | [`android/`](android/) | [MVLC-v1.0.0-android.apk](https://github.com/yiayiz/MVLC/releases/download/android-v1.0.0/MVLC-v1.0.0-android.apk) |

两个版本各自独立：桌面版每格一个 mpv 进程，适合大屏监控/多路同看；Android 版原生 ExoPlayer 多窗格，针对折叠屏和触屏手势做了适配。详细说明见 [Windows 桌面版](#windows-桌面版) 与 [Android 版说明](android/README.md)。

## 功能对比

| 功能 | Windows 桌面版 v1.6 | Android 版 v1.0.0 |
| --- | --- | --- |
| 同时播放路数 | 最多 12 格（10 种预置布局） | 最多 9 格（28 种预设布局 + 自动布局） |
| 播放内核 | mpv（独立进程，硬解） | Media3 / ExoPlayer（硬解优先） |
| 自动布局 | 手动选布局 | 按视频横竖比例与屏幕尺寸自动评分选最优排布 |
| 折叠屏适配 | — | 监听 FoldingFeature，展开/折叠自动重排 |
| 拖拽分隔条 / 双击均分 | — | 支持 |
| 布局保存 / 自动恢复 | 预置布局 | 上次自定义布局、上次预设、命名保存「我的布局」 |
| 本地文件 | 文件浏览器（列表/缩略图视图、搜索） | MediaStore 列表 + 系统文件选择器（SAF） |
| 网络位置 | SMB / WebDAV（密码 DPAPI 加密） | SMB（smbj）/ WebDAV（Basic + 自签名 HTTPS） |
| 网络地址 | m3u8 / HLS | http(s)、m3u8(HLS)、mpd(DASH)、m3u 频道列表 |
| 收藏 | 收藏夹分组、拖到收藏夹收藏 | 收藏标签页，跨来源、记住服务器凭据 |
| 预览图 | 九宫格大图（ffmpeg 生成）+ 小缩略图 + 空格预览面板（缩放/平移） | 首次播放后自动截取首帧（最长边 480px） |
| 倍速 | Z / C / X 热键，每格独立 | 0.25x–4x，全部倍速，长按临时 2x |
| 字幕 | mpv 字幕（GB18030 编码兼容） | 内嵌字幕 + 外挂字幕（SRT/ASS/VTT） |
| 音轨切换 | 右键菜单 | 窗格「音轨/字幕」对话框 |
| 画面比例 | 右键菜单 | 适应 / 填充 / 拉伸 |
| 手势 | — | 单击显隐控制条、双击播放暂停、长按 2x、左右滑快进快退 ±90s、左半屏亮度、右半屏音量、窗格锁定 |
| 声音模式 | 全局静音 / 还原（Ctrl+R / Ctrl+T） | 全部有声 / 仅当前窗格 / 全部静音 |
| 记忆播放进度 | 支持 | 支持（>3 秒） |
| 循环播放 | 支持 | 支持 |
| 截图 | S 键 | — |
| 局部放大 | Ctrl+左键框选放大、拖动平移、Ctrl+右键还原 | — |
| 每格播放列表 | 支持（F4） | — |
| 拖放 / 格子间拖动 | 支持（Ctrl 复制） | — |
| 最前端方式 | 不使用 / 总在最前端 / 播放时 / 全屏时 | — |
| 老板键 / 托盘 | Ctrl+L 静音暂停并缩到托盘 | — |
| 启动密码 | 支持 | — |
| 深色 / 浅色皮肤 | 支持 | 深色主题 |
| 多实例 | 支持（Ctrl+N，配置共享） | — |
| 快捷键自定义 | 支持 | — |
| 屏幕方向 | — | 跟随陀螺仪 / 锁定竖屏 / 锁定横屏 |
| 保持屏幕常亮 | — | 支持 |
| 画中画 / 投屏 / 录制 | — | 未实现 |

## Windows 桌面版

Windows 桌面多屏播放器：一个窗口同时播放多路视频，每个格子独立 mpv 进程，支持拖放、每格播放列表、倍速热键、文件浏览器（SMB / WebDAV 网络位置与缩略图）、收藏夹分组、局部放大、右键菜单、最前端方式、启动密码、多实例、深色/浅色皮肤。

![MVLC 多屏播放器](docs/images/mvlc.png)

### 下载（绿色版）

前往 [Releases](../../releases/tag/v1.6) 下载 `MVLC-v1.6-win-x64.zip`：

1. 解压到任意文件夹。
2. 双击 `MVLC.exe` 即可运行（目标机器需安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)）。
3. 需要 Windows 10 / 11 x64。

### 配置与数据

- 配置目录：`%AppData%\MVLC\`（所有实例、所有版本共享；若该目录不可写则回退到程序目录下的 `config\`）
  - `settings.json` 配置（多实例自动同步）
  - `favorites.json` 收藏夹分组
  - `network.json` 网络位置（SMB / WebDAV，密码用 Windows DPAPI 加密保存）
  - `tmp\` 九宫格生成时的临时帧目录（自动清理）
  - `lock.dat` 启动密码哈希（删除即可重置密码，默认不存在即不启用密码）
  - `logs\` 程序日志与每格 mpv 日志
  - `mpv-input.conf` mpv 鼠标绑定（单击选中格子、双击播放/暂停、右键菜单、滚轮调音量）

### 快捷键（均可在 设置 → 快捷键 中自定义）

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

### 预览图 / 缩略图（`_previewimg`）

- 视频所在目录下的隐藏文件夹 `_previewimg`（旧目录 `_九宫格` 只读兼容）：
  - `视频文件名.jpg`：九宫格大图（3×3、2px 深灰缝、JPEG q3）。FolderDeck 等程序生成的直接展示；没有时在文件列表选中视频按空格现场生成（需要 ffmpeg，可在 设置 → 插件 中指定路径 / 自动检测 / 调整截图比例）。
  - `视频文件名.mini.jpg`：列表 / 缩略图视图用的小图（384 宽）。播放视频时自动截取，生成九宫格时顺带导出。
  - `index.json`：源文件 ↔ 图片 ↔ 大小 ↔ 修改时间索引（原子写入）。
- 不做后台预生成；`_previewimg` / `_九宫格` 默认在文件列表隐藏（设置 → 插件 可关闭隐藏）。
- 空格预览面板浮在视频格子区域上方（左侧文件列表保持可见）：默认适应高度，工具栏有「适应宽度」「适应高度」、缩放拖动条（10%–200%）和 50% / 75% / 100% / 125% / 150% / 200% 快捷比例；Ctrl+滚轮以鼠标为中心缩放；按住标题栏（或未放大时的图片区域）拖动移动面板，放大后按住图片拖动平移；双击在 100% 与适应高度之间切换；空格或 Esc 收起。
- 视频目录不可写（没有权限）时，九宫格和小缩略图自动改存到配置目录的 `gridcache` 下，不需要管理员运行。

### 布局

竖屏优先排列：3 竖屏、4 竖屏、5 竖屏、8 竖屏、4 横屏、6 横屏（3×2）、9 横屏（3×3）、12 横屏（3×4）、4 竖屏双层 + 2 横屏、2 竖屏 + 2 横屏。

## Android 版

Android 原生多窗格视频播放器：一屏最多 9 个窗格同时播放，每格独立 ExoPlayer；支持 WebDAV / SMB / HTTP(S) / m3u8(HLS) / DASH / 本地文件，倍速、字幕、音轨、画面比例、收藏、自动预览图，分隔条可拖拽，布局可保存并自动恢复，针对折叠屏（vivo X Fold 5 等）做了自动布局适配。

- 应用名：MVLC，包名 `com.fang.multiplay`，版本 1.0.0（versionCode 1）
- 最低 Android 8.0（API 26），目标 SDK 35（Android 15）
- 安装包：[MVLC-v1.0.0-android.apk](https://github.com/yiayiz/MVLC/releases/download/android-v1.0.0/MVLC-v1.0.0-android.apk)（约 8.6 MB，已签名）

完整功能、使用说明、手势、设置与已知限制见 **[android/README.md](android/README.md)**。

## 目录结构

```
MVLC\                      仓库根目录
  MVLC.csproj              Windows 桌面版工程
  App.xaml(.cs)            启动入口：OLE 初始化、Job Object、主题、配置加载
  MainWindow.xaml(.cs)     主窗口：工具栏、布局网格、快捷键、托盘、老板键、全局静音、右键菜单、最前方式
  Models\                  布局定义与 10 种预置布局、媒体条目
  Mpv\                     mpv 子进程 + 命名管道 IPC 客户端
  Controls\                视频格子（MpvHost / VideoCellControl）、文件浏览器、播放列表、布局预览、空格预览面板（PreviewPanel）
  Views\                   设置窗口、悬浮操作栏、漂浮标题、框选放大选框、网络位置对话框、输入对话框
  Services\                配置、收藏夹、网络位置（SMB/WebDAV）、九宫格预览（GridPreviewService）、小缩略图（PreviewService）、密码、主题、快捷键、托盘、拖放、日志
  Themes\                  Controls.xaml（样式）+ Dark.xaml / Light.xaml（调色板）
  third_party\mpv\         mpv 运行时（mpv.exe 不随源码仓库分发，见下方说明）
  CHANGELOG.md             桌面版版本记录（内嵌到程序，设置 → 版本记录 显示）
  build.ps1                桌面版发布脚本
  docs\images\             界面截图
  android\                 Android 版完整工程（见 android/README.md）
    app\src\main\java\com\fang\multiplay\
    app\src\test\          26 个单元/冒烟/功能/集成测试
    app\build.gradle.kts
    CHANGELOG.md           Android 版版本记录
    README.md / README.en.md
```

> 桌面版发布输出默认写到仓库同级的 `..\EXE\v<版本>\` 目录（不提交到仓库）。

## 构建与发布

### Windows 桌面版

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

版本规则：版本号在 `Services/AppInfo.cs` 的 `Version` 常量中维护，从 1.0 开始，每次改动 +0.1；每次发版在 `CHANGELOG.md` 顶部新增 `## 版本号` 段落；发布到 `EXE\v<版本>\`，旧版本目录保留不覆盖。

### Android 版

需要 JDK 17、Android SDK 35（build-tools 35.0.0）和 Gradle 8.9（Android Gradle Plugin 8.7.3、Kotlin 2.0.21）。用 Android Studio 打开 `android/` 目录，或命令行：

```bash
cd android
gradle :app:assembleRelease      # 输出 app/build/outputs/apk/release/app-release.apk
gradle :app:testDebugUnitTest    # 运行 26 个测试
```

SDK 路径通过 `ANDROID_HOME` 或 `android/local.properties`（不入库）配置。release 目前复用 `app/debug.keystore` 签名（仅用于自用安装）。详见 [android/README.md](android/README.md)。

## 致谢

- [mpv](https://github.com/mpv-player/mpv)（GPLv2+）：桌面版视频播放核心，详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)
- [AndroidX Media3 / ExoPlayer](https://github.com/androidx/media)（Apache-2.0）：Android 版播放核心
- [smbj](https://github.com/hierynomus/smbj)（Apache-2.0）、[OkHttp](https://square.github.io/okhttp/)（Apache-2.0）：Android 版 SMB / HTTP 客户端

## 许可证

[MIT](LICENSE)
