# MVLC for Android (Multi-Screen Player)

**English** | [中文](README.md)

A native Android multi-pane video player: play several videos on one screen at once. Supports WebDAV / SMB / HTTP(S) / m3u8 (HLS) / local files, playback speed, subtitles, audio tracks, aspect ratio, favorites and automatic preview thumbnails. Splitters are draggable, layouts can be saved and restored automatically, and automatic layout is tuned for foldable phones (vivo X Fold 5 etc.).

> The Windows desktop version (C# / .NET 8 / WPF + mpv) lives at the repository root; see the [root README](../README.en.md) for an overview of both versions.

- App name: MVLC
- Package: `com.fang.multiplay`
- Version: 1.0.0 (versionCode 1)
- Minimum OS: Android 8.0 (API 26), target SDK 35 (Android 15)
- APK: [MVLC-v1.0.0-android.apk](https://github.com/yiayiz/MVLC/releases/download/android-v1.0.0/MVLC-v1.0.0-android.apk) (~8.6 MB, signed, installs directly)

## Features

### Multi-pane playback
- Up to 9 panes playing at once, each independent: play/pause, seek bar, speed (0.25x–4x), mute, aspect ratio (fit/fill/stretch), audio track / subtitle switching, favorite, maximize, close, retry.
- **End of playback**: the control bar pops up with "Playback finished · tap play to replay"; tap play or double-tap the pane to restart from the beginning. "Loop" can be enabled in "More".
- **Automatic layout**: picks the arrangement with the highest coverage based on each video's actual aspect ratio (16:9 / 9:16 etc.) and the current screen size. For example:
  - Unfolded screen (vivo X Fold 5 inner screen 2480×2200): three 16:9 videos → 2 on top, 1 below (the bottom video spans the full row, 94% coverage); two 9:16 videos → side by side (97%); six 16:9 videos → 2 columns × 3 rows (92%).
  - Folded screen (outer screen 1216×2640): two 16:9 videos → stacked; three 9:16 videos → 2 on top, 1 below.
- **Preset layouts** (listed by pane count): single pane, left/right and top/bottom 2-way split, three columns/rows, 1 top + 2 bottom, 2 top + 1 bottom, 1 left + 2 right, 2 left + 1 right, 2×2 grid, 1 large + 3 small, 1 top + 3 bottom, 3 top + 1 bottom, 1 left + 3 right, 3 left + 1 right, 2 top + 3 bottom, 3 top + 2 bottom, 2 left + 3 right, 3 left + 2 right, 1 large + 4 small, 2 columns × 3 rows, 3 columns × 2 rows, 1 large + 5 small, 2 columns × 4 rows, 4 columns × 2 rows, 3×3 grid, 1 large + 8 small.
- **Draggable splitters**: drag any splitter to resize adjacent panes; double-tap a splitter to split that area evenly.
- **Save / auto-load layouts**:
  - A dragged custom layout is remembered as the "last custom layout" and restored the next time you enter multi-pane playback (can be turned off with "Auto-load last layout" in Settings or the layout menu).
  - Layout menu → "Save current layout…" saves a named layout (e.g. "Three-camera monitor") that can be applied from "My layouts" with one tap; "Delete saved layout…" manages them.
  - The last used preset layout is also remembered and applied automatically next time.
- **Foldable support**: listens to window size changes and the `FoldingFeature` state and re-lays out automatically when folding/unfolding (in auto layout mode); the toolbar subtitle shows "Unfolded / Folded".
- **Audio modes**: all panes audible / only the active pane audible (default) / all muted; tap a pane to make it active.
- **Gestures** (inspired by VLC / Reex):
  - Tap: show/hide the control bar
  - Double-tap: play/pause (replay when finished)
  - Long-press: temporary 2x speed
  - Swipe left/right: seek back/forward (up to ±90 seconds, with target time hint)
  - Swipe up/down on the left half: brightness
  - Swipe up/down on the right half: volume
  - Panes can be locked against accidental touches

### Favorites
- The star on each list row and at the top of each pane toggles favorite.
- The "Favorites" tab collects all favorites, covering SMB, WebDAV, HTTP(S), m3u8 and local files; long-press to play immediately or remove.
- Favorites remember their source server and use the matching credentials when played.

### Video preview thumbnails
- After playback starts and the first frame is rendered, the current frame is captured automatically (PixelCopy, cropped to the video aspect ratio, longest edge 480 px) and cached as JPEG.
- Lists (Local / Favorites / Recent / Network / server folders) show preview thumbnails automatically; "Auto-generate previews" can be turned off or the cache cleared in Settings.

### Sources
- **Local**: MediaStore video list (search, select all), plus the system file picker (SAF, any storage/directory, supports m3u8 files).
- **WebDAV**: add a server (host, port, path, username, password, HTTPS, ignore self-signed certificate), browse folders and multi-select to play; Basic auth and self-signed HTTPS supported.
- **SMB / Samba**: add a server (host, port 445, share name, username, password, domain), browse the share and multi-select to play; built on smbj (SMB2/3, NTLM) with the JCE security provider, no BouncyCastle dependency.
- **Network URLs**: enter http/https URLs directly; `.m3u8` (HLS), `.mpd` (DASH) and `.m3u` (parsed into a channel list) are supported.
- **Recently played**: records recently played items; entries can be removed.

### Playback (Media3 / ExoPlayer 1.5.1)
- Containers/codecs: MP4, MKV, WebM, AVI, MOV, TS, FLV, WMV, MPG, 3GP, RMVB etc. (depends on system decoders, hardware decoding preferred).
- Streaming: HLS (m3u8, including AES-128 encrypted streams), DASH, progressive HTTP; m3u8 over SMB also works (relative segment paths are resolved to smb://).
- Subtitles: embedded subtitles (MKV/MP4 text tracks) show automatically and can be switched or turned off in "Audio / Subtitles"; external subtitles (SRT / ASS / VTT) can be loaded through the system file picker.
- Audio tracks: switch between multiple audio tracks.
- Speed: 0.25x–4x per pane, or "More → Speed for all"; long-press for temporary 2x.
- Resume position: remembers each video's position (>3 s) and continues next time.
- Keep screen on, loop, play/pause all.

### Global settings (gear icon at the top right of the main screen)
- Screen orientation: follow sensor (auto-rotate) / lock portrait / lock landscape (applies to both the main screen and the player; also available in the player's "More → Orientation…")
- Default speed, default aspect ratio, audio mode
- Auto-generate previews, resume position, keep screen on
- Auto layout, auto-load last layout, manage saved layouts, clear last custom layout
- Clear preview cache, clear recently played
- About

## Installation

1. Download `MVLC-v1.0.0-android.apk` from [Releases](https://github.com/yiayiz/MVLC/releases) (or build it yourself, see "Build" below).
2. Copy the APK to the phone (WeChat/QQ file transfer, USB cable, or LAN download).
3. Tap the APK in the file manager to install; the first time you will be asked to allow installing from unknown sources (vivo may show a risk warning — choose "Continue installation").
4. Open "MVLC"; the first time you enter "Local" it asks for media permission — allow it to see local videos.

## Usage

1. **Add a server**: `+` at the top right → "Add WebDAV server" or "Add SMB server".
   - WebDAV example (Synology): host `192.168.1.10`, port `5005`, path `/dav` (or empty), username and password; tick "Ignore HTTPS certificate" for self-signed certificates. "Test connection" is available.
   - SMB example: host `192.168.1.10`, port `445`, share `video` (or `homes`, `public` etc.), username and password.
   - After saving, a server chip appears at the top; long-press the chip to edit/delete.
2. **Pick videos**: open a folder and tap videos to select them (multi-select across folders and servers); the bottom bar shows "N selected" — tap "Play" to enter multi-pane playback. Long-press a video to play it immediately; tap the star on the right of a row to favorite it.
3. **Multi-pane screen**:
   - Top: back, title/subtitle (pane count · layout · fold state), play/pause all, audio mode, layout menu, more menu.
   - Each pane: favorite star, maximize and close at the top; play, speed, aspect ratio, mute, audio/subtitles and lock at the bottom.
   - Layout menu: auto layout, preset layouts, my layouts, save current layout, delete saved layout, auto-load last layout toggle.
   - More menu: speed for all, aspect ratio for all, mute all, loop, orientation, settings, gesture help.
4. **Network URLs**: `+` → "Add network URL / m3u8", paste an m3u8 or mp4 URL; `.m3u` channel lists are parsed into multiple entries.

## Project layout

```
android/
├─ app/src/main/java/com/fang/multiplay/
│  ├─ MainActivity.kt            Source browsing: local/favorites/recent/network/WebDAV/SMB, multi-select, add servers and URLs
│  ├─ PlayerActivity.kt          Multi-pane playback: ExoPlayer management, layout modes, fold listener, preview capture, favorites
│  ├─ SettingsActivity.kt        Global settings
│  ├─ data/                      Models, ServerStore, UrlStore, FavoriteStore, ThumbStore, LayoutStore, Settings
│  ├─ source/                    WebDavClient, SmbSessionManager, LocalBrowser, M3uParser, HttpClients
│  ├─ player/                    MediaSourceBuilder, SmbDataSource (Media3 DataSource)
│  └─ ui/                        SplitLayout (draggable splitters), LayoutModel (layout engine/auto solver/presets),
│                                LayoutCodec (layout serialization), PlayerPaneView (pane/controls/gestures), EntryAdapter
├─ app/src/test/                 Layout engine unit tests + Robolectric smoke/feature tests + SMB/WebDAV integration tests (26 cases)
├─ app/build.gradle.kts          Dependencies and build config (Media3 1.5.1, OkHttp 4.12, smbj 0.14)
├─ app/debug.keystore            Release reuses the debug signature (for personal installation only)
├─ build.gradle.kts / settings.gradle.kts / gradle.properties
├─ CHANGELOG.md                  Version history
└─ README.md / README.en.md
```

## Build

Requires JDK 17, Android SDK 35 (build-tools 35.0.0) and Gradle 8.9 (Android Gradle Plugin 8.7.3, Kotlin 2.0.21).

1. Open the `android/` folder in Android Studio (it generates the Gradle wrapper and downloads dependencies on first open), or install Gradle 8.9 for the command line.
2. Configure the SDK path: set the `ANDROID_HOME` environment variable, or write `sdk.dir=<Android SDK path>` into `android/local.properties` (not committed).
3. Build / test:

```bash
# from the android/ directory
gradle :app:assembleRelease      # outputs app/build/outputs/apk/release/app-release.apk
gradle :app:testDebugUnitTest    # runs the 26 unit/smoke/feature/integration tests
```

The release build in `app/build.gradle.kts` currently reuses `app/debug.keystore` for signing (personal installation only); replace it with your own keystore for a public release.

## Known limitations

- WebDAV supports Basic auth only (no Digest); tick "ignore certificate" for self-signed HTTPS.
- SMB requires the share name (smbj does not enumerate shares); default port 445.
- The number of simultaneous decoders is limited by the phone's hardware decoders (vivo X Fold 5 typically decodes 4–6 1080p streams at once; beyond that some panes may report a decoding error — close some panes or lower the bitrate).
- External subtitles are picked from local files through the system file picker; this also works for remote videos (HTTP/SMB).
- Preview thumbnails are generated after the first playback; HLS live streams can be captured too.
- Picture-in-picture (PiP), casting (DLNA/Chromecast) and stream recording are not implemented.

## License

[MIT](../LICENSE)
