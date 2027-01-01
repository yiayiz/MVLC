# MVLC Multi-Screen Player

[![windows](https://img.shields.io/github/v/release/yiayiz/MVLC?label=windows&sort=semver)](https://github.com/yiayiz/MVLC/releases) [![android](https://img.shields.io/github/v/release/yiayiz/MVLC?label=android&filter=android-*)](https://github.com/yiayiz/MVLC/releases) [![license](https://img.shields.io/github/license/yiayiz/MVLC?label=license)](LICENSE) [![downloads](https://img.shields.io/github/downloads/yiayiz/MVLC/total?label=downloads)](https://github.com/yiayiz/MVLC/releases) ![platform](https://img.shields.io/badge/platform-Windows%20%7C%20Android-blue) ![language](https://img.shields.io/badge/language-C%23%2054.6%25%20%7C%20Kotlin%2045.2%25-blue) [![code size](https://img.shields.io/github/languages/code-size/yiayiz/MVLC?label=code%20size)](https://github.com/yiayiz/MVLC) [![last commit](https://img.shields.io/github/last-commit/yiayiz/MVLC?label=last%20commit)](https://github.com/yiayiz/MVLC/commits/main)

**English** | [中文](README.zh-CN.md)

A multi-screen video player that plays several videos on one screen at once, available as a **Windows desktop version** and an **Android version**, both in this repository:

| Version | Tech stack | Platform | Source | Installer |
| --- | --- | --- | --- | --- |
| **Windows desktop v1.9** | C# / .NET 8 / WPF + mpv | Windows 10 / 11 x64 | Repository root | [MVLC-v1.9-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.9/MVLC-v1.9-win-x64.zip) |
| **Android v1.1.0** | Kotlin + Media3 / ExoPlayer 1.5.1 | Android 8.0+ (API 26) | [`android/`](android/) | [MVLC-v1.1.0-android.apk](https://github.com/yiayiz/MVLC/releases/download/android-v1.1.0/MVLC-v1.1.0-android.apk) |

The two versions are independent: the desktop version runs one mpv process per cell and suits large-screen monitoring and multi-stream viewing; the Android version uses native ExoPlayer panes with foldable-screen support and touch gestures. See [Windows desktop](#windows-desktop) below and the [Android README](android/README.md) for details.

## Feature comparison

| Feature | Windows desktop v1.9 | Android v1.1.0 |
| --- | --- | --- |
| Simultaneous streams | Up to 12 cells (11 preset layouts) | Up to 9 panes (27 preset layouts + auto layout) |
| Playback core | mpv (separate process, hardware decoding) | Media3 / ExoPlayer (hardware decoding preferred) |
| Auto layout | Manual layout selection | Scores arrangements by video aspect ratio and screen size |
| Foldable support | — | Listens to FoldingFeature, re-lays out on fold/unfold |
| Draggable splitters / double-tap to even out | — | Supported |
| Layout save / auto restore | Preset layouts | Last custom layout, last preset, named "My layouts" |
| Local files | File browser (list/thumbnail views, search) | Thumbnail wall / list views (switchable), MediaStore + system file picker (SAF) |
| Network locations | SMB / WebDAV (passwords encrypted with DPAPI) | SMB (smbj) / WebDAV (Basic + self-signed HTTPS, passwords encrypted with Keystore) |
| Network URLs | m3u8 / HLS | http(s), m3u8 (HLS), mpd (DASH), m3u channel lists |
| Large directory handling | Background loading + batched thumbnail lookup + list virtualization (500+ files stay responsive) | Background loading + lazy thumbnails (2 concurrent) + list/grid virtualization |
| Favorites | Favorite groups, drag onto a group | Favorite groups (create/rename/delete/move) |
| Previews | 3×3 grid previews (ffmpeg) + small thumbnails + space preview panel (zoom/pan) | Thumbnail wall: generated locally, on demand for remote files (SMB/WebDAV/HTTP random access), first frame captured during playback |
| Playlist | Per-cell playlist | Global playlist: auto-play next, switch/swap between panes |
| Speed | Z / C / X hotkeys, per cell | 0.25x–4x, speed for all, long-press for temporary 2x |
| Subtitles | mpv subtitles (GB18030 encoding supported) | Embedded subtitles + external subtitles (SRT/ASS/VTT, GBK/UTF-8 auto-detected), same-name subtitle auto-load, subtitle size |
| Audio tracks | Context menu | Pane "Audio / Subtitles" dialog |
| Aspect ratio | Context menu | Fit / fill / stretch |
| Gestures | — | Tap to toggle controls, double-tap play/pause, long-press 2x, swipe to seek ±90 s, left-half brightness, right-half volume, pane lock |
| Audio modes | Global mute / restore (Ctrl+R / Ctrl+T) | All audible / active pane only / all muted; audio focus and headphone unplug auto-pause |
| Resume position | Supported | Supported (>3 s), list shows progress and play count |
| Loop | Supported | Supported |
| Screenshot | S key | Pane menu screenshot (saved to Pictures/MVLC) |
| Region zoom | Ctrl+left-drag to zoom, drag to pan, Ctrl+right-click to reset | — |
| Drag & drop / drag between cells | Supported (Ctrl to copy) | Pane menu swap panes |
| Always-on-top modes | Off / always / while playing / fullscreen | — |
| Boss key / close behavior | Ctrl+L mutes, pauses and minimizes to tray; close button can minimize to taskbar (default), minimize to tray, or exit (falls back to minimizing to the taskbar when the tray icon cannot be registered) | — |
| Startup password | Supported | App lock (4-digit PIN, configurable lock timeout) |
| Dark / light skins | Supported | Dark / light / follow system |
| Multiple instances | Supported (Ctrl+N, shared config) | — |
| Customizable hotkeys | Supported | — |
| Screen orientation | — | Follow sensor / lock portrait / lock landscape |
| Keep screen on | — | Supported |
| Picture-in-picture / background play | — | Supported (single pane + Home enters PiP; background play optional) |
| Sort / search | Search, show all files | Sort by name/date/size (asc/desc), search current list |
| Backup / logs | Config files | Export/import backup (JSON), export logs, crash log |
| Casting / recording | — | Not implemented |

## Windows desktop

A Windows desktop multi-screen player: play multiple videos in one window, each cell running its own mpv process. Supports drag & drop, per-cell playlists, speed hotkeys, a file browser (SMB / WebDAV network locations and thumbnails), favorite groups, zoom, context menus, always-on-top modes, a startup password, multiple instances, and dark/light skins.

![MVLC](docs/images/mvlc.png)

### Download (portable)

Go to [Releases](../../releases/tag/v1.9) and download `MVLC-v1.9-win-x64.zip`:

1. Extract to any folder.
2. Double-click `MVLC.exe` to run (the target machine needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)).
3. Requires Windows 10 / 11 x64.

### Configuration and data

- Config folder: `%AppData%\MVLC\` (shared by all instances and versions; falls back to `config\` in the program folder if not writable — in that portable mode a fresh version folder inherits the config of the newest sibling version folder, e.g. `..\v1.7\config`, on first start)
  - `settings.json` settings (auto-synced across instances)
  - `favorites.json` favorite groups
  - `network.json` network locations (SMB / WebDAV, passwords encrypted with Windows DPAPI)
  - `tmp\` temporary frames for grid preview generation (auto-cleaned)
  - `lock.dat` startup password hash (delete to reset the password; no file means no password)
  - `logs\` app logs (set `MVLC_MPV_LOG=1` to also write per-cell mpv logs when diagnosing)
  - `mpv-input.conf` mpv mouse bindings (click to select a cell, double-click to play/pause, context menu, wheel for volume)

### Hotkeys (all customizable in Settings → Hotkeys)

| Key | Action |
|---|---|
| Space | Mouse over a cell: play / pause; file or playlist item selected: open / close the preview panel |
| Double-click video | Play / pause (that cell) |
| Click video | Select that cell as the current cell |
| Z / C / X | Slower / faster / reset to 1.0x |
| G / T | Stop playback (keeps the playlist; Space resumes) / close current video (clears the cell, same as the bottom-right ×) |
| ← / → | Seek back / forward 5 seconds (Ctrl for 30 seconds) |
| ↑ / ↓ / wheel | Volume +5 / -5 |
| M | Mute |
| PageUp / PageDown | Previous / next |
| F / F11 / Esc | Zoom single cell / fullscreen / exit zoom or fullscreen |
| F3 / F4 | File browser / playlist |
| S | Screenshot |
| Ctrl+O / Ctrl+N | Open file / new instance |
| Ctrl+R / Ctrl+T | Global mute / restore global volume |
| Ctrl+L | Boss key: mute and pause everything, minimize to the tray icon |
| Ctrl+left-drag | Select a region to zoom (drag with left button to pan while zoomed) |
| Ctrl+right-click | Reset zoom |
| Right-click video | Cell context menu (play, speed, screenshot, favorite, open file/folder, close, exit, etc.) |

### Preview images / thumbnails (`_previewimg`)

- Hidden folder `_previewimg` in the video's directory (legacy `_九宫格` folder is read-only compatible):
  - `<video name>.jpg`: 3x3 grid preview (3×3, 2px dark gray gaps, JPEG q3). Shown directly if generated by FolderDeck etc.; otherwise generated on demand when a video is selected in the file list and Space is pressed (requires ffmpeg; path can be set / auto-detected / screenshot ratio adjusted in Settings → Plugins).
  - `<video name>.mini.jpg`: small thumbnail for list / thumbnail views (384 px wide). Captured automatically during playback and exported when generating the grid preview.
  - `index.json`: source file ↔ image ↔ size ↔ modified time index (atomic writes).
- No background pre-generation; `_previewimg` / `_九宫格` are hidden in the file list by default (can be disabled in Settings → Plugins).
- The space preview panel floats above the video cells (the file list on the left stays visible): fits height by default; the toolbar has "Fit width" / "Fit height", a zoom slider (10%–200%) and 50% / 75% / 100% / 125% / 150% / 200% presets; Ctrl+wheel zooms around the mouse; drag the title bar (or the image area when not zoomed) to move the panel, drag the image to pan when zoomed; double-click toggles between 100% and fit height; Space or Esc closes it.
- If the video directory is not writable, grid previews and thumbnails are stored under `gridcache` in the config folder instead — no administrator rights needed.

### Layouts

Single, then portrait-first arrangement: 3 portrait, 4 portrait, 5 portrait, 8 portrait, 4 landscape, 6 landscape (3×2), 9 landscape (3×3), 12 landscape (3×4), 4 portrait double-layer + 2 landscape, 2 portrait + 2 landscape (11 preset layouts in total).

### Large directory optimization (v1.7)

- Directory listing and thumbnail resolution run on background threads; "Loading…" is shown while loading and the UI no longer freezes.
- Thumbnails are resolved per directory in one batch: `_previewimg` / `_九宫格` are listed once and `index.json` is read once per directory instead of 10+ network round trips per file (SMB large directories drop from 10+ round trips per file to 1–2 per directory).
- Thumbnail decoding runs in background batches; the file list and thumbnail view are virtualized (`VirtualizingWrapPanel`), creating containers only for visible items.
- Measured with a 600-file directory: worst UI response latency dropped from ~380 ms to under 20 ms.

### Multi-stream performance (v1.8)

- **Render GPU** (Settings → General → Render GPU): defaults to "Discrete GPU" — auto-detects an NVIDIA / AMD discrete GPU and passes it to mpv via `--d3d11-adapter`, falling back automatically when there is none; can also be set to "Auto (system default)" or "Integrated". With multiple streams the decoding/rendering moves off the integrated GPU, leaving it free for desktop composition, so multi-monitor and window movement stay smooth.
- **Memory / cache**: per-mpv cache is trimmed and split for local vs network sources (local 32MiB + 8MiB, network 64MiB + 16MiB, previously 128MiB + 48MiB); total memory for 12 streams roughly halves.
- **Decode threads**: each mpv's software decode thread count is limited by the number of visible cells so streams do not fight for threads.
- **Logging**: per-mpv debug log files are no longer written by default (they were a constant disk write with many streams); set the environment variable `MVLC_MPV_LOG=1` when diagnosing.
- **UI polling**: gesture/hover detection uses cached cell screen rects, lower refresh rates, a RenderTransform progress bar, filtered mpv property dispatch to the UI thread, and drop-target polling stops once the mpv child window is ready.
- **Process cleanup**: closing a cell / switching layouts / exiting lets mpv quit in the background (killed on timeout) and force-terminates all mpv children on exit; if MVLC crashes or is killed, the Job Object closes them automatically.
- 12 × 1080p measured: single-core CPU 316% → 145%, total memory 4.2 GB → 2.2 GB, GPU moved from integrated (3D ~80%) to discrete (~26%), average UI response latency 7.2 ms → 2.9 ms.

## Android

A native Android multi-pane video player: up to 9 panes at once, each with its own ExoPlayer; supports WebDAV / SMB / HTTP(S) / m3u8 (HLS) / DASH / local files, speed, subtitles, audio tracks, aspect ratio, favorite groups, thumbnail wall, playlist, screenshot, picture-in-picture, app lock and dark/light themes; splitters are draggable, layouts can be saved and restored automatically, and automatic layout is tuned for foldable phones.

- App name: MVLC, package `com.fang.multiplay`, version 1.1.0 (versionCode 2)
- Minimum Android 8.0 (API 26), target SDK 35 (Android 15)
- APK: [MVLC-v1.1.0-android.apk](https://github.com/yiayiz/MVLC/releases/download/android-v1.1.0/MVLC-v1.1.0-android.apk) (~8.6 MB, signed)

See **[android/README.md](android/README.md)** for the full feature list, usage, gestures, settings and known limitations.

## Version history

Full release notes are in [CHANGELOG.md](CHANGELOG.md); every installer is on the [Releases](../../releases) page. Versions are listed below in order (oldest to newest):

### Windows desktop

| Version | Highlights | Download |
| --- | --- | --- |
| [v1.0](https://github.com/yiayiz/MVLC/releases/tag/v1.0) | First release: 9 preset layouts, one mpv process per cell, drag & drop, per-cell playlists, speed hotkeys, global hotkeys, file browser, favorites, startup password, multiple instances, dark / light skins | [MVLC-v1.0-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.0/MVLC-v1.0-win-x64.zip) |
| [v1.1](https://github.com/yiayiz/MVLC/releases/tag/v1.1) | Hotkeys apply to the cell under the mouse; loop / replay when playback ends; adaptive overlay for narrow cells; new 9 / 12 landscape layouts; zoom region; per-cell context menu; always-on-top modes; SMB / WebDAV network locations; list / thumbnail views; favorite groups | [MVLC-v1.1-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.1/MVLC-v1.1-win-x64.zip) |
| [v1.2](https://github.com/yiayiz/MVLC/releases/tag/v1.2) | Fixed thumbnail generation failing on machines where the system temp folder is not writable | [MVLC-v1.2-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.2/MVLC-v1.2-win-x64.zip) |
| [v1.3](https://github.com/yiayiz/MVLC/releases/tag/v1.3) | Fixed context menu / double-click pause / wheel volume; SMB server-root share enumeration; single-screen layout; drag videos between cells (Ctrl copies); drag to favorites; play-count stats; preview thumbnails; auto-hiding overlay | [MVLC-v1.3-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.3/MVLC-v1.3-win-x64.zip) |
| [v1.4](https://github.com/yiayiz/MVLC/releases/tag/v1.4) | Reworked preview / thumbnail system (`_previewimg` 3×3 grid image + `.mini.jpg` + `index.json`); space preview panel; Settings → Plugins page (ffmpeg path, capture ratio) | [MVLC-v1.4-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.4/MVLC-v1.4-win-x64.zip) |
| [v1.5](https://github.com/yiayiz/MVLC/releases/tag/v1.5) | Grid previews fall back to the app cache folder when the video folder is not writable; reworked space preview panel (zoom, pan, quick ratios); fixed space-key behavior; F3 / F4 fix | [MVLC-v1.5-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.5/MVLC-v1.5-win-x64.zip) |
| [v1.6](https://github.com/yiayiz/MVLC/releases/tag/v1.6) | Slimmer floating overlay (48px); close to tray; GB18030 subtitle mojibake fix; full thumbnails for portrait videos | [MVLC-v1.6-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.6/MVLC-v1.6-win-x64.zip) |
| [v1.7](https://github.com/yiayiz/MVLC/releases/tag/v1.7) | File browser optimization for large folders: background loading, batched thumbnail parsing, list virtualization — SMB / local folders with 500+ files stay smooth | [MVLC-v1.7-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.7/MVLC-v1.7-win-x64.zip) |
| [v1.8](https://github.com/yiayiz/MVLC/releases/tag/v1.8) | Multi-stream performance overhaul (discrete GPU rendering, smaller caches, decode-thread limits, UI polling optimization); configurable close-button action (minimize to taskbar / tray / exit); all mpv processes cleaned up on exit; new T hotkey to close the current video; fixed network location list refresh | [MVLC-v1.8-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.8/MVLC-v1.8-win-x64.zip) |
| [v1.9](https://github.com/yiayiz/MVLC/releases/tag/v1.9) (latest) | Fixed: with close-to-tray / boss key, when the tray icon cannot be registered (e.g. running at low integrity level) the window disappeared with no tray icon and could not be restored; now falls back to minimizing to the taskbar; boss key restores from taskbar minimize | [MVLC-v1.9-win-x64.zip](https://github.com/yiayiz/MVLC/releases/download/v1.9/MVLC-v1.9-win-x64.zip) |

> Source code for v1.0–v1.5 is not in the repository history (history starts at v1.6); the Windows executables for those versions are available in Releases.

### Android

| Version | Highlights | Download |
| --- | --- | --- |
| [Android v1.0.0](https://github.com/yiayiz/MVLC/releases/tag/android-v1.0.0) | First release: up to 9 panes, automatic layout (27 preset layouts), foldable-screen support, gestures, sound modes, WebDAV / SMB / HLS / DASH sources, favorites, resume playback | [MVLC-v1.0.0-android.apk](https://github.com/yiayiz/MVLC/releases/download/android-v1.0.0/MVLC-v1.0.0-android.apk) |
| [Android v1.1.0](https://github.com/yiayiz/MVLC/releases/tag/android-v1.1.0) (latest) | Thumbnail wall, large-folder optimization, sort & search, playlist, favorite groups, screenshot, subtitle enhancements, dark / light themes, app lock, picture-in-picture, audio focus | [MVLC-v1.1.0-android.apk](https://github.com/yiayiz/MVLC/releases/download/android-v1.1.0/MVLC-v1.1.0-android.apk) |

## Repository layout

```
MVLC\                      Repository root
  MVLC.csproj              Windows desktop project
  App.xaml(.cs)            Entry point: OLE init, Job Object, theme, config loading
  MainWindow.xaml(.cs)     Main window: toolbar, layout grid, hotkeys, tray, boss key, global mute, context menus, always-on-top modes
  Models\                  Layout definitions with 11 presets, media items
  Mpv\                     mpv child process + named-pipe IPC client
  Controls\                Video cell (MpvHost / VideoCellControl), file browser, playlist, layout preview, space preview panel (PreviewPanel), virtualizing thumbnail panel (VirtualizingWrapPanel)
  Views\                   Settings window, floating action bar, floating title, zoom selection box, network location dialog, input dialog
  Services\                Config, favorites, network locations (SMB/WebDAV), 3x3 grid preview (GridPreviewService), small thumbnails (PreviewService), password, theme, hotkeys, tray, drag & drop, logging
  Themes\                  Controls.xaml (styles) + Dark.xaml / Light.xaml (palettes)
  third_party\mpv\         mpv runtime (mpv.exe is not distributed with the source repo, see below)
  CHANGELOG.md             Desktop version history (embedded in the app, shown in Settings → Version history)
  build.ps1                Desktop release script
  docs\images\             Screenshots
  android\                 Full Android project (see android/README.md)
    app\src\main\java\com\fang\multiplay\
    app\src\test\          37 unit/smoke/feature/integration tests
    app\build.gradle.kts
    CHANGELOG.md           Android version history
    README.md / README.zh-CN.md
```

> Desktop release output defaults to `..\EXE\v<version>\` next to the repository (not committed).

## Build and release

### Windows desktop

Requires the .NET 8 SDK (Windows).

> The source repository does not include `third_party\mpv\mpv.exe` (~120 MB, over GitHub's file size limit). Before building from source, download an mpv Windows build (e.g. [mpv-player-windows](https://github.com/zhongfly/mpv-winbuild/releases) or [shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake/releases)) and put `mpv.exe` at `third_party\mpv\mpv.exe`; `mpv\fonts.conf` is already in the repository.

```powershell
# Development build (outputs to bin\Release\net8.0-windows)
dotnet build MVLC.csproj -c Release

# Release a version to ..\EXE\v<version> (version comes from Services\AppInfo.cs)
powershell -ExecutionPolicy Bypass -File build.ps1
powershell -ExecutionPolicy Bypass -File build.ps1 -Version 1.9 -Force
```

The release folder includes `mpv\mpv.exe`; the whole `v1.9` folder can be copied and run directly (the target machine needs the .NET 8 Desktop Runtime).

Versioning rules: the version is maintained in the `Version` constant in `Services\AppInfo.cs`, starting at 1.0 and incremented by 0.1 for each change; each release adds a `## <version>` section at the top of `CHANGELOG.md`; releases go to `EXE\v<version>\` and older version folders are kept.

### Android

Requires JDK 17, Android SDK 35 (build-tools 35.0.0) and Gradle 8.9 (Android Gradle Plugin 8.7.3, Kotlin 2.0.21). Open the `android/` folder in Android Studio, or from the command line:

```bash
cd android
gradle :app:assembleRelease      # outputs app/build/outputs/apk/release/app-release.apk
gradle :app:testDebugUnitTest    # runs the 37 tests
```

Configure the SDK path through `ANDROID_HOME` or `android/local.properties` (not committed). The release build currently reuses `app/debug.keystore` for signing (personal installation only). See [android/README.md](android/README.md) for details.

## Credits

- [mpv](https://github.com/mpv-player/mpv) (GPLv2+): desktop playback core, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)
- [AndroidX Media3 / ExoPlayer](https://github.com/androidx/media) (Apache-2.0): Android playback core
- [smbj](https://github.com/hierynomus/smbj) (Apache-2.0), [OkHttp](https://square.github.io/okhttp/) (Apache-2.0): Android SMB / HTTP clients

## License

[MIT](LICENSE)
