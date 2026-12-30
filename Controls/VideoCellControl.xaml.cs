using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Mvlc.Models;
using Mvlc.Mpv;
using Mvlc.Services;
using Mvlc.Views;

namespace Mvlc.Controls;

public partial class VideoCellControl : UserControl
{

    private MpvProcess? _mpv;
    private CellOverlayWindow? _overlay;
    private FloatingTitleWindow? _titleWindow;
    private SelectionWindow? _selWindow;
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _dropTimer;
    private readonly DispatcherTimer _hideTimer;
    private readonly DispatcherTimer _hoverTimer;
    private readonly DispatcherTimer _interactTimer;
    private readonly DropTarget _dropTarget;
    private readonly HashSet<IntPtr> _dropRegistered = new();
    private bool _disposed;
    private bool _dragOver;
    private bool _isActive;
    private bool _hoveringVideo;
    private bool _menuOpen;
    private bool _overlaySuppressed;
    private string _state = "Empty";
    private string _mediaTitle = "";
    private double _duration;
    private double _position;
    private double _speed = 1.0;
    private int _volume = 100;
    private bool _muted;
    private double _resumePosition = -1;
    private double _pendingSeek = -1;
    private double _zoom = 1.0;
    private double _panX;
    private double _panY;
    private bool _selActive;
    private bool _panActive;
    private NativeMethods.POINT _selStart;
    private NativeMethods.POINT _selEnd;
    private NativeMethods.POINT _panStart;
    private double _panStartX;
    private double _panStartY;
    private bool _rPrev;
    private bool _lPrev;
    private bool _eofHandled;
    private CellToastWindow? _toastWindow;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _previewTimer;
    private bool _isDropTarget;
    private bool _hiddenByInactivity;
    private NativeMethods.POINT _lastCursorPos;
    private DateTime _lastMouseMoveUtc = DateTime.UtcNow;
    private bool _cellDragArmed;
    private bool _cellDragging;
    private NativeMethods.POINT _cellDragStart;
    private string _previewCapturePath = "";
    private double _screenLeft, _screenTop, _screenW, _screenH;
    private bool _screenRectValid;

    private static readonly HashSet<string> UiProperties = new(StringComparer.Ordinal)
    {
        "pause", "eof-reached", "speed", "duration", "media-title", "mute", "volume",
        "user-data/mvlc/activate", "user-data/mvlc/contextmenu"
    };

    public int CellNumber { get; set; } = 1;
    public CellKind Kind { get; set; } = CellKind.Any;
    public ObservableCollection<MediaItem> Playlist { get; } = new();
    public int CurrentIndex { get; private set; } = -1;
    public MediaItem? CurrentItem => CurrentIndex >= 0 && CurrentIndex < Playlist.Count ? Playlist[CurrentIndex] : null;
    public string State => _state;
    public double Speed => _speed;
    public bool IsMuted => _muted;
    public int Volume => _volume;
    public bool IsSuspended { get; private set; }
    public bool HasMedia => CurrentIndex >= 0 && CurrentIndex < Playlist.Count;
    public bool IsEmpty => Playlist.Count == 0 && _mpv == null;
    public bool IsZoomed => _zoom > 1.001;

    public event Action<VideoCellControl>? ActiveRequested;
    public event Action<VideoCellControl>? ZoomRequested;
    public event Action<VideoCellControl>? PlaylistChanged;
    public event Action<VideoCellControl>? StateChanged;
    public event Action<VideoCellControl, string>? Toast;
    public event Action<VideoCellControl, string>? MediaLoaded;
    public event Action<VideoCellControl>? SpeedChanged;
    public event Action<int>? HostKeyDown;
    public event Action<VideoCellControl>? ContextMenuRequested;
    public event Action<VideoCellControl>? CellDragStarted;

    public VideoCellControl()
    {
        InitializeComponent();
        _volume = Math.Clamp(SettingsService.Current.DefaultVolume, 0, 100);

        _dropTarget = new DropTarget(OnOleDragEnter, OnOleDragLeave, OnOleDrop);

        _uiTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        _uiTimer.Tick += (_, _) => UpdateTimeUi();
        _uiTimer.Start();

        _dropTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _dropTimer.Tick += (_, _) =>
        {
            EnsureDropTargets();
            Host.EnableChildren();
            if (Host.GetChildWindows().Count > 0) _dropTimer.Stop();
        };

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            if (_overlay == null) return;
            if (_overlay.IsMouseOver || _overlay.IsSeeking || _hoveringVideo || _menuOpen) return;
            HideOverlay();
        };

        _hoverTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        _hoverTimer.Tick += (_, _) => PollHover();
        _hoverTimer.Start();

