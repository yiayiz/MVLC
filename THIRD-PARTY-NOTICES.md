# 第三方组件说明

## mpv

- 项目：https://github.com/mpv-player/mpv
- 用途：MVLC 的每个视频格子通过独立 `mpv.exe` 子进程播放视频（命名管道 IPC 控制）
- 许可证：GPLv2+（详见 https://github.com/mpv-player/mpv/blob/master/Copyright）
- 分发方式：Release 压缩包内附带 `mpv\mpv.exe` 及其 `mpv\fonts.conf`；源码仓库不包含 `mpv.exe`（文件超过 GitHub 单文件限制），从源码构建前请自行下载 mpv Windows 构建并放到 `third_party\mpv\mpv.exe`。

## .NET

- 项目：https://github.com/dotnet/runtime
- 许可证：MIT
