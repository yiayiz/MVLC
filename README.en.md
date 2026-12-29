# MVLC Multi-Screen Player

**English** | [中文](README.md)

A Windows desktop multi-screen player: play multiple videos in one window, each cell running its own mpv process. Supports drag & drop, per-cell playlists, speed hotkeys, a file browser (SMB / WebDAV network locations and thumbnails), favorite groups, zoom, context menus, always-on-top modes, a startup password, multiple instances, and dark/light skins.

![MVLC](docs/images/mvlc.png)

## Download (portable)

Go to [Releases](../../releases/latest) and download `MVLC-v1.6-win-x64.zip`:

1. Extract to any folder.
2. Double-click `MVLC.exe` to run (the target machine needs the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)).
3. Requires Windows 10 / 11 x64.

## Repository layout

```
MVLC\                    Repository root (source)
  MVLC.csproj
  App.xaml(.cs)          Entry point: OLE init, Job Object, theme, config loading
  MainWindow.xaml(.cs)   Main window: toolbar, layout grid, hotkeys, tray, boss key, global mute, context menus, always-on-top modes
  Models\                Layout definitions with 10 presets, media items
  Mpv\                   mpv child process + named-pipe IPC client
  Controls\              Video cell (MpvHost / VideoCellControl), file browser, playlist, layout preview, space preview panel (PreviewPanel)
  Views\                 Settings window, floating action bar, floating title, zoom selection box, network location dialog, input dialog
  Services\              Config, favorites, network locations (SMB/WebDAV), 3x3 grid preview (GridPreviewService), small thumbnails (PreviewService), password, theme, hotkeys, tray, drag & drop, logging
  Themes\                Controls.xaml (styles) + Dark.xaml / Light.xaml (palettes)
  third_party\mpv\       mpv runtime (mpv.exe is not distributed with the source repo, see below)
  CHANGELOG.md           Version history (embedded in the app, shown in Settings → Version history)
  build.ps1              Release script
  docs\images\           Screenshots
```

> Release output defaults to `..\EXE\v<version>\` next to the repository (not committed).

## Build and release

Requires the .NET 8 SDK (Windows).

> The source repository does not include `third_party\mpv\mpv.exe` (~120 MB, over GitHub's file size limit). Before building from source, download an mpv Windows build (e.g. [mpv-player-windows](https://github.com/zhongfly/mpv-winbuild/releases) or [shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake/releases)) and put `mpv.exe` at `third_party\mpv\mpv.exe`; `mpv\fonts.conf` is already in the repository.

```powershell
# Development build (outputs to bin\Release\net8.0-windows)
dotnet build MVLC.csproj -c Release

# Release a version to ..\EXE\v<version> (version comes from Services\AppInfo.cs)
powershell -ExecutionPolicy Bypass -File build.ps1
powershell -ExecutionPolicy Bypass -File build.ps1 -Version 1.6 -Force
```

The release folder includes `mpv\mpv.exe`; the whole `v1.6` folder can be copied and run directly (the target machine needs the .NET 8 Desktop Runtime).

## Versioning rules

- The version is maintained in the `Version` constant in `Services/AppInfo.cs`, starting at 1.0 and incremented by 0.1 for each change.
- Each release adds a `## <version>` section at the top of `CHANGELOG.md`; the in-app "Settings → Version history" shows entries newest first.
- Releases go to `EXE\v<version>\`; older version folders are kept.

## Configuration and data

- Config folder: `%AppData%\MVLC\` (shared by all instances and versions; falls back to `config\` in the program folder if not writable)
  - `settings.json` settings (auto-synced across instances)
  - `favorites.json` favorite groups
  - `network.json` network locations (SMB / WebDAV, passwords encrypted with Windows DPAPI)
  - `tmp\` temporary frames for grid preview generation (auto-cleaned)
  - `lock.dat` startup password hash (delete to reset the password; no file means no password)
  - `logs\` app logs and per-cell mpv logs
  - `mpv-input.conf` mpv mouse bindings (click to select a cell, double-click to play/pause, context menu, wheel for volume)

## Hotkeys (all customizable in Settings → Hotkeys)

| Key | Action |
|---|---|
| Space | Mouse over a cell: play / pause; file or playlist item selected: open / close the preview panel |
| Double-click video | Play / pause (that cell) |
| Click video | Select that cell as the current cell |
| Z / C / X | Slower / faster / reset to 1.0x |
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

## Preview images / thumbnails (`_previewimg`)

- Hidden folder `_previewimg` in the video's directory (legacy `_九宫格` folder is read-only compatible):
  - `<video name>.jpg`: 3x3 grid preview (3×3, 2px dark gray gaps, JPEG q3). Shown directly if generated by FolderDeck etc.; otherwise generated on demand when a video is selected in the file list and Space is pressed (requires ffmpeg; path can be set / auto-detected / screenshot ratio adjusted in Settings → Plugins).
  - `<video name>.mini.jpg`: small thumbnail for list / thumbnail views (384 px wide). Captured automatically during playback and exported when generating the grid preview.
  - `index.json`: source file ↔ image ↔ size ↔ modified time index (atomic writes).
- No background pre-generation; `_previewimg` / `_九宫格` are hidden in the file list by default (can be disabled in Settings → Plugins).
- The space preview panel floats above the video cells (the file list on the left stays visible): fits height by default; the toolbar has "Fit width" / "Fit height", a zoom slider (10%–200%) and 50% / 75% / 100% / 125% / 150% / 200% presets; Ctrl+wheel zooms around the mouse; drag the title bar (or the image area when not zoomed) to move the panel, drag the image to pan when zoomed; double-click toggles between 100% and fit height; Space or Esc closes it.
- If the video directory is not writable, grid previews and thumbnails are stored under `gridcache` in the config folder instead — no administrator rights needed.

## Layouts

Portrait-first arrangement: 3 portrait, 4 portrait, 5 portrait, 8 portrait, 4 landscape, 6 landscape (3×2), 9 landscape (3×3), 12 landscape (3×4), 4 portrait double-layer + 2 landscape, 2 portrait + 2 landscape.

## Credits

- [mpv](https://github.com/mpv-player/mpv) (GPLv2+): video playback core, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)

## License

[MIT](LICENSE)