        _interactTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) };
        _interactTimer.Tick += (_, _) => PollInteraction();
        _interactTimer.Start();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            if (_toastWindow != null && _toastWindow.IsVisible) _toastWindow.Hide();
        };

        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
        _previewTimer.Tick += (_, _) =>
        {
            _previewTimer.Stop();
            _ = CapturePreviewAsync();
        };

        Loaded += (_, _) => { RefreshScreenRect(); EnsureDropTargets(); UpdateResponsiveBar(); };
        SizeChanged += (_, _) => { RefreshScreenRect(); UpdateResponsiveBar(); UpdateOverlayBounds(); };
        Host.KeyDownForwarded += code => HostKeyDown?.Invoke(code);
        ThemeService.ThemeChanged += OnThemeChanged;
        UpdateUi();
    }

    private Brush ThemeBrush(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    private void OnThemeChanged()
    {
        if (_disposed) return;
        if (Dispatcher.CheckAccess()) ApplyTheme();
        else Dispatcher.BeginInvoke(new Action(ApplyTheme));
    }

    private void ApplyTheme()
    {
        RootBorder.BorderBrush = _isDropTarget || _dragOver || _isActive ? ThemeBrush("CellActiveBrush") : ThemeBrush("CellBorderBrush");
        UpdateUi();
    }

    // ================= 公共控制 =================

    public async Task LoadPathsAsync(IEnumerable<string> rawPaths, bool replacePlaylist = true)
    {
        var files = await Task.Run(() => ExpandMediaFiles(rawPaths));
        if (files.Count == 0)
        {
            Toast?.Invoke(this, "没有找到可播放的媒体文件");
            return;
        }
        if (replacePlaylist)
        {
            Playlist.Clear();
            foreach (var f in files) Playlist.Add(new MediaItem(f));
            CurrentIndex = 0;
        }
        else
        {
            int start = Playlist.Count;
            foreach (var f in files) Playlist.Add(new MediaItem(f));
            CurrentIndex = start;
        }
        PlaylistChanged?.Invoke(this);
        ActiveRequested?.Invoke(this);
        await PlayCurrentAsync();
    }

    public async Task HandleDroppedFilesAsync(string[] files)
    {
        if (files == null || files.Length == 0) return;
        if (files.All(MediaTypes.IsSubtitleFile) && _mpv != null && _mpv.IsConnected && HasMedia)
        {
            foreach (var f in files)
            {
                try { await _mpv.SendCommandAsync("sub-add", f, "select"); }
                catch (Exception ex) { Log.Warn("加载字幕失败: " + ex.Message); }
            }
            Toast?.Invoke(this, "已加载字幕");
            return;
        }
        await LoadPathsAsync(files);
    }

    public async Task PlayCurrentAsync(double startPosition = -1)
    {
        if (!HasMedia) return;
        var item = CurrentItem!;
        try
        {
            IsSuspended = false;
            _pendingSeek = startPosition;
            await EnsureMpvAsync();
            ResetZoomState();
            _eofHandled = false;
            _state = "Loading";
            _mediaTitle = item.Title;
            UpdateUi();
            HideHint();
            await _mpv!.LoadFileAsync(item.Path, "replace");
            await _mpv.SetPropertyAsync("pause", false);
            PushZoom();
            MediaLoaded?.Invoke(this, item.Path);
            ActiveRequested?.Invoke(this);
            PlaylistChanged?.Invoke(this);
        }
        catch (Exception ex)
        {
            Log.Error($"[cell{CellNumber}] 播放失败 {item.Path}", ex);
            _state = "Error";
            ShowHint("\uE7BA", "播放失败", ex.Message, true);
            UpdateUi();
            Toast?.Invoke(this, "播放失败：" + ex.Message);
        }
    }

    public async void TogglePlayPause()
    {
        if (!HasMedia)
        {
            if (Playlist.Count > 0)
            {
                CurrentIndex = 0;
                await PlayCurrentAsync();
            }
            return;
        }
        if (_mpv == null || !_mpv.IsRunning || !_mpv.IsConnected)
        {
            await PlayCurrentAsync();
            return;
        }
        try
        {
            switch (_state)
            {
                case "Playing":
                    await _mpv.SetPropertyAsync("pause", true);
                    break;
                case "Paused":
                    await _mpv.SetPropertyAsync("pause", false);
                    break;
                case "Ended":
                    await PlayCurrentAsync();
                    break;
                default:
                    await PlayCurrentAsync();
                    break;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[cell{CellNumber}] 切换播放状态失败: {ex.Message}");
        }
    }

    public void Stop()
    {
        if (_mpv == null || !_mpv.IsConnected) return;
        _previewTimer.Stop();
        ResetZoomState();
        _mpv.PostCommand("stop");
        _state = "Stopped";
        _position = 0;
        _duration = 0;
        ShowHint("\uE768", "已停止", "点击此处或按空格继续播放", true);
        UpdateUi();
    }

    public async Task NextAsync(bool wrap = true)
    {
        if (Playlist.Count == 0) return;
        int n = CurrentIndex + 1;
        if (n >= Playlist.Count)
        {
            if (!wrap) return;
            n = 0;
        }
        CurrentIndex = n;
        await PlayCurrentAsync();
    }

    public async Task PrevAsync()
    {
        if (Playlist.Count == 0) return;
        int n = CurrentIndex - 1;
        if (n < 0) n = Playlist.Count - 1;
        CurrentIndex = n;
        await PlayCurrentAsync();
    }

    public async Task PlayIndexAsync(int index)
    {
        if (index < 0 || index >= Playlist.Count) return;
        CurrentIndex = index;
        await PlayCurrentAsync();
    }

    public void SeekRelative(double delta)
    {
        if (_mpv == null || !_mpv.IsConnected || !HasMedia) return;
        if (_state is "Stopped" or "Ended") return;
        _mpv.PostCommand("seek", delta, "relative");
        _position = Math.Max(0, _position + delta);
        if (_duration > 0) _position = Math.Min(_position, _duration);
        UpdateTimeUi();
        int secs = (int)Math.Abs(delta);
        ShowCellToast((delta >= 0 ? "快进 " : "快退 ") + secs + " 秒");
    }

    /// <summary>在格子左上角显示 1 秒浅黄色提示（快进/快退等）。</summary>
    public void ShowCellToast(string text)
    {
        if (_disposed || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return;
        try
        {
            var owner = Window.GetWindow(this);
            if (owner == null) return;
            if (_toastWindow == null) _toastWindow = new CellToastWindow { Owner = owner };
            _toastWindow.SetText(text);
            var p = PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(this);
            double left = p.X / dpi.DpiScaleX;
            double top = p.Y / dpi.DpiScaleY;
            _toastWindow.SetBounds(left + 12, top + 10, Math.Max(120, ActualWidth - 24), 26);
            if (!_toastWindow.IsVisible) _toastWindow.Show();
            _toastWindow.SetBounds(left + 12, top + 10, Math.Max(120, ActualWidth - 24), 26);
            _toastTimer.Stop();
            _toastTimer.Start();
        }
        catch { }
    }

    public void SetSpeed(double v, bool userInitiated = true)
    {
        v = Math.Clamp(Math.Round(v, 2), 0.1, 16);
        _speed = v;
        if (_mpv != null && _mpv.IsConnected) _mpv.PostCommand("set_property", "speed", v);
        if (userInitiated) SpeedChanged?.Invoke(this);
        UpdateUi();
    }

    public double StepSpeed(int dir)
    {
        var presets = SettingsService.Current.NormalizedSpeedPresets();
        double target = _speed;
        if (dir > 0)
        {
            var next = presets.FirstOrDefault(p => p > _speed + 0.001);
            if (next > 0) target = next;
        }
        else
        {
            var prev = presets.LastOrDefault(p => p < _speed - 0.001);
            if (prev > 0) target = prev;
        }
        if (Math.Abs(target - _speed) > 0.0001) SetSpeed(target);
        return _speed;
    }

    public static string FormatSpeed(double v)
    {
        if (Math.Abs(v * 10 - Math.Round(v * 10)) < 0.001) return $"{v:0.0}x";
        return $"{v:0.##}x";
    }

    public void SetVolume(int v)
    {
        v = Math.Clamp(v, 0, 100);
        _volume = v;
        if (_mpv != null && _mpv.IsConnected) _mpv.PostCommand("set_property", "volume", v);
        SyncOverlayState();
        StateChanged?.Invoke(this);
    }

    public void VolumeStep(int delta) => SetVolume(_volume + delta);

    public void ToggleMute() => SetMuted(!_muted);

    public void SetMuted(bool muted)
    {
        if (_muted == muted) return;
        _muted = muted;
        if (_mpv != null && _mpv.IsConnected) _mpv.PostCommand("set_property", "mute", _muted);
        SyncOverlayState();
        StateChanged?.Invoke(this);
    }

    public void SetPaused(bool paused)
    {
        if (_mpv == null || !_mpv.IsConnected || !HasMedia) return;
        _mpv.PostCommand("set_property", "pause", paused);
        if (_state is "Playing" or "Paused")
        {
            _state = paused ? "Paused" : "Playing";
            UpdateUi();
        }
    }

    public async Task TakeScreenshotAsync()
    {
        if (_mpv == null || !_mpv.IsConnected || !HasMedia)
        {
            Toast?.Invoke(this, "当前格子没有正在播放的视频");
            return;
        }
        try
        {
            await _mpv.ScreenshotAsync("subtitles");
            Toast?.Invoke(this, "截图已保存到 " + SettingsService.Current.EffectiveScreenshotDir());
        }
        catch (Exception ex)
        {
            Toast?.Invoke(this, "截图失败：" + ex.Message);
        }
    }

    /// <summary>播放开始后自动截一帧存到视频所在文件夹的 _previewimg\视频文件名.mini.jpg，供文件浏览器列表 / 缩略图视图使用。</summary>
    private async Task CapturePreviewAsync()
    {
        var path = _previewCapturePath;
        var mpv = _mpv;
        if (string.IsNullOrEmpty(path) || mpv == null || !mpv.IsConnected || !HasMedia) return;
        if (CurrentItem == null || !string.Equals(CurrentItem.Path, path, StringComparison.OrdinalIgnoreCase)) return;
        if (_state is not ("Playing" or "Paused")) return;
        if (PreviewService.TryGetPreview(path) != null) return;
        try
        {
            var ok = await PreviewService.CaptureFromMpvAsync(mpv, path);
            if (ok) PreviewService.NotifyReady(path);
        }
        catch (Exception ex)
        {
            Log.Warn($"[cell{CellNumber}] 自动生成预览图失败: {ex.Message}");
        }
    }

    /// <summary>用给定播放列表替换当前列表并从 startIndex 开始播放（格子间拖动视频用）。</summary>
    public async Task LoadPlaylistAsync(IReadOnlyList<string> paths, int startIndex)
    {
        if (paths.Count == 0) return;
        Playlist.Clear();
        foreach (var p in paths) Playlist.Add(new MediaItem(p));
        CurrentIndex = Math.Clamp(startIndex, 0, Playlist.Count - 1);
        PlaylistChanged?.Invoke(this);
        ActiveRequested?.Invoke(this);
        await PlayCurrentAsync();
    }

    public void CloseCell()
    {
        HideOverlay();
        ResetZoomState();
        DisposeMpv();
        Playlist.Clear();
        CurrentIndex = -1;
        _state = "Empty";
        _mediaTitle = "";
        _duration = 0;
        _position = 0;
        _speed = 1.0;
        _muted = false;
        ShowDefaultHint();
        UpdateUi();
        UpdateTimeUi();
        PlaylistChanged?.Invoke(this);
        StateChanged?.Invoke(this);
    }

    public async Task AddToPlaylistAsync(IEnumerable<string> rawPaths)
    {
        var files = await Task.Run(() => ExpandMediaFiles(rawPaths));
        if (files.Count == 0)
        {
            Toast?.Invoke(this, "没有找到可播放的媒体文件");
            return;
        }
        foreach (var f in files) Playlist.Add(new MediaItem(f));
        PlaylistChanged?.Invoke(this);
        Toast?.Invoke(this, $"已添加 {files.Count} 项到播放列表");
    }

    public void ClearPlaylist()
    {
        HideOverlay();
        ResetZoomState();
        DisposeMpv();
        Playlist.Clear();
        CurrentIndex = -1;
        _state = "Empty";
        _mediaTitle = "";
        _duration = 0;
        _position = 0;
        ShowDefaultHint();
        UpdateUi();
        UpdateTimeUi();
        PlaylistChanged?.Invoke(this);
        StateChanged?.Invoke(this);
    }

    public void RemoveAt(int index)
    {
        if (index < 0 || index >= Playlist.Count) return;
        bool wasCurrent = index == CurrentIndex;
        Playlist.RemoveAt(index);
        if (Playlist.Count == 0)
        {
            ClearPlaylist();
            return;
        }
        if (wasCurrent)
        {
            CurrentIndex = Math.Min(index, Playlist.Count - 1);
            _ = PlayCurrentAsync();
        }
        else if (index < CurrentIndex)
        {
            CurrentIndex--;
        }
        PlaylistChanged?.Invoke(this);
    }

    public void Suspend()
    {
        IsSuspended = true;
        if (_state is "Playing" or "Paused" or "Loading") _resumePosition = _position;
        HideOverlay();
        ResetZoomState();
        DisposeMpv();
        _state = "Stopped";
        if (HasMedia) ShowHint("\uE768", "已暂停（布局切换）", "点击此处继续播放：" + CurrentItem!.Title, true);
        else ShowDefaultHint();
        UpdateUi();
    }

    public void Resume()
    {
        IsSuspended = false;
        if (HasMedia && _mpv == null)
        {
            var pos = _resumePosition;
            _resumePosition = -1;
            _ = PlayCurrentAsync(pos);
        }
        else if (!HasMedia)
        {
            ShowDefaultHint();
        }
        UpdateUi();
    }

    public void SetActive(bool active)
    {
        _isActive = active;
        RootBorder.BorderBrush = _isDropTarget || active ? ThemeBrush("CellActiveBrush") : ThemeBrush("CellBorderBrush");
    }

    public void SetDropTarget(bool on)
    {
        if (_isDropTarget == on) return;
        _isDropTarget = on;
        RootBorder.BorderBrush = on || _isActive ? ThemeBrush("CellActiveBrush") : ThemeBrush("CellBorderBrush");
    }

    public void RequestZoom() => ZoomRequested?.Invoke(this);

    public void ShowSpeedMenu(FrameworkElement anchor)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Top };
        foreach (var p in SettingsService.Current.NormalizedSpeedPresets())
        {
            bool current = Math.Abs(p - _speed) < 0.001;
            var mi = new MenuItem { Header = (current ? "● " : "    ") + FormatSpeed(p) };
            double val = p;
            mi.Click += (_, _) => SetSpeed(val);
            menu.Items.Add(mi);
        }
        _menuOpen = true;
        menu.Closed += (_, _) =>
        {
            _menuOpen = false;
            if (!_disposed) ScheduleHide();
        };
        menu.IsOpen = true;
    }

    public void Shutdown()
    {
        _disposed = true;
        ThemeService.ThemeChanged -= OnThemeChanged;
        _uiTimer.Stop();
        _dropTimer.Stop();
        _hideTimer.Stop();
        _hoverTimer.Stop();
        _interactTimer.Stop();
        DisposeMpv();
        if (_overlay != null)
        {
            try { _overlay.Close(); } catch { }
            _overlay = null;
        }
        if (_titleWindow != null)
        {
            try { _titleWindow.Close(); } catch { }
            _titleWindow = null;
        }
        if (_selWindow != null)
        {
            try { _selWindow.Close(); } catch { }
            _selWindow = null;
        }
        if (_toastWindow != null)
        {
            try { _toastWindow.Close(); } catch { }
            _toastWindow = null;
        }
        foreach (var h in _dropRegistered.ToList())
        {
            DropTargetRegistry.Unregister(h);
        }
        _dropRegistered.Clear();
    }

    public static List<string> ExpandMediaFiles(IEnumerable<string> rawPaths)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddFile(string f)
        {
            if (MediaTypes.IsMediaFile(f) && seen.Add(f)) result.Add(f);
        }

        foreach (var raw in rawPaths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            try
            {
                if (File.Exists(raw))
                {
                    AddFile(raw);
                }
                else if (Directory.Exists(raw))
                {
                    var files = Directory.EnumerateFiles(raw, "*", SearchOption.AllDirectories)
                        .Where(MediaTypes.IsMediaFile)
                        .ToList();
                    files.Sort((a, b) => MediaTypes.NaturalCompare(a, b));
                    foreach (var f in files)
                    {
                        if (result.Count >= 5000) break;
                        AddFile(f);
                    }
                }
                else if (raw.Contains("://", StringComparison.Ordinal))
                {
                    if (seen.Add(raw)) result.Add(raw);
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"展开路径失败 {raw}: {ex.Message}");
            }
        }
        return result;
    }

    // ================= 悬浮操作栏 =================

    private void EnsureOverlay()
    {
        if (_overlay != null) return;
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        var overlay = new CellOverlayWindow(this) { Owner = owner };
        overlay.SeekPreview += ratio =>
        {
            if (_duration > 0)
            {
                _position = ratio * _duration;
                UpdateTimeUi();
            }
        };
        overlay.SeekCommit += ratio =>
        {
            if (_duration > 0 && _mpv != null && _mpv.IsConnected)
            {
                _position = ratio * _duration;
                _mpv.PostCommand("seek", _position, "absolute");
                UpdateTimeUi();
            }
        };
        overlay.CellActivated += () => ActiveRequested?.Invoke(this);
        overlay.FilesDropped += files => _ = HandleDroppedFilesAsync(files);
        overlay.PointerEntered += CancelHide;
        overlay.PointerLeft += ScheduleHide;
        overlay.ContextMenuRequested += () => ContextMenuRequested?.Invoke(this);
        overlay.UpdateResponsive(ActualWidth);
        _overlay = overlay;
    }

    private void ShowOverlay()
    {
        if (_disposed || _overlaySuppressed || Visibility != Visibility.Visible) return;
        EnsureOverlay();
        if (_overlay == null) return;
        UpdateOverlayBounds();
        if (!_overlay.IsVisible) _overlay.Show();
        SyncOverlayState();
        UpdateOverlayBounds();
        UpdateFloatingTitle();
        Dispatcher.BeginInvoke(new Action(UpdateFloatingTitle), DispatcherPriority.Background);
    }

    public void HideOverlay()
    {
        _hideTimer.Stop();
        if (_overlay != null && _overlay.IsVisible) _overlay.Hide();
        if (_titleWindow != null && _titleWindow.IsVisible) _titleWindow.Hide();
    }

    public void UpdateOverlayBounds()
    {
        if (_overlay == null || !_overlay.IsVisible) return;
        if (!IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return;
        try
        {
            var p = PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(this);
            double left = p.X / dpi.DpiScaleX;
            double top = p.Y / dpi.DpiScaleY;
            double h = CellOverlayWindow.BarHeight;
            _overlay.SetBounds(left, top + ActualHeight - h, ActualWidth, h);
            UpdateTitleBounds();
        }
        catch { }
    }

    private void UpdateFloatingTitle()
    {
        if (_disposed) return;
        bool show = _overlay != null && _overlay.IsVisible && _overlay.IsTitleTruncated();
        if (!show)
        {
            if (_titleWindow != null && _titleWindow.IsVisible) _titleWindow.Hide();
            return;
        }
        var item = CurrentItem;
        var title = string.IsNullOrEmpty(_mediaTitle) ? (item?.Title ?? "") : _mediaTitle;
        if (string.IsNullOrEmpty(title))
        {
            if (_titleWindow != null && _titleWindow.IsVisible) _titleWindow.Hide();
            return;
        }
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        if (_titleWindow == null) _titleWindow = new FloatingTitleWindow { Owner = owner };
        _titleWindow.SetTitle(title);
        UpdateTitleBounds();
        if (!_titleWindow.IsVisible) _titleWindow.Show();
        UpdateTitleBounds();
    }

    private void UpdateTitleBounds()
    {
        if (_titleWindow == null || !_titleWindow.IsVisible) return;
        if (!IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return;
        try
        {
            var p = PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(this);
            double left = p.X / dpi.DpiScaleX;
            double top = p.Y / dpi.DpiScaleY;
            _titleWindow.SetBounds(left + 8, top + 6, Math.Max(80, ActualWidth - 16), 46);
        }
        catch { }
    }

    private void PollHover()
    {
        if (_disposed || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return;
        if (_mpv == null && !HasMedia) return;
        bool over = false;
        bool moved = false;
        try
        {
            if (!_screenRectValid) RefreshScreenRect();
            if (NativeMethods.GetCursorPos(out var pt))
            {
                if (pt.X != _lastCursorPos.X || pt.Y != _lastCursorPos.Y)
                {
                    _lastCursorPos = pt;
                    _lastMouseMoveUtc = DateTime.UtcNow;
                    moved = true;
                }
                if (IsPointInScreenRect(pt))
                {
                    var hwnd = NativeMethods.WindowFromPoint(pt);
                    if (hwnd != IntPtr.Zero)
                    {
                        var root = NativeMethods.GetAncestor(hwnd, 2);
                        var owner = Window.GetWindow(this);
                        var mainHwnd = owner != null ? new System.Windows.Interop.WindowInteropHelper(owner).Handle : IntPtr.Zero;
                        var overlayHwnd = _overlay != null && _overlay.IsVisible ? new System.Windows.Interop.WindowInteropHelper(_overlay).Handle : IntPtr.Zero;
                        over = (root != IntPtr.Zero && root == mainHwnd) || (overlayHwnd != IntPtr.Zero && (hwnd == overlayHwnd || root == overlayHwnd));
                    }
                }
            }
        }
        catch { over = false; }

        if (moved) _hiddenByInactivity = false;

        if (over)
        {
            if (!_hoveringVideo || (_overlay != null && !_overlay.IsVisible && !_hiddenByInactivity))
            {
                _hoveringVideo = true;
                CancelHide();
                if (!_hiddenByInactivity) ShowOverlay();
            }
            // 播放中且鼠标在格子里静止超过设定秒数 → 自动隐藏操作栏
            int autoHide = SettingsService.Current.OverlayAutoHideSeconds;
            if (autoHide > 0 && _state == "Playing" && _overlay != null && _overlay.IsVisible && !_menuOpen && !_overlay.IsSeeking &&
                (DateTime.UtcNow - _lastMouseMoveUtc).TotalSeconds >= autoHide)
            {
                _hiddenByInactivity = true;
                HideOverlay();
            }
        }
        else if (_hoveringVideo)
        {
            _hoveringVideo = false;
            _hiddenByInactivity = false;
            if (_overlay != null && _overlay.IsVisible) ScheduleHide();
        }
    }

    private void CancelHide() => _hideTimer.Stop();

    private void ScheduleHide()
    {
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void SyncOverlayState()
    {
        if (_overlay == null) return;
        _overlay.SetPlaying(_state == "Playing");
        var item = CurrentItem;
        var title = string.IsNullOrEmpty(_mediaTitle) ? (item?.Title ?? "空格子") : _mediaTitle;
        _overlay.SetTitle(title, item?.Path);
        _overlay.SetSpeed(FormatSpeed(_speed));
        _overlay.SetMute(_muted);
        _overlay.SetVolume(_volume);
        _overlay.SetTime($"{MediaTypes.FormatTime(_position)} / {MediaTypes.FormatTime(_duration)}");
        _overlay.SetSeek(_duration > 0 ? Math.Clamp(_position / _duration * 1000.0, 0, 1000) : 0);
        _overlay.UpdateResponsive(ActualWidth);
        UpdateFloatingTitle();
    }

    // ================= 局部放大 / 拖动平移 =================

    private void ResetZoomState()
    {
        _zoom = 1.0;
        _panX = 0;
        _panY = 0;
        _selActive = false;
        _panActive = false;
        if (_selWindow != null && _selWindow.IsVisible) _selWindow.Hide();
    }

    public void ResetZoom()
    {
        if (!IsZoomed && Math.Abs(_panX) < 0.0001 && Math.Abs(_panY) < 0.0001) return;
        ResetZoomState();
        PushZoom();
        Toast?.Invoke(this, "已还原画面尺寸");
    }

    private void PushZoom()
    {
        if (_mpv == null || !_mpv.IsConnected) return;
        _mpv.PostCommand("set_property", "video-zoom", Math.Log2(_zoom));
        _mpv.PostCommand("set_property", "video-pan-x", _panX);
        _mpv.PostCommand("set_property", "video-pan-y", _panY);
    }

    private void GetDisplaySize(out double dispW, out double dispH)
    {
        double W = ActualWidth, H = ActualHeight;
        double vw = _mpv?.GetDouble("width", 16) ?? 16;
        double vh = _mpv?.GetDouble("height", 9) ?? 9;
        if (vw <= 0 || vh <= 0) { vw = 16; vh = 9; }
        double va = vw / vh, ca = W / Math.Max(1, H);
        if (va > ca) { dispW = W; dispH = W / va; }
        else { dispH = H; dispW = H * va; }
    }

    private void ClampPan()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        GetDisplaySize(out var dispW, out var dispH);
        double sw = dispW * _zoom, sh = dispH * _zoom;
        double maxX = sw > ActualWidth ? (sw - ActualWidth) / (2 * sw) : 0;
        double maxY = sh > ActualHeight ? (sh - ActualHeight) / (2 * sh) : 0;
        _panX = Math.Clamp(_panX, -maxX, maxX);
        _panY = Math.Clamp(_panY, -maxY, maxY);
    }

    private void ApplyBoxZoom(NativeMethods.POINT a, NativeMethods.POINT b)
    {
        if (_mpv == null || !_mpv.IsConnected || !HasMedia) return;
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var p = PointToScreen(new Point(0, 0));
        var dpi = VisualTreeHelper.GetDpi(this);
        double scale = dpi.DpiScaleX;
        double W = ActualWidth, H = ActualHeight;
        double x0 = Math.Clamp((Math.Min(a.X, b.X) - p.X) / scale, 0, W);
        double x1 = Math.Clamp((Math.Max(a.X, b.X) - p.X) / scale, 0, W);
        double y0 = Math.Clamp((Math.Min(a.Y, b.Y) - p.Y) / scale, 0, H);
        double y1 = Math.Clamp((Math.Max(a.Y, b.Y) - p.Y) / scale, 0, H);
        if (x1 - x0 < 12 || y1 - y0 < 12) return;
        GetDisplaySize(out var dispW, out var dispH);
        double dispX = (W - dispW) / 2, dispY = (H - dispH) / 2;
        double rx0 = Math.Clamp((x0 - dispX) / dispW, 0, 1), rx1 = Math.Clamp((x1 - dispX) / dispW, 0, 1);
        double ry0 = Math.Clamp((y0 - dispY) / dispH, 0, 1), ry1 = Math.Clamp((y1 - dispY) / dispH, 0, 1);
        double rw = rx1 - rx0, rh = ry1 - ry0;
        if (rw < 0.02 || rh < 0.02) return;
        double z = Math.Clamp(Math.Min(1.0 / rw, 1.0 / rh), 1.0, 16.0);
        if (z < 1.03) return;
        _zoom = z;
        _panX = 0.5 - (rx0 + rx1) / 2;
        _panY = 0.5 - (ry0 + ry1) / 2;
        ClampPan();
        PushZoom();
        Toast?.Invoke(this, $"局部放大 {z:0.0}x（拖动画面平移，Shift+右键还原）");
    }

    private void ShowSelectionWindow(NativeMethods.POINT a, NativeMethods.POINT b)
    {
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        if (_selWindow == null) _selWindow = new SelectionWindow { Owner = owner };
        var dpi = VisualTreeHelper.GetDpi(this);
        double scale = dpi.DpiScaleX;
        double left = Math.Min(a.X, b.X) / scale;
        double top = Math.Min(a.Y, b.Y) / scale;
        double w = Math.Abs(b.X - a.X) / scale;
        double h = Math.Abs(b.Y - a.Y) / scale;
        _selWindow.SetBounds(left, top, w, h);
        if (!_selWindow.IsVisible) _selWindow.Show();
        _selWindow.SetBounds(left, top, w, h);
    }

    /// <summary>缓存格子在屏幕上的物理像素矩形，供悬停 / 手势轮询使用（避免每帧调用 PointToScreen）。</summary>
    public void RefreshScreenRect()
    {
        try
        {
            if (!IsVisible || ActualWidth <= 0 || ActualHeight <= 0)
            {
                _screenRectValid = false;
                return;
            }
            var p = PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(this);
            _screenLeft = p.X;
            _screenTop = p.Y;
            _screenW = ActualWidth * dpi.DpiScaleX;
            _screenH = ActualHeight * dpi.DpiScaleY;
            _screenRectValid = true;
        }
        catch
        {
            _screenRectValid = false;
        }
    }

    private bool IsPointInScreenRect(NativeMethods.POINT pt) =>
        _screenRectValid && pt.X >= _screenLeft && pt.X < _screenLeft + _screenW && pt.Y >= _screenTop && pt.Y < _screenTop + _screenH;

    private void PollInteraction()
    {
        if (_disposed || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return;
        if (_mpv == null || !_mpv.IsConnected || !HasMedia)
        {
            if (_selActive) { _selActive = false; if (_selWindow != null && _selWindow.IsVisible) _selWindow.Hide(); }
            _panActive = false;
            _rPrev = false;
            _lPrev = false;
            _cellDragArmed = false;
            _cellDragging = false;
            return;
        }
        bool activeGesture = _selActive || _panActive || _cellDragArmed || _cellDragging;
        if (!_screenRectValid) RefreshScreenRect();
        if (!NativeMethods.GetCursorPos(out var pt)) return;
        bool inside = IsPointInScreenRect(pt);
        if (!inside && !activeGesture)
        {
            _rPrev = false;
            _lPrev = false;
            return;
        }
        bool shift = (NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0;
        bool ldown = (NativeMethods.GetAsyncKeyState(0x01) & 0x8000) != 0;
        bool rdown = (NativeMethods.GetAsyncKeyState(0x02) & 0x8000) != 0;
        bool rEdge = rdown && !_rPrev;
        _rPrev = rdown;
        bool lEdge = ldown && !_lPrev;
        _lPrev = ldown;
        var dpi = VisualTreeHelper.GetDpi(this);
        double scale = dpi.DpiScaleX;
        bool overOverlay = false;
        if (inside && _overlay != null && _overlay.IsVisible)
        {
            try
            {
                var hwnd = NativeMethods.WindowFromPoint(pt);
                var oh = new System.Windows.Interop.WindowInteropHelper(_overlay).Handle;
                overOverlay = hwnd == oh || NativeMethods.GetAncestor(hwnd, 2) == oh;
            }
            catch { }
        }

        if (_cellDragging)
        {
            if (!ldown) _cellDragging = false;
            return;
        }

        if (rEdge && shift && inside && IsZoomed)
        {
            ResetZoom();
            return;
        }

        if (!_selActive && !_panActive && shift && ldown && inside && !overOverlay)
        {
            _selActive = true;
            _selStart = pt;
            _selEnd = pt;
            ShowSelectionWindow(pt, pt);
            return;
        }
        if (_selActive)
        {
            if (ldown)
            {
                _selEnd = pt;
                ShowSelectionWindow(_selStart, pt);
            }
            else
            {
                _selActive = false;
                if (_selWindow != null && _selWindow.IsVisible) _selWindow.Hide();
                ApplyBoxZoom(_selStart, _selEnd);
            }
            return;
        }

        if (!_panActive && IsZoomed && ldown && !shift && inside && !overOverlay)
        {
            _panActive = true;
            _panStart = pt;
            _panStartX = _panX;
            _panStartY = _panY;
            return;
        }
        if (_panActive)
        {
            if (!ldown)
            {
                _panActive = false;
                return;
            }
            double dx = (pt.X - _panStart.X) / scale;
            double dy = (pt.Y - _panStart.Y) / scale;
            GetDisplaySize(out var dispW, out var dispH);
            double sw = dispW * _zoom, sh = dispH * _zoom;
            if (sw > 0 && sh > 0)
            {
                _panX = _panStartX + dx / sw;
                _panY = _panStartY + dy / sh;
                ClampPan();
                PushZoom();
            }
            return;
        }

        // 未放大时按住左键拖动 → 把正在播放的视频拖到别的格子 / 收藏夹分组（只从按下时所在的格子开始）
        if (!IsZoomed && !shift && ldown && inside && !overOverlay)
        {
            if (!_cellDragArmed && lEdge)
            {
                _cellDragArmed = true;
                _cellDragStart = pt;
            }
            else if (_cellDragArmed && (Math.Abs(pt.X - _cellDragStart.X) > 10 || Math.Abs(pt.Y - _cellDragStart.Y) > 10))
            {
                _cellDragArmed = false;
                _cellDragging = true;
                CellDragStarted?.Invoke(this);
            }
        }
        else if (!ldown)
        {
            _cellDragArmed = false;
        }
    }

    // ================= mpv 生命周期 =================

    private async Task<bool> EnsureHostHandleAsync()
    {
        Host.Visibility = Visibility.Visible;
        EmptyHint.Visibility = Visibility.Collapsed;
        for (int i = 0; i < 40; i++)
        {
            if (Host.HostHandle != IntPtr.Zero) return true;
            RootBorder.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            await Task.Delay(15);
        }
        return Host.HostHandle != IntPtr.Zero;
    }

    private async Task EnsureMpvAsync()
    {
        if (_mpv != null && _mpv.IsRunning && _mpv.IsConnected) return;
        DisposeMpv();
        var mpvExe = AppInfo.MpvExePath ?? throw new FileNotFoundException("找不到 mpv.exe，请确认程序目录下的 mpv 文件夹完整");
        if (!await EnsureHostHandleAsync()) throw new InvalidOperationException("视频窗口尚未就绪");
        var s = SettingsService.Current;
        var path = CurrentItem?.Path ?? "";
        var opts = new MpvStartOptions
        {
            Hwdec = s.Hwdec,
            SubtitleAutoLoad = s.SubtitleAutoLoad,
            ScreenshotDir = s.EffectiveScreenshotDir(),
            Volume = _volume,
            IsNetwork = path.Contains("://", StringComparison.Ordinal) || path.StartsWith(@"\\", StringComparison.Ordinal),
            CellCount = RuntimeTuning.VisibleCellCount,
            GpuAdapter = GpuAdapters.ResolveAdapter(s.GpuMode)
        };
        MpvProcess StartNew()
        {
            var m = new MpvProcess($"cell{CellNumber}");
            m.PropertyChanged += OnMpvPropertyChanged;
            m.EventReceived += OnMpvEvent;
            m.Exited += OnMpvExited;
            _mpv = m;
            return m;
        }
        var mpv = StartNew();
        try
        {
            await mpv.StartAsync(Host.HostHandle, mpvExe, opts);
        }
        catch (Exception ex) when (!string.IsNullOrEmpty(opts.GpuAdapter))
        {
            Log.Warn($"[cell{CellNumber}] 指定渲染显卡「{opts.GpuAdapter}」启动失败，改用系统默认显卡: {ex.Message}");
            DisposeMpv();
            opts.GpuAdapter = "";
            mpv = StartNew();
            await mpv.StartAsync(Host.HostHandle, mpvExe, opts);
        }
        _dropTimer.Start();
        if (_muted) await mpv.SetPropertyAsync("mute", true);
        if (Math.Abs(_speed - 1.0) > 0.001) await mpv.SetPropertyAsync("speed", _speed);
        EnsureDropTargets();
        Host.FitChildrenToHost();
        Host.EnableChildren();
    }

    private void DisposeMpv()
    {
        _hoveringVideo = false;
        _previewTimer.Stop();
        _dropTimer.Stop();
        _previewCapturePath = "";
        var mpv = _mpv;
        _mpv = null;
        if (mpv != null)
        {
            mpv.PropertyChanged -= OnMpvPropertyChanged;
            mpv.EventReceived -= OnMpvEvent;
            mpv.Exited -= OnMpvExited;
            try { mpv.Dispose(); } catch { }
        }
        var hostHandle = Host.HostHandle;
        foreach (var h in _dropRegistered.ToList())
        {
            if (h != hostHandle)
            {
                DropTargetRegistry.Unregister(h);
                _dropRegistered.Remove(h);
            }
        }
    }

    private void OnMpvPropertyChanged(string name, JsonElement value)
    {
        if (_disposed || !UiProperties.Contains(name)) return;
        Dispatcher.BeginInvoke(new Action(() => ApplyProperty(name, value)));
    }

    private void OnMpvEvent(string ev, JsonElement root)
    {
        if (_disposed) return;
        Dispatcher.BeginInvoke(new Action(() => ApplyEvent(ev, root)));
    }

    private void OnMpvExited()
    {
        if (_disposed) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_disposed) return;
            Log.Warn($"[cell{CellNumber}] mpv 意外退出");
            HideOverlay();
            ResetZoomState();
            DisposeMpv();
            _state = "Error";
            ShowHint("\uE7BA", "播放器进程已退出", "点击此处重试播放", true);
            UpdateUi();
            Toast?.Invoke(this, "播放器进程意外退出，点击格子可重试");
        }));
    }

    private void ApplyProperty(string name, JsonElement value)
    {
        if (_disposed) return;
        switch (name)
        {
            case "pause":
                if (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)
                {
                    bool paused = value.GetBoolean();
                    if (paused && _mpv != null && _mpv.GetBool("eof-reached")) break;
                    if (_state is "Playing" or "Paused" or "Loading")
                    {
                        _state = paused ? "Paused" : "Playing";
                        UpdateUi();
                    }
                }
                break;
            case "eof-reached":
                if (value.ValueKind == JsonValueKind.True)
                {
                    HandleEof();
                }
                else if (value.ValueKind == JsonValueKind.False)
                {
                    _eofHandled = false;
                }
                break;
            case "speed":
                if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var sp) && sp > 0)
                {
                    _speed = sp;
                    SyncOverlayState();
                }
                break;
            case "duration":
                if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var dur) && dur > 0)
                    _duration = dur;
                break;
            case "media-title":
                if (value.ValueKind == JsonValueKind.String)
                {
                    var t = value.GetString();
                    if (!string.IsNullOrEmpty(t))
                    {
                        _mediaTitle = t;
                        SyncOverlayState();
                    }
                }
                break;
            case "mute":
                if (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)
                {
                    _muted = value.GetBoolean();
                    SyncOverlayState();
                }
                break;
            case "volume":
                if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var vol))
                {
                    _volume = (int)Math.Round(vol);
                    SyncOverlayState();
                }
                break;
            case "user-data/mvlc/activate":
                {
                    bool on = (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var av) && av == 1) ||
                              (value.ValueKind == JsonValueKind.String && value.GetString() == "1");
                    if (on)
                    {
                        _mpv?.PostCommand("set_property", "user-data/mvlc/activate", 0);
                        ActiveRequested?.Invoke(this);
                    }
                    break;
                }
            case "user-data/mvlc/contextmenu":
                {
                    bool open = (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var cm) && cm == 1) ||
                                (value.ValueKind == JsonValueKind.String && value.GetString() == "1");
                    if (open)
                    {
                        _mpv?.PostCommand("set_property", "user-data/mvlc/contextmenu", 0);
                        if ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) ResetZoom();
                        else ContextMenuRequested?.Invoke(this);
                    }
                    break;
                }
        }
    }

    private void ApplyEvent(string ev, JsonElement root)
    {
        if (_disposed) return;
        switch (ev)
        {
            case "file-loaded":
                _eofHandled = false;
                if (_pendingSeek > 0.5 && _mpv != null)
                {
                    var seekTo = _pendingSeek;
                    _pendingSeek = -1;
                    _mpv.PostCommand("seek", seekTo, "absolute");
                }
                _state = _mpv != null && _mpv.GetBool("pause") ? "Paused" : "Playing";
                _duration = _mpv?.GetDouble("duration", _duration) ?? _duration;
                var title = _mpv?.GetString("media-title", "");
                if (!string.IsNullOrEmpty(title)) _mediaTitle = title;
                else if (CurrentItem != null) _mediaTitle = CurrentItem.Title;
                UpdateUi();
                Host.EnableChildren();
                if (CurrentItem != null)
                {
                    PlayCountService.Increment(CurrentItem.Path);
                    _previewCapturePath = CurrentItem.Path;
                    _previewTimer.Stop();
                    if (PreviewService.IsLocalMedia(CurrentItem.Path) && PreviewService.TryGetPreview(CurrentItem.Path) == null)
                        _previewTimer.Start();
                }
                break;
            case "end-file":
                {
                    string reason = root.TryGetProperty("reason", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() ?? "" : "";
                    if (reason == "eof")
                    {
                        HandleEof();
                    }
                    else if (reason == "error")
                    {
                        _state = "Error";
                        UpdateUi();
                        Toast?.Invoke(this, "播放出错：" + (CurrentItem?.Title ?? ""));
                    }
                    break;
                }
        }
    }

    /// <summary>播放到结尾（keep-open 时 mpv 不会发 end-file，而是把 eof-reached 置为 true）。</summary>
    private void HandleEof()
    {
        if (_disposed || _eofHandled) return;
        _eofHandled = true;
        if (SettingsService.Current.AutoPlayNext && CurrentIndex + 1 < Playlist.Count)
        {
            CurrentIndex++;
            _ = PlayCurrentAsync();
        }
        else if (SettingsService.Current.LoopWhenNoNext)
        {
            _ = RestartFromEofAsync();
        }
        else
        {
            _state = "Ended";
            UpdateUi();
        }
    }

    private async Task RestartFromEofAsync()
    {
        if (_mpv == null || !_mpv.IsConnected)
        {
            await PlayCurrentAsync();
            return;
        }
        try
        {
            await _mpv.SeekAsync(0, "absolute");
            await _mpv.SetPropertyAsync("pause", false);
            _state = "Playing";
            UpdateUi();
        }
        catch (Exception ex)
        {
            Log.Warn($"[cell{CellNumber}] 循环播放失败，改为重新加载: {ex.Message}");
            await PlayCurrentAsync();
        }
    }

    // ================= 拖放 =================

    private void OnOleDragEnter() => Dispatcher.BeginInvoke(new Action(() => SetDragOver(true)));
    private void OnOleDragLeave() => Dispatcher.BeginInvoke(new Action(() => SetDragOver(false)));
    private void OnOleDrop(string[] files) => Dispatcher.BeginInvoke(new Action(async () =>
    {
        SetDragOver(false);
        await HandleDroppedFilesAsync(files);
    }));

    private void Root_DragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            SetDragOver(true);
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Root_DragLeave(object sender, DragEventArgs e)
    {
        SetDragOver(false);
    }

    private void Root_Drop(object sender, DragEventArgs e)
    {
        SetDragOver(false);
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            e.Handled = true;
            _ = HandleDroppedFilesAsync(files);
        }
    }

    private void SetDragOver(bool on)
    {
        if (_dragOver == on) return;
        _dragOver = on;
        RootBorder.BorderBrush = on || _isActive ? ThemeBrush("CellActiveBrush") : ThemeBrush("CellBorderBrush");
        if (on)
        {
            HintTitle.Text = "松开以在此格播放";
        }
        else if (_state == "Empty" && Playlist.Count == 0)
        {
            ShowDefaultHint();
        }
    }

    private void EnsureDropTargets()
    {
        if (_disposed || Host.HostHandle == IntPtr.Zero) return;
        if (_dropRegistered.Add(Host.HostHandle)) DropTargetRegistry.Register(Host.HostHandle, _dropTarget);
        foreach (var child in Host.GetChildWindows())
        {
            try
            {
                var ex = NativeMethods.GetWindowLongPtr(child, NativeMethods.GWL_EXSTYLE).ToInt64();
                if ((ex & NativeMethods.WS_EX_NOACTIVATE) == 0)
                    NativeMethods.SetWindowLongPtr(child, NativeMethods.GWL_EXSTYLE, new IntPtr(ex | NativeMethods.WS_EX_NOACTIVATE));
            }
            catch { }
            if (_dropRegistered.Add(child)) DropTargetRegistry.Register(child, _dropTarget);
        }
    }

    // ================= 提示与 UI =================

    private void ShowDefaultHint()
    {
        ShowHint("\uE710", "拖入视频文件到此处", "或双击文件浏览器中的文件", true);
    }

    private void ShowHint(string glyph, string title, string sub, bool clickable)
    {
        HintGlyph.Text = glyph;
        HintTitle.Text = title;
        HintSub.Text = sub;
        EmptyHint.Visibility = Visibility.Visible;
        Host.Visibility = Visibility.Collapsed;
        EmptyHint.Cursor = clickable ? Cursors.Hand : Cursors.Arrow;
    }

    private void HideHint()
    {
        EmptyHint.Visibility = Visibility.Collapsed;
        Host.Visibility = Visibility.Visible;
    }

    /// <summary>空格预览面板盖在格子上方时隐藏 / 恢复视频画面（mpv 继续播放，声音不受影响）。</summary>
    public void SetVideoSurfaceVisible(bool visible)
    {
        if (_disposed) return;
        if (visible)
        {
            if (HasMedia)
            {
                Host.Visibility = Visibility.Visible;
                EmptyHint.Visibility = Visibility.Collapsed;
                Host.SetNativeVisible(true);
                if (Host.HostHandle != IntPtr.Zero) Host.FitChildrenToHost();
            }
            else
            {
                Host.Visibility = Visibility.Collapsed;
                Host.SetNativeVisible(false);
                EmptyHint.Visibility = Visibility.Visible;
            }
        }
        else
        {
            Host.Visibility = Visibility.Collapsed;
            Host.SetNativeVisible(false);
        }
    }

    /// <summary>预览面板打开期间禁止悬浮操作栏 / 漂浮标题弹出（它们是独立顶层窗口，会盖住预览面板）。</summary>
    public void SetOverlaySuppressed(bool suppressed)
    {
        _overlaySuppressed = suppressed;
        if (suppressed) HideOverlay();
    }

    private void UpdateUi()
    {
        SyncOverlayState();
        StateChanged?.Invoke(this);
    }

    private void UpdateTimeUi()
    {
        if (_disposed) return;
        if (_mpv != null && _mpv.IsConnected && HasMedia)
        {
            var pos = _mpv.GetDouble("time-pos", _position);
            var dur = _mpv.GetDouble("duration", _duration);
            if (dur > 0) _duration = dur;
            if (_overlay == null || !_overlay.IsSeeking) _position = pos;
        }
        double ratio = _duration > 0 ? Math.Clamp(_position / _duration, 0, 1) : 0;
        if (Math.Abs(ProgressScale.ScaleX - ratio) > 0.0005) ProgressScale.ScaleX = ratio;
        if (_overlay != null && _overlay.IsVisible)
        {
            _overlay.SetTime($"{MediaTypes.FormatTime(_position)} / {MediaTypes.FormatTime(_duration)}");
            _overlay.SetSeek(ratio * 1000.0);
        }
    }

    private void UpdateResponsiveBar()
    {
        _overlay?.UpdateResponsive(ActualWidth);
        UpdateFloatingTitle();
    }

    // ================= 事件处理 =================

    private void Root_MouseDown(object sender, MouseButtonEventArgs e)
    {
        ActiveRequested?.Invoke(this);
    }

    private void Root_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ActiveRequested?.Invoke(this);
        ContextMenuRequested?.Invoke(this);
    }

    private void EmptyHint_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ActiveRequested?.Invoke(this);
        ContextMenuRequested?.Invoke(this);
    }

    private void Root_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_mpv == null || !_mpv.IsRunning)
        {
            _hoveringVideo = true;
            CancelHide();
            ShowOverlay();
        }
    }

    private void Root_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_mpv == null || !_mpv.IsRunning)
        {
            _hoveringVideo = false;
            ScheduleHide();
        }
    }

    private void EmptyHint_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ActiveRequested?.Invoke(this);
        if (HasMedia && (_mpv == null || !_mpv.IsRunning || _state is "Stopped" or "Error" or "Ended"))
        {
            _ = PlayCurrentAsync();
        }
    }

    private void VideoArea_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Host.HostHandle != IntPtr.Zero) Host.FitChildrenToHost();
        UpdateOverlayBounds();
        UpdateTitleBounds();
    }
}
