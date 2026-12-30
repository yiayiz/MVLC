using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Mvlc.Controls;
using Mvlc.Models;
using Mvlc.Services;
using Mvlc.Views;

namespace Mvlc;

public partial class MainWindow : Window
{
    private readonly List<VideoCellControl> _cells = new();
    private LayoutDefinition _layout = LayoutPresets.Get("4h");
    private VideoCellControl? _activeCell;
    private VideoCellControl? _zoomedCell;
    private bool _fullscreen;
    private WindowState _prevState;
    private WindowStyle _prevStyle;
    private ResizeMode _prevResize;
    private bool _locked;
    private string[] _pendingArgs = Array.Empty<string>();
    private readonly DispatcherTimer _toastTimer;
    private double _cascadeOffset;
    private readonly TrayService _tray = new();
    private bool _exiting;
    private bool _inTray;
    private bool _minimizedPaused;
    private readonly Dictionary<VideoCellControl, (bool wasPlaying, bool muted, int volume)> _trayState = new();
    private readonly Dictionary<VideoCellControl, (bool wasPlaying, bool muted, int volume)> _minimizeState = new();
    private readonly Dictionary<VideoCellControl, (bool muted, int volume)> _globalMuteState = new();
    private bool _globalMuted;

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = AppInfo.Version;
        LockVersionText.Text = AppInfo.Version;
        Title = $"{AppInfo.WindowTitle} {AppInfo.Version}";
        LayoutItems.ItemsSource = LayoutPresets.All;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); UpdateStatus(); };

        FileBrowser.FileActivated += OnFileActivated;
        FileBrowser.CollapseRequested += () => SetFileBrowserVisible(false);
        FileBrowser.Toast += ShowToast;
        FileBrowser.GroupPlayRequested += group =>
        {
            if (PreviewPanel.IsOpen) PreviewPanel.Close();
            var target = GetCurrentCellAndActivate();
            if (target == null) return;
            var paths = group.Items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            if (paths.Length == 0)
            {
                ShowToast("该分组没有可播放的内容");
                return;
            }
            _ = target.LoadPathsAsync(paths);
        };
        PlaylistPanel.CollapseRequested += () => SetPlaylistVisible(false);
        FileBrowser.SelectionInfoChanged += OnFileSelectionChanged;
        PlayCountService.Changed += OnPlayCountChanged;
        PreviewPanel.Host = MainArea;
        PreviewPanel.Closed += OnPreviewPanelClosed;

        SettingsService.Changed += OnSettingsChangedExternal;
        _tray.ShowRequested += RestoreFromTray;
        _tray.ExitRequested += ExitFromTray;

        DpiChanged += (_, _) => OnWindowMovedOrResized();
        LocationChanged += (_, _) => OnWindowMovedOrResized();
        SizeChanged += (_, _) => { OnWindowMovedOrResized(); RefreshPreviewPanelBounds(); };
        StateChanged += (_, _) =>
        {
            OnWindowMovedOrResized();
            if (WindowState != WindowState.Minimized && _minimizedPaused) RestoreAfterTaskbarMinimize();
        };

        ApplyWindowPlacement();
        Loaded += MainWindow_Loaded;
    }

    private void OnWindowMovedOrResized()
    {
        foreach (var c in _cells)
        {
            c.RefreshScreenRect();
            c.UpdateOverlayBounds();
        }
    }

    /// <summary>关闭到任务栏：暂停并静音所有视频，窗口最小化（任务栏按钮保留）。</summary>
    private void MinimizeToTaskbarOnClose()
    {
        if (!_minimizedPaused)
        {
            _minimizedPaused = true;
            _minimizeState.Clear();
            foreach (var c in _cells)
            {
                if (!c.HasMedia) continue;
                bool wasPlaying = c.State == "Playing";
                _minimizeState[c] = (wasPlaying, c.IsMuted, c.Volume);
                c.SetMuted(true);
                if (wasPlaying) c.SetPaused(true);
            }
        }
        WindowState = WindowState.Minimized;
    }

    private void RestoreAfterTaskbarMinimize()
    {
        if (!_minimizedPaused) return;
        _minimizedPaused = false;
        foreach (var kv in _minimizeState)
        {
            var c = kv.Key;
            var st = kv.Value;
            c.SetMuted(st.muted);
            c.SetVolume(st.volume);
            if (st.wasPlaying) c.SetPaused(false);
        }
        _minimizeState.Clear();
    }

    // ================= 启动 =================

    private const int BossHotkeyId = 0x4D56;
    private IntPtr _hwnd;
    private bool _bossHotkeyRegistered;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            UpdateTitleBarTheme();
            ThemeService.ThemeChanged += UpdateTitleBarTheme;
            HwndSource.FromHwnd(_hwnd)?.AddHook(WndProcHook);
            RegisterBossKey();
        }
        catch { }
    }

    private void UpdateTitleBarTheme()
    {
        if (_hwnd == IntPtr.Zero) return;
        try
        {
            int dark = ThemeService.IsLightEffective ? 0 : 1;
            NativeMethods.DwmSetWindowAttribute(_hwnd, 20, ref dark, sizeof(int));
            NativeMethods.DwmSetWindowAttribute(_hwnd, 19, ref dark, sizeof(int));
        }
        catch { }
    }

    private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_HOTKEY = 0x0312;
        if (msg == WM_HOTKEY && wParam.ToInt32() == BossHotkeyId)
        {
            ToggleBossKey();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void RegisterBossKey()
    {
        if (_hwnd == IntPtr.Zero) return;
        try
        {
            if (_bossHotkeyRegistered)
            {
                NativeMethods.UnregisterHotKey(_hwnd, BossHotkeyId);
                _bossHotkeyRegistered = false;
            }
            var gesture = HotkeyService.GetGesture("BossKey");
            if (HotkeyService.TryParseGesture(gesture, out var mods, out var vk))
            {
                _bossHotkeyRegistered = NativeMethods.RegisterHotKey(_hwnd, BossHotkeyId, mods | 0x4000 /*MOD_NOREPEAT*/, vk);
                if (!_bossHotkeyRegistered) Log.Warn($"注册老板键全局热键失败: {gesture}");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("注册老板键失败: " + ex.Message);
        }
    }

    private void ToggleBossKey()
    {
        if (_inTray) RestoreFromTray();
        else if (_minimizedPaused) { WindowState = WindowState.Normal; Activate(); }
        else MinimizeToTray();
    }

    /// <summary>老板键 / 关闭到托盘：所有格子静音并暂停，窗口缩到右下角托盘图标。</summary>
    private void MinimizeToTray(bool fromClose = false)
    {
        if (_inTray) return;
        if (!TrayService.IsTrayAvailable())
        {
            Log.Warn("托盘图标不可用（进程可能以低完整性级别运行），改为最小化到任务栏");
            MinimizeToTaskbarOnClose();
            return;
        }
        _inTray = true;
        _trayState.Clear();
        foreach (var c in _cells)
        {
            if (!c.HasMedia) continue;
            bool wasPlaying = c.State == "Playing";
            _trayState[c] = (wasPlaying, c.IsMuted, c.Volume);
            c.SetMuted(true);
            if (wasPlaying) c.SetPaused(true);
        }
        _tray.Show(fromClose);
        Hide();
    }

    private void RestoreFromTray()
    {
        if (!_inTray)
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Focus();
            return;
        }
        _inTray = false;
        _tray.Hide();
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Focus();
        foreach (var kv in _trayState)
        {
            var c = kv.Key;
            var st = kv.Value;
            c.SetMuted(st.muted);
            c.SetVolume(st.volume);
            if (st.wasPlaying) c.SetPaused(false);
        }
        _trayState.Clear();
        OnWindowMovedOrResized();
        ApplyTopmost();
    }

    private void ExitFromTray()
    {
        _exiting = true;
        _inTray = false;
        _tray.Hide();
        Show();
        Close();
    }

    private void GlobalMute()
    {
        if (_globalMuted)
        {
            ShowToast("已处于全局静音状态（Ctrl+T 还原音量）");
            return;
        }
        _globalMuted = true;
        _globalMuteState.Clear();
        foreach (var c in _cells)
        {
            if (!c.HasMedia) continue;
            _globalMuteState[c] = (c.IsMuted, c.Volume);
            c.SetMuted(true);
        }
        ShowToast("已全局静音（Ctrl+T 还原音量）");
    }

    private void GlobalUnmute()
    {
        if (!_globalMuted)
        {
            foreach (var c in _cells)
            {
                if (c.HasMedia) c.SetMuted(false);
            }
            ShowToast("已还原音量");
            return;
        }
        _globalMuted = false;
        foreach (var kv in _globalMuteState)
        {
            kv.Key.SetMuted(kv.Value.muted);
            kv.Key.SetVolume(kv.Value.volume);
        }
        _globalMuteState.Clear();
        ShowToast("已还原音量");
    }

    private void ApplyWindowPlacement()
    {
        var s = SettingsService.Current;
        var wa = SystemParameters.WorkArea;
        Width = Math.Min(Math.Max(MinWidth, s.WindowWidth), Math.Max(MinWidth, wa.Width - 20));
        Height = Math.Min(Math.Max(MinHeight, s.WindowHeight), Math.Max(MinHeight, wa.Height - 20));
        bool placed = false;
        if (s.WindowLeft.HasValue && s.WindowTop.HasValue && IsOnScreen(s.WindowLeft.Value, s.WindowTop.Value))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = s.WindowLeft.Value;
            Top = s.WindowTop.Value;
            placed = true;
        }
        if (!placed) WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
        _cascadeOffset = 0;
    }

    private static bool IsOnScreen(double left, double top)
    {
        double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
        double vr = vl + SystemParameters.VirtualScreenWidth, vb = vt + SystemParameters.VirtualScreenHeight;
        return left >= vl - 50 && top >= vt - 50 && left < vr - 200 && top < vb - 150;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_cascadeOffset > 0 && WindowState == WindowState.Normal)
        {
            Left += _cascadeOffset;
            Top += _cascadeOffset;
        }

        var s = SettingsService.Current;
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        string? layoutArg = null;
        bool openSettings = false;
        var files = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--layout" && i + 1 < args.Length) layoutArg = args[++i];
            else if (args[i] == "--settings") openSettings = true;
            else if (!args[i].StartsWith("--")) files.Add(args[i]);
        }

        var layoutId = layoutArg ?? (s.RestoreLastLayout ? s.LayoutId : s.DefaultLayoutId);
        ApplyLayout(LayoutPresets.Get(layoutId));
        SetFileBrowserVisible(s.FileBrowserVisible);
        SetPlaylistVisible(s.PlaylistVisible);

        if (PasswordService.IsEnabled)
        {
            _pendingArgs = files.ToArray();
            ShowLock();
        }
        else
        {
            _locked = false;
            if (files.Count > 0) _ = DistributeFilesAsync(files.ToArray());
            Focus();
        }
        if (openSettings)
        {
            Dispatcher.BeginInvoke(new Action(() => Settings_Click(this, new RoutedEventArgs())), DispatcherPriority.ApplicationIdle);
        }
    }

    // ================= 布局 =================

    public void ApplyLayout(LayoutDefinition def)
    {
        _layout = def;
        RuntimeTuning.VisibleCellCount = Math.Max(1, def.CellCount);
        LayoutNameText.Text = def.Name;
        SettingsService.Current.LayoutId = def.Id;
        SettingsService.Save();

        CellGrid.RowDefinitions.Clear();
        CellGrid.ColumnDefinitions.Clear();
        foreach (var w in def.RowWeights)
            CellGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(w, GridUnitType.Star) });
        foreach (var w in def.ColWeights)
            CellGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });

        while (_cells.Count < def.CellCount) CreateCell(_cells.Count);

        for (int i = 0; i < _cells.Count; i++)
        {
            var cell = _cells[i];
            if (i < def.CellCount)
            {
                var lc = def.Cells[i];
                cell.CellNumber = i + 1;
                cell.Kind = lc.Kind;
                Grid.SetRow(cell, lc.Row);
                Grid.SetColumn(cell, lc.Col);
                Grid.SetRowSpan(cell, lc.RowSpan);
                Grid.SetColumnSpan(cell, lc.ColSpan);
                cell.Margin = new Thickness(2);
                if (cell.IsSuspended) cell.Resume();
                cell.Visibility = Visibility.Visible;
            }
            else
            {
                cell.HideOverlay();
                if (!cell.IsSuspended) cell.Suspend();
                cell.Visibility = Visibility.Collapsed;
            }
        }

        if (_zoomedCell != null && _cells.IndexOf(_zoomedCell) >= def.CellCount) _zoomedCell = null;
        if (_zoomedCell != null) ApplyZoomVisual();

        if (_activeCell == null || _cells.IndexOf(_activeCell) >= def.CellCount)
        {
            SetActiveCell(_cells[0]);
        }
        else
        {
            PlaylistPanel.Bind(_activeCell);
            UpdateStatus();
        }
        ApplyTopmost();
        Dispatcher.BeginInvoke(new Action(() => { OnWindowMovedOrResized(); RefreshPreviewPanelBounds(); }), DispatcherPriority.Loaded);
    }

    private void CreateCell(int index)
    {
        var cell = new VideoCellControl { Visibility = Visibility.Collapsed };
        cell.ActiveRequested += OnCellActiveRequested;
        cell.ZoomRequested += OnCellZoomRequested;
        cell.PlaylistChanged += OnCellPlaylistChanged;
        cell.StateChanged += OnCellStateChanged;
        cell.Toast += (_, msg) => ShowToast(msg);
        cell.MediaLoaded += OnCellMediaLoaded;
        cell.SpeedChanged += OnCellSpeedChanged;
        cell.HostKeyDown += OnHostKeyDown;
        cell.ContextMenuRequested += ShowCellContextMenu;
        cell.CellDragStarted += OnCellDragStarted;
        Grid.SetRow(cell, 0);
        Grid.SetColumn(cell, 0);
        CellGrid.Children.Add(cell);
        _cells.Add(cell);
    }

    private void LayoutButton_Click(object sender, RoutedEventArgs e)
    {
        LayoutPopup.IsOpen = !LayoutPopup.IsOpen;
    }

    private void LayoutItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is LayoutDefinition def)
        {
            ApplyLayout(def);
            LayoutPopup.IsOpen = false;
            ShowToast($"已切换到布局：{def.Name}");
        }
    }

    // ================= 单格放大 =================

    private void OnCellZoomRequested(VideoCellControl cell) => ToggleZoom(cell);

    private void ToggleZoom(VideoCellControl cell)
    {
        if (cell.Visibility != Visibility.Visible) return;
        if (ReferenceEquals(_zoomedCell, cell))
        {
            _zoomedCell = null;
            RestoreLayoutPositions();
        }
        else
        {
            _zoomedCell = cell;
            ApplyZoomVisual();
        }
        UpdateStatus();
    }

    private void ApplyZoomVisual()
    {
        if (_zoomedCell == null) return;
        foreach (var c in _cells)
        {
            if (c.IsSuspended) continue;
            if (ReferenceEquals(c, _zoomedCell))
            {
                c.Visibility = Visibility.Visible;
                Grid.SetRow(c, 0);
                Grid.SetColumn(c, 0);
                Grid.SetRowSpan(c, Math.Max(1, _layout.RowCount));
                Grid.SetColumnSpan(c, Math.Max(1, _layout.ColCount));
            }
            else
            {
                c.HideOverlay();
                c.Visibility = Visibility.Collapsed;
            }
        }
        Dispatcher.BeginInvoke(new Action(OnWindowMovedOrResized), DispatcherPriority.Loaded);
    }

    private void RestoreLayoutPositions()
    {
        for (int i = 0; i < _cells.Count; i++)
        {
            var c = _cells[i];
            if (i < _layout.CellCount)
            {
                var lc = _layout.Cells[i];
                c.Visibility = Visibility.Visible;
                Grid.SetRow(c, lc.Row);
                Grid.SetColumn(c, lc.Col);
                Grid.SetRowSpan(c, lc.RowSpan);
                Grid.SetColumnSpan(c, lc.ColSpan);
            }
            else
            {
                c.Visibility = Visibility.Collapsed;
            }
        }
        Dispatcher.BeginInvoke(new Action(OnWindowMovedOrResized), DispatcherPriority.Loaded);
    }

    // ================= 格子事件 =================

    private void OnCellActiveRequested(VideoCellControl cell) => SetActiveCell(cell);

    /// <summary>当前操作的格子：鼠标所在的格子优先，否则用最近选中的格子。</summary>
    private VideoCellControl? GetCurrentCell()
    {
        return GetCellUnderMouse() ?? _activeCell;
    }

    /// <summary>鼠标指针所在的格子（不在任何格子上时返回 null）。</summary>
    private VideoCellControl? GetCellUnderMouse()
    {
        try
        {
            if (NativeMethods.GetCursorPos(out var pt))
            {
                foreach (var c in _cells)
                {
                    if (c.Visibility != Visibility.Visible || !c.IsVisible || c.ActualWidth <= 0 || c.ActualHeight <= 0) continue;
                    var p = c.PointToScreen(new Point(0, 0));
                    var dpi = VisualTreeHelper.GetDpi(c);
                    double w = c.ActualWidth * dpi.DpiScaleX;
                    double h = c.ActualHeight * dpi.DpiScaleY;
                    if (pt.X >= p.X && pt.X < p.X + w && pt.Y >= p.Y && pt.Y < p.Y + h) return c;
                }
            }
        }
        catch { }
        return null;
    }

    private VideoCellControl? GetCurrentCellAndActivate()
    {
        var cell = GetCurrentCell();
        if (cell != null && !ReferenceEquals(cell, _activeCell)) SetActiveCell(cell);
        return cell;
    }

    private void SetActiveCell(VideoCellControl cell)
    {
        if (!ReferenceEquals(_activeCell, cell))
        {
            _activeCell?.SetActive(false);
            _activeCell = cell;
            _activeCell.SetActive(true);
        }
        PlaylistPanel.Bind(_activeCell);
        UpdateStatus();
    }

    private void OnCellPlaylistChanged(VideoCellControl cell)
    {
        if (ReferenceEquals(cell, _activeCell)) PlaylistPanel.Rebuild();
        UpdateStatus();
    }

    private void OnCellStateChanged(VideoCellControl cell)
    {
        if (ReferenceEquals(cell, _activeCell)) UpdateStatus();
        ApplyTopmost();
    }

    private void OnCellSpeedChanged(VideoCellControl cell)
    {
        if (SettingsService.Current.ApplySpeedToAll)
        {
            foreach (var c in _cells)
            {
                if (!ReferenceEquals(c, cell) && c.HasMedia) c.SetSpeed(cell.Speed, userInitiated: false);
            }
        }
        ShowToast($"格 {cell.CellNumber} 倍速：{VideoCellControl.FormatSpeed(cell.Speed)}");
    }

    private void OnCellMediaLoaded(VideoCellControl cell, string path)
    {
        if (path.Contains("://", StringComparison.Ordinal)) return;
        var s = SettingsService.Current;
        s.RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        s.RecentFiles.Insert(0, path);
        if (s.RecentFiles.Count > 30) s.RecentFiles.RemoveRange(30, s.RecentFiles.Count - 30);
        SettingsService.Save();
    }

    private void OnHostKeyDown(int vk)
    {
        if (_locked) return;
        var key = KeyInterop.KeyFromVirtualKey(vk);
        HandleKey(key, Keyboard.Modifiers);
    }

    // ================= 文件加载 =================

    private void OnFileActivated(string path)
    {
        if (_locked) return;
        if (PreviewPanel.IsOpen) PreviewPanel.Close();
        var visible = _cells.Where(c => c.Visibility == Visibility.Visible).ToList();
        VideoCellControl? target;
        if (_activeCell != null && _activeCell.IsEmpty) target = _activeCell;
        else target = visible.FirstOrDefault(c => c.IsEmpty) ?? _activeCell ?? visible.FirstOrDefault();
        if (target != null) _ = target.LoadPathsAsync(new[] { path });
    }

    private async Task DistributeFilesAsync(string[] raw)
    {
        if (PreviewPanel.IsOpen) PreviewPanel.Close();
        var files = await Task.Run(() => VideoCellControl.ExpandMediaFiles(raw));
        if (files.Count == 0)
        {
            ShowToast("没有找到可播放的媒体文件");
            return;
        }
        var visible = _cells.Where(c => c.Visibility == Visibility.Visible).ToList();
        var empties = visible.Where(c => c.IsEmpty).ToList();
        int i = 0;
        for (; i < files.Count && i < empties.Count; i++)
        {
            await empties[i].LoadPathsAsync(new[] { files[i] });
        }
        if (i < files.Count)
        {
            var target = _activeCell ?? visible.FirstOrDefault();
            if (target != null) await target.LoadPathsAsync(files.Skip(i).ToArray());
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            e.Handled = true;
            _ = DistributeFilesAsync(files);
        }
    }

    private void OpenFileToActiveCell()
    {
        var dlg = new OpenFileDialog
        {
            Title = "打开媒体文件",
            Multiselect = true,
            Filter = "媒体文件|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.flv;*.ts;*.m2ts;*.mpg;*.mpeg;*.rmvb;*.webm;*.mp3;*.flac;*.wav;*.aac;*.m4a;*.ogg|所有文件|*.*"
        };
        if (dlg.ShowDialog(this) != true) return;
        var target = GetCurrentCellAndActivate() ?? _cells.FirstOrDefault(c => c.Visibility == Visibility.Visible);
        if (target != null) _ = target.LoadPathsAsync(dlg.FileNames);
    }

    private void OpenFolderToCell(VideoCellControl cell)
    {
        var dlg = new OpenFolderDialog { Title = "选择文件夹（播放其中的视频）" };
        if (dlg.ShowDialog(this) == true)
        {
            _ = cell.LoadPathsAsync(new[] { dlg.FolderName });
        }
    }

    // ================= 格子右键菜单 =================

    private void ShowCellContextMenu(VideoCellControl cell)
    {
        if (_locked) return;
        SetActiveCell(cell);
        var menu = new ContextMenu { PlacementTarget = cell, Placement = PlacementMode.MousePoint };
        void Add(string header, Action? action, bool enabled = true, string? shortcut = null)
        {
            var mi = new MenuItem { Header = shortcut == null ? header : $"{header}\t{shortcut}", IsEnabled = enabled };
            if (action != null) mi.Click += (_, _) => action();
            menu.Items.Add(mi);
        }
        void Sep() => menu.Items.Add(new Separator());

        bool hasMedia = cell.HasMedia;
        bool playing = cell.State == "Playing";
        Add(playing ? "暂停" : "播放", () => cell.TogglePlayPause(), hasMedia, HotkeyService.GetGesture("PlayPause"));
        Add("停止", () => cell.Stop(), hasMedia && cell.State is "Playing" or "Paused" or "Loading", HotkeyService.GetGesture("Stop"));
        Add("上一个", () => _ = cell.PrevAsync(), cell.Playlist.Count > 1, HotkeyService.GetGesture("Prev"));
        Add("下一个", () => _ = cell.NextAsync(), cell.Playlist.Count > 1, HotkeyService.GetGesture("Next"));

        var speedMenu = new MenuItem { Header = "倍速", IsEnabled = hasMedia };
        foreach (var p in SettingsService.Current.NormalizedSpeedPresets())
        {
            bool current = Math.Abs(p - cell.Speed) < 0.001;
            var mi = new MenuItem { Header = (current ? "● " : "    ") + VideoCellControl.FormatSpeed(p) };
            double val = p;
            mi.Click += (_, _) => cell.SetSpeed(val);
            speedMenu.Items.Add(mi);
        }
        menu.Items.Add(speedMenu);

        Add(cell.IsMuted ? "取消静音" : "静音", () => cell.ToggleMute(), hasMedia, "M");
        Add("截图", () => _ = cell.TakeScreenshotAsync(), hasMedia, "S");
        Add(ReferenceEquals(_zoomedCell, cell) ? "还原格子大小" : "放大此格", () => ToggleZoom(cell), true, "F");
        Add("全屏 / 退出全屏", ToggleFullscreen, true, "F11");
        Add("还原画面缩放", cell.ResetZoom, cell.IsZoomed);
        Sep();
        Add("打开文件…", () => OpenFileToActiveCell(), true, "Ctrl+O");
        Add("打开文件夹…", () => OpenFolderToCell(cell));
        var path = cell.CurrentItem?.Path;
        bool isLocal = !string.IsNullOrEmpty(path) && !path.Contains("://", StringComparison.Ordinal);
        Add("在资源管理器中显示", () =>
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
            catch (Exception ex) { Log.Warn("打开资源管理器失败: " + ex.Message); }
        }, isLocal && File.Exists(path));
        Add("复制文件路径", () =>
        {
            try { Clipboard.SetText(path ?? ""); ShowToast("已复制路径"); }
            catch { }
        }, !string.IsNullOrEmpty(path));
        Sep();

        var favFile = new MenuItem { Header = "收藏当前文件", IsEnabled = isLocal && File.Exists(path) };
        var favFolder = new MenuItem { Header = "收藏当前文件夹", IsEnabled = isLocal && File.Exists(path) };
        foreach (var g in FavoritesService.Groups.ToList())
        {
            var group = g;
            var mf = new MenuItem { Header = group.Name };
            mf.Click += (_, _) =>
            {
                bool ok = FavoritesService.AddItem(group, Path.GetFileName(path!), path!, "file");
                ShowToast(ok ? $"已收藏到「{group.Name}」" : "已在收藏夹中");
            };
            favFile.Items.Add(mf);
            var md = new MenuItem { Header = group.Name };
            md.Click += (_, _) =>
            {
                var dir = Path.GetDirectoryName(path!);
                if (string.IsNullOrEmpty(dir)) return;
                var name = Path.GetFileName(dir.TrimEnd('\\', '/'));
                bool ok = FavoritesService.AddItem(group, string.IsNullOrEmpty(name) ? dir : name, dir, "folder");
                ShowToast(ok ? $"已收藏文件夹到「{group.Name}」" : "该文件夹已在收藏夹中");
            };
            favFolder.Items.Add(md);
        }
        menu.Items.Add(favFile);
        menu.Items.Add(favFolder);
        Sep();
        Add("清空播放列表", cell.ClearPlaylist, cell.Playlist.Count > 0);
        Add("关闭当前视频（清空此格）", cell.CloseCell, cell.Playlist.Count > 0 || cell.State != "Empty", HotkeyService.GetGesture("CloseCell"));
        Sep();
        Add("退出 MVLC", ExitApp);

        menu.IsOpen = true;
    }

    private void ExitApp()
    {
        _exiting = true;
        _inTray = false;
        _tray.Hide();
        Close();
    }

    // ================= 格子间拖动视频 =================

    private DragGhostWindow? _dragGhost;
    private DispatcherTimer? _dragTimer;
    private VideoCellControl? _dragSource;
    private VideoCellControl? _dragTargetCell;
    private FavoriteGroup? _dragTargetGroup;

    private void OnCellDragStarted(VideoCellControl source)
    {
        if (_locked || source.CurrentItem == null) return;
        _dragSource = source;
        _dragTargetCell = null;
        _dragTargetGroup = null;
        try
        {
            if (_dragGhost == null) _dragGhost = new DragGhostWindow { Owner = this };
            _dragGhost.SetText(source.CurrentItem.Title);
            MoveDragGhost();
            if (!_dragGhost.IsVisible) _dragGhost.Show();
            MoveDragGhost();
        }
        catch { }
        if (_dragTimer == null)
        {
            _dragTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(33) };
            _dragTimer.Tick += (_, _) => PollCellDrag();
        }
        _dragTimer.Start();
    }

    private void MoveDragGhost()
    {
        if (_dragGhost == null || !_dragGhost.IsVisible) return;
        try
        {
            if (!NativeMethods.GetCursorPos(out var pt)) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            _dragGhost.MoveTo(pt.X / dpi.DpiScaleX + 16, pt.Y / dpi.DpiScaleY + 18);
        }
        catch { }
    }

    private void PollCellDrag()
    {
        if (_dragSource == null)
        {
            _dragTimer?.Stop();
            return;
        }
        bool ldown = (NativeMethods.GetAsyncKeyState(0x01) & 0x8000) != 0;
        if (!ldown)
        {
            FinishCellDrag();
            return;
        }
        MoveDragGhost();
        if (!NativeMethods.GetCursorPos(out var pt)) return;

        VideoCellControl? hitCell = null;
        foreach (var c in _cells)
        {
            if (ReferenceEquals(c, _dragSource) || c.Visibility != Visibility.Visible || !c.IsVisible) continue;
            if (c.ActualWidth <= 0 || c.ActualHeight <= 0) continue;
            try
            {
                var p = c.PointToScreen(new Point(0, 0));
                var dpi = VisualTreeHelper.GetDpi(c);
                double w = c.ActualWidth * dpi.DpiScaleX;
                double h = c.ActualHeight * dpi.DpiScaleY;
                if (pt.X >= p.X && pt.X < p.X + w && pt.Y >= p.Y && pt.Y < p.Y + h)
                {
                    hitCell = c;
                    break;
                }
            }
            catch { }
        }
        if (!ReferenceEquals(hitCell, _dragTargetCell))
        {
            _dragTargetCell?.SetDropTarget(false);
            _dragTargetCell = hitCell;
            _dragTargetCell?.SetDropTarget(true);
        }
        FavoriteGroup? hitGroup = null;
        if (hitCell == null)
        {
            try { hitGroup = FileBrowser.GetFavoriteGroupAtScreenPoint(new Point(pt.X, pt.Y)); } catch { }
        }
        _dragTargetGroup = hitGroup;
    }

    private async void FinishCellDrag()
    {
        _dragTimer?.Stop();
        if (_dragGhost != null && _dragGhost.IsVisible) _dragGhost.Hide();
        _dragTargetCell?.SetDropTarget(false);
        var source = _dragSource;
        var targetCell = _dragTargetCell;
        var targetGroup = _dragTargetGroup;
        _dragSource = null;
        _dragTargetCell = null;
        _dragTargetGroup = null;
        if (source == null || source.CurrentItem == null) return;
        bool copy = (NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0;
        if (targetCell != null)
        {
            try
            {
                var paths = source.Playlist.Select(p => p.Path).ToList();
                int idx = source.CurrentIndex;
                if (paths.Count == 0) return;
                await targetCell.LoadPlaylistAsync(paths, idx);
                if (!copy) source.ClearPlaylist();
                ShowToast(copy ? $"已复制到格 {targetCell.CellNumber}" : $"已移动到格 {targetCell.CellNumber}");
            }
            catch (Exception ex)
            {
                Log.Warn("拖动视频到格子失败: " + ex.Message);
            }
        }
        else if (targetGroup != null)
        {
            var item = source.CurrentItem;
            bool isLocal = !item.Path.Contains("://", StringComparison.Ordinal);
            bool ok = FavoritesService.AddItem(targetGroup, item.Title, item.Path, isLocal ? "file" : "url");
            ShowToast(ok ? $"已收藏到「{targetGroup.Name}」" : "已在收藏夹中");
        }
    }

    // ================= 最前端方式 =================

    private void ApplyTopmost()
    {
        bool top = SettingsService.Current.TopmostMode switch
        {
            "Always" => true,
            "Playing" => _cells.Any(c => c.Visibility == Visibility.Visible && c.State == "Playing"),
            "Fullscreen" => _fullscreen,
            _ => false
        };
        if (Topmost != top) Topmost = top;
    }

    // ================= 面板显示 =================

    private void SetFileBrowserVisible(bool visible)
    {
        FileCol.Width = visible ? new GridLength(260) : new GridLength(0);
        FileBrowser.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ExpandFileBtn.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        if (SettingsService.Current.FileBrowserVisible != visible)
        {
            SettingsService.Current.FileBrowserVisible = visible;
            SettingsService.Save();
        }
        Dispatcher.BeginInvoke(new Action(RefreshPreviewPanelBounds), DispatcherPriority.Loaded);
    }

    private void SetPlaylistVisible(bool visible)
    {
        PlaylistCol.Width = visible ? new GridLength(240) : new GridLength(0);
        PlaylistPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ExpandPlaylistBtn.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        if (SettingsService.Current.PlaylistVisible != visible)
        {
            SettingsService.Current.PlaylistVisible = visible;
            SettingsService.Save();
        }
        Dispatcher.BeginInvoke(new Action(RefreshPreviewPanelBounds), DispatcherPriority.Loaded);
    }

    private void ToggleFileBrowser_Click(object sender, RoutedEventArgs e) => SetFileBrowserVisible(FileCol.Width.Value <= 0);

    private void TogglePlaylist_Click(object sender, RoutedEventArgs e) => SetPlaylistVisible(PlaylistCol.Width.Value <= 0);

    // ================= 工具栏 =================

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        if (!_fullscreen)
        {
            _prevState = WindowState;
            _prevStyle = WindowStyle;
            _prevResize = ResizeMode;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;
            _fullscreen = true;
        }
        else
        {
            WindowStyle = _prevStyle;
            ResizeMode = _prevResize;
            WindowState = _prevState;
            _fullscreen = false;
        }
        ApplyTopmost();
        UpdateStatus();
    }

    private void NewInstance_Click(object sender, RoutedEventArgs e) => LaunchNewInstance();

    private void LaunchNewInstance()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                ShowToast("已打开新实例窗口");
            }
        }
        catch (Exception ex)
        {
            Log.Error("启动新实例失败", ex);
            ShowToast("启动新实例失败：" + ex.Message);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsWindow { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            FileBrowser.ApplySettings();
            RegisterBossKey();
            ApplyTopmost();
            UpdateStatus();
            ShowToast("设置已保存");
        }
    }

    private void OnSettingsChangedExternal()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            ThemeService.Apply(SettingsService.Current.Theme);
            FileBrowser.ApplySettings();
            RegisterBossKey();
            ApplyTopmost();
            UpdateStatus();
        }));
    }

    // ================= 快捷键 =================

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_locked) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        var mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.None && !(key >= Key.F1 && key <= Key.F24) &&
            Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase or System.Windows.Controls.PasswordBox)
            return;
        if (key == Key.Space && mods == ModifierKeys.None)
        {
            if (PreviewPanel.IsOpen)
            {
                PreviewPanel.Close();
                e.Handled = true;
                return;
            }
            // 鼠标在格子上：空格 = 播放 / 暂停；在文件列表 / 播放列表里选中文件：空格 = 预览
            if (GetCellUnderMouse() == null)
            {
                if (FileBrowser.IsKeyboardFocusWithin)
                {
                    OpenPreviewFromSelection();
                    e.Handled = true;
                    return;
                }
                if (PlaylistPanel.IsKeyboardFocusWithin)
                {
                    OpenPreviewFromPlaylist();
                    e.Handled = true;
                    return;
                }
            }
        }
        if (key == Key.Escape && mods == ModifierKeys.None && PreviewPanel.IsOpen)
        {
            PreviewPanel.Close();
            e.Handled = true;
            return;
        }
        if (HandleKey(key, mods)) e.Handled = true;
    }

    // ================= 空格预览面板 =================

    private void OpenPreviewFromSelection()
    {
        var selected = FileBrowser.GetSelectedEntries();
        ShowPreviewPanel(() => PreviewPanel.ShowSelection(selected));
    }

    private void OpenPreviewFromPlaylist()
    {
        var row = PlaylistPanel.SelectedRow;
        ShowPreviewPanel(() =>
        {
            if (row == null)
            {
                PreviewPanel.ShowMessage("预览", "请先在播放列表里选中一个文件，再按空格预览。");
                return;
            }
            long size = 0;
            try { if (File.Exists(row.Path)) size = new FileInfo(row.Path).Length; } catch { }
            PreviewPanel.ShowFile(MediaTypes.DisplayName(row.Path), row.Path, size);
        });
    }

    private void ShowPreviewPanel(Action show)
    {
        foreach (var c in _cells)
        {
            c.SetOverlaySuppressed(true);
            c.SetVideoSurfaceVisible(false);
        }
        PositionPreviewPanelDefault();
        show();
    }

    private void PositionPreviewPanelDefault()
    {
        try
        {
            var p = CellArea.TranslatePoint(new Point(0, 0), MainArea);
            PreviewPanel.SetBounds(p.X, p.Y, CellArea.ActualWidth, CellArea.ActualHeight);
            PreviewPanel.ResetMoved();
        }
        catch { }
    }

    private void RefreshPreviewPanelBounds()
    {
        if (!PreviewPanel.IsOpen) return;
        if (!PreviewPanel.UserMoved) PositionPreviewPanelDefault();
        else PreviewPanel.ClampToHost();
    }

    private void OnPreviewPanelClosed()
    {
        foreach (var c in _cells)
        {
            c.SetVideoSurfaceVisible(true);
            c.SetOverlaySuppressed(false);
        }
    }

    private bool HandleKey(Key key, ModifierKeys mods)
    {
        if (key == Key.Escape && mods == ModifierKeys.None)
        {
            if (_zoomedCell != null) { ToggleZoom(_zoomedCell); return true; }
            if (_fullscreen) { ToggleFullscreen(); return true; }
            return false;
        }
        var action = HotkeyService.Match(key, mods);
        if (action == null) return false;
        ExecuteAction(action);
        return true;
    }

    private void ExecuteAction(string action)
    {
        switch (action)
        {
            case "Fullscreen": ToggleFullscreen(); return;
            case "ToggleFileBrowser": SetFileBrowserVisible(FileCol.Width.Value <= 0); return;
            case "TogglePlaylist": SetPlaylistVisible(PlaylistCol.Width.Value <= 0); return;
            case "NewInstance": LaunchNewInstance(); return;
            case "GlobalMute": GlobalMute(); return;
            case "GlobalUnmute": GlobalUnmute(); return;
            case "BossKey": ToggleBossKey(); return;
        }
        var cell = GetCurrentCellAndActivate();
        switch (action)
        {
            case "SpeedDown": cell?.StepSpeed(-1); break;
            case "SpeedUp": cell?.StepSpeed(1); break;
            case "SpeedReset": cell?.SetSpeed(1.0); break;
            case "PlayPause": cell?.TogglePlayPause(); break;
            case "Stop": cell?.Stop(); break;
            case "CloseCell": cell?.CloseCell(); break;
            case "SeekBack": cell?.SeekRelative(-5); break;
            case "SeekForward": cell?.SeekRelative(5); break;
            case "SeekBackLong": cell?.SeekRelative(-30); break;
            case "SeekForwardLong": cell?.SeekRelative(30); break;
            case "VolumeUp": cell?.VolumeStep(5); break;
            case "VolumeDown": cell?.VolumeStep(-5); break;
            case "Mute": cell?.ToggleMute(); break;
            case "Prev": if (cell != null) _ = cell.PrevAsync(); break;
            case "Next": if (cell != null) _ = cell.NextAsync(); break;
            case "Screenshot": if (cell != null) _ = cell.TakeScreenshotAsync(); break;
            case "ZoomCell": if (cell != null) ToggleZoom(cell); break;
            case "OpenFile": OpenFileToActiveCell(); break;
        }
    }

    // ================= 锁屏 =================

    private void ShowLock()
    {
        _locked = true;
        LockOverlay.Visibility = Visibility.Visible;
        LockPwdBox.Clear();
        LockErrorText.Text = "";
        Dispatcher.BeginInvoke(new Action(() => LockPwdBox.Focus()), DispatcherPriority.Input);
    }

    private void Unlock_Click(object sender, RoutedEventArgs e) => TryUnlock();

    private void LockPwdBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            TryUnlock();
            e.Handled = true;
        }
    }

    private void TryUnlock()
    {
        if (PasswordService.Verify(LockPwdBox.Password))
        {
            _locked = false;
            LockOverlay.Visibility = Visibility.Collapsed;
            Focus();
            if (_pendingArgs.Length > 0)
            {
                var a = _pendingArgs;
                _pendingArgs = Array.Empty<string>();
                _ = DistributeFilesAsync(a);
            }
        }
        else
        {
            LockErrorText.Text = "密码不正确，请重试";
            LockPwdBox.SelectAll();
            LockPwdBox.Focus();
        }
    }

    // ================= 状态栏 =================

    private void ShowToast(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => ShowToast(message)));
            return;
        }
        StatusText.Text = message;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void UpdateStatus()
    {
        if (_locked) return;
        var cell = _activeCell;
        if (cell == null)
        {
            StatusText.Text = "就绪";
            return;
        }
        string stateText = cell.State switch
        {
            "Empty" => "空格子",
            "Loading" => "加载中…",
            "Playing" => "播放中",
            "Paused" => "已暂停",
            "Stopped" => "已停止",
            "Ended" => "播放结束",
            "Error" => "出错",
            _ => cell.State
        };
        var title = cell.CurrentItem?.Title ?? "空格子";
        var parts = new List<string> { $"格 {cell.CellNumber}", title, stateText, VideoCellControl.FormatSpeed(cell.Speed) };
        if (cell.CurrentItem != null) parts.Add($"已播放 {PlayCountService.Get(cell.CurrentItem.Path)} 次");
        if (cell.Playlist.Count > 1) parts.Add($"列表 {cell.CurrentIndex + 1}/{cell.Playlist.Count}");
        if (ReferenceEquals(_zoomedCell, cell)) parts.Add("已放大");
        StatusText.Text = string.Join(" · ", parts);
    }

    private string? _selFileName;
    private long _selFileSize;
    private string? _selFilePath;

    private void OnFileSelectionChanged(string? name, long size, string? path)
    {
        _selFileName = name;
        _selFileSize = size;
        _selFilePath = path;
        UpdateStatusRight();
    }

    private void OnPlayCountChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => { UpdateStatusRight(); UpdateStatus(); }));
            return;
        }
        UpdateStatusRight();
        UpdateStatus();
    }

    private void UpdateStatusRight()
    {
        if (string.IsNullOrEmpty(_selFileName) || string.IsNullOrEmpty(_selFilePath))
        {
            StatusRightText.Text = "";
            return;
        }
        var parts = new List<string> { _selFileName };
        if (_selFileSize > 0) parts.Add(MediaTypes.FormatSize(_selFileSize));
        parts.Add($"已播放 {PlayCountService.Get(_selFilePath)} 次");
        StatusRightText.Text = string.Join(" · ", parts);
    }

    // ================= 关闭 =================

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_exiting && !_inTray)
        {
            var closeAction = SettingsService.Current.NormalizedCloseAction();
            if (closeAction == "Tray")
            {
                e.Cancel = true;
                MinimizeToTray(true);
                return;
            }
            if (closeAction == "Taskbar" && WindowState != WindowState.Minimized)
            {
                e.Cancel = true;
                MinimizeToTaskbarOnClose();
                return;
            }
        }
        SettingsService.Changed -= OnSettingsChangedExternal;
        ThemeService.ThemeChanged -= UpdateTitleBarTheme;
        if (_bossHotkeyRegistered && _hwnd != IntPtr.Zero)
        {
            try { NativeMethods.UnregisterHotKey(_hwnd, BossHotkeyId); } catch { }
            _bossHotkeyRegistered = false;
        }
        var s = SettingsService.Current;
        if (!_fullscreen)
        {
            s.WindowMaximized = WindowState == WindowState.Maximized;
            if (WindowState == WindowState.Normal)
            {
                s.WindowLeft = Left;
                s.WindowTop = Top;
                s.WindowWidth = Width;
                s.WindowHeight = Height;
            }
        }
        SettingsService.Save();
        foreach (var c in _cells) c.Shutdown();
        JobObject.TerminateAll();
        _tray.Dispose();
    }
}
