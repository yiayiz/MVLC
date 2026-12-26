using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mvlc.Services;

namespace Mvlc.Controls;

/// <summary>
/// 空格预览面板：浮在视频格子区域上方（可按住拖动移动，左侧文件列表保持可见）。
/// 视频显示 _previewimg\视频文件名.jpg 九宫格大图（没有时现场生成）；图片直接显示原图。
/// 默认适应高度；Ctrl+滚轮以鼠标位置为中心缩放，放大后可拖动平移；空格或 Esc 收起。
/// </summary>
public partial class PreviewPanel : UserControl
{
    private enum FitKind { None, Width, Height }

    private static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff", ".ico"
    };

    private const double MinZoom = 0.10;
    private const double MaxZoom = 2.00;

    private int _token;
    private BitmapSource? _bitmap;
    private double _zoom = 1.0;
    private double _naturalW;
    private double _naturalH;
    private FitKind _fitKind = FitKind.None;
    private CancellationTokenSource? _genCts;
    private bool _suppressSlider;
    private bool _sliderDriving;

    private FrameworkElement? _host;
    private bool _userMoved;
    private bool _draggingPanel;
    private UIElement? _dragSource;
    private Point _dragStartHost;
    private double _dragStartX;
    private double _dragStartY;
    private bool _panning;
    private Point _panStart;
    private double _panStartH;
    private double _panStartV;

    public bool IsOpen => Visibility == Visibility.Visible;
    public bool UserMoved => _userMoved;

    /// <summary>面板所在容器（用于限制拖动范围）。</summary>
    public FrameworkElement? Host
    {
        get => _host;
        set => _host = value;
    }

    public event Action? Closed;

    public PreviewPanel()
    {
        InitializeComponent();
    }

    // ================= 位置 / 拖动 =================

    public void SetBounds(double x, double y, double w, double h)
    {
        Width = Math.Max(360, w);
        Height = Math.Max(220, h);
        Margin = new Thickness(x, y, 0, 0);
    }

    public void ResetMoved() => _userMoved = false;

    public void ClampToHost()
    {
        if (_host == null) return;
        double maxX = Math.Max(0, _host.ActualWidth - Width);
        double maxY = Math.Max(0, _host.ActualHeight - Height);
        double x = Math.Clamp(Margin.Left, 0, maxX);
        double y = Math.Clamp(Margin.Top, 0, maxY);
        if (Math.Abs(x - Margin.Left) > 0.1 || Math.Abs(y - Margin.Top) > 0.1)
            Margin = new Thickness(x, y, 0, 0);
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        StartPanelDrag(HeaderBar, e);
    }

    private void Header_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingPanel) MovePanelDrag(e);
    }

    private void Header_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        EndPanelDrag();
    }

    private void Header_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_draggingPanel && ReferenceEquals(_dragSource, HeaderBar)) EndPanelDrag();
    }

    private void StartPanelDrag(UIElement source, MouseButtonEventArgs e)
    {
        if (_host == null) return;
        _draggingPanel = true;
        _dragSource = source;
        _dragStartHost = e.GetPosition(_host);
        _dragStartX = Margin.Left;
        _dragStartY = Margin.Top;
        source.CaptureMouse();
        e.Handled = true;
    }

    private void MovePanelDrag(MouseEventArgs e)
    {
        if (!_draggingPanel || _host == null) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndPanelDrag();
            return;
        }
        var cur = e.GetPosition(_host);
        double x = _dragStartX + (cur.X - _dragStartHost.X);
        double y = _dragStartY + (cur.Y - _dragStartHost.Y);
        double maxX = Math.Max(0, _host.ActualWidth - Width);
        double maxY = Math.Max(0, _host.ActualHeight - Height);
        x = Math.Clamp(x, 0, maxX);
        y = Math.Clamp(y, 0, maxY);
        if (Math.Abs(x - Margin.Left) > 0.01 || Math.Abs(y - Margin.Top) > 0.01)
        {
            Margin = new Thickness(x, y, 0, 0);
            _userMoved = true;
        }
    }

    private void EndPanelDrag()
    {
        if (!_draggingPanel) return;
        _draggingPanel = false;
        var src = _dragSource;
        _dragSource = null;
        try
        {
            if (src != null && src.IsMouseCaptured) src.ReleaseMouseCapture();
        }
        catch { }
    }

    private void EndPan()
    {
        if (!_panning) return;
        _panning = false;
        try
        {
            if (Scroll.IsMouseCaptured) Scroll.ReleaseMouseCapture();
        }
        catch { }
    }

    // ================= 显示 / 关闭 =================

    public void Close()
    {
        if (!IsOpen) return;
        _token++;
        try { _genCts?.Cancel(); } catch { }
        _genCts = null;
        EndPanelDrag();
        EndPan();
        Mouse.OverrideCursor = null;
        Visibility = Visibility.Collapsed;
        ClearImage();
        MessageText.Visibility = Visibility.Collapsed;
        TitleText.Text = "";
        InfoText.Text = "";
        StatusText.Text = "";
        Closed?.Invoke();
    }

    public void ShowSelection(IReadOnlyList<FileEntry> selected)
    {
        if (selected.Count == 0)
        {
            ShowMessage("预览", "没有选中的文件。请先在文件列表里选中一个文件，再按空格预览。");
            return;
        }
        if (selected.Count > 1)
        {
            ShowMessage($"已选中 {selected.Count} 项", "请只选中一个文件再按空格预览。");
            return;
        }
        var e = selected[0];
        if (e.IsFolder)
        {
            ShowMessage(e.Name, "文件夹不支持预览。");
            return;
        }
        ShowFile(e.Name, e.FullPath, e.Size);
    }

    public void ShowMessage(string title, string message)
    {
        _token++;
        try { _genCts?.Cancel(); } catch { }
        _genCts = null;
        Mouse.OverrideCursor = null;
        Visibility = Visibility.Visible;
        TitleText.Text = title;
        InfoText.Text = "";
        StatusText.Text = "";
        SetMessage(message);
    }

    public void ShowFile(string name, string fullPath, long size)
    {
        _token++;
        int token = _token;
        try { _genCts?.Cancel(); } catch { }
        _genCts = null;
        Mouse.OverrideCursor = null;
        Visibility = Visibility.Visible;
        TitleText.Text = name;
        InfoText.Text = BuildInfo(fullPath, size);
        StatusText.Text = "";
        ClearImage();
        MessageText.Visibility = Visibility.Collapsed;

        if (fullPath.Contains("://", StringComparison.Ordinal) || !File.Exists(fullPath))
        {
            SetMessage("路径不存在或不是本地文件：" + fullPath);
            return;
        }
        var ext = Path.GetExtension(fullPath);
        if (ImageExt.Contains(ext))
        {
            ShowImageFile(fullPath, "图片");
            return;
        }
        if (MediaTypes.IsVideoFile(fullPath))
        {
            _ = ShowVideoAsync(fullPath, token);
            return;
        }
        SetMessage("不支持预览此类型文件。");
    }

    private static string BuildInfo(string path, long size)
    {
        var parts = new List<string>();
        var ext = Path.GetExtension(path);
        if (MediaTypes.IsVideoFile(path)) parts.Add("视频");
        else if (ImageExt.Contains(ext)) parts.Add("图片");
        else if (MediaTypes.IsAudioFile(path)) parts.Add("音频");
        else parts.Add("文件");
        var extText = ext.TrimStart('.').ToUpperInvariant();
        if (extText.Length > 0) parts.Add(extText);
        if (size > 0) parts.Add(MediaTypes.FormatSize(size));
        try
        {
            if (File.Exists(path)) parts.Add(File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm"));
        }
        catch { }
        return string.Join(" · ", parts);
    }

    private async Task ShowVideoAsync(string path, int token)
    {
        if (!SettingsService.Current.VideoPluginEnabled)
        {
            SetMessage("视频九宫格插件已关闭\n可在 设置 → 插件 中开启");
            return;
        }
        var cached = GridPreviewService.TryGetGrid(path);
        if (cached != null)
        {
            ShowImageFile(cached, "九宫格：9 个时间点");
            return;
        }
        StatusText.Text = "正在生成…";
        SetMessage("正在生成…");
        Mouse.OverrideCursor = Cursors.Wait;
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        _genCts = cts;
        GridResult result;
        try
        {
            result = await GridPreviewService.GenerateGridAsync(path, cts.Token);
        }
        catch (Exception ex)
        {
            result = new GridResult(false, null, ex.Message, 0);
        }
        finally
        {
            if (ReferenceEquals(_genCts, cts))
            {
                _genCts = null;
                Mouse.OverrideCursor = null;
            }
            cts.Dispose();
        }
        if (token != _token || !IsOpen) return;
        if (result.Ok && result.Path != null && File.Exists(result.Path))
        {
            ShowImageFile(result.Path, "九宫格：9 个时间点");
            StatusText.Text = result.Message == "已有预览图"
                ? "九宫格：9 个时间点"
                : $"九宫格：9 个时间点 · {result.Message}";
            PreviewService.NotifyReady(path);
        }
        else
        {
            StatusText.Text = "";
            SetMessage("生成失败：" + result.Message);
        }
    }

    private void ShowImageFile(string path, string status)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            SetBitmap(bmp);
            StatusText.Text = status;
            MessageText.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            StatusText.Text = "";
            SetMessage("无法加载图片：" + ex.Message);
        }
    }

    private void SetBitmap(BitmapSource bmp)
    {
        _bitmap = bmp;
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
        _naturalW = bmp.PixelWidth / sx;
        _naturalH = bmp.PixelHeight / sy;
        PreviewImage.Source = bmp;
        PreviewImage.Visibility = Visibility.Visible;
        MessageText.Visibility = Visibility.Collapsed;
        _fitKind = FitKind.Height;
        FitInternal();
    }

    // ================= 缩放 =================

    private void FitInternal()
    {
        if (_bitmap == null) return;
        double vw = Scroll.ViewportWidth > 0 ? Scroll.ViewportWidth : Scroll.ActualWidth;
        double vh = Scroll.ViewportHeight > 0 ? Scroll.ViewportHeight : Scroll.ActualHeight;
        if (_fitKind == FitKind.Width)
        {
            if (vw <= 0) { _zoom = 1.0; ApplyZoom(); return; }
            _zoom = Math.Clamp(vw / Math.Max(1, _naturalW), MinZoom, MaxZoom);
        }
        else
        {
            if (vh <= 0) { _zoom = 1.0; ApplyZoom(); return; }
            _zoom = Math.Clamp(vh / Math.Max(1, _naturalH), MinZoom, MaxZoom);
        }
        ApplyZoom();
        Scroll.ScrollToHorizontalOffset(0);
        Scroll.ScrollToVerticalOffset(0);
    }

    private void ApplyZoom()
    {
        if (_bitmap == null) return;
        PreviewImage.Width = Math.Max(1, _naturalW * _zoom);
        PreviewImage.Height = Math.Max(1, _naturalH * _zoom);
        ZoomText.Text = Math.Round(_zoom * 100) + "%";
        if (!_sliderDriving)
        {
            _suppressSlider = true;
            ZoomSlider.Value = Math.Clamp(Math.Round(_zoom * 100), ZoomSlider.Minimum, ZoomSlider.Maximum);
            _suppressSlider = false;
        }
        UpdateCursor();
    }

    private void UpdateCursor()
    {
        Scroll.Cursor = _bitmap != null && IsScrollable() ? Cursors.Hand : Cursors.SizeAll;
    }

    private bool IsScrollable()
    {
        if (_bitmap == null) return false;
        double vw = Scroll.ViewportWidth > 0 ? Scroll.ViewportWidth : Scroll.ActualWidth;
        double vh = Scroll.ViewportHeight > 0 ? Scroll.ViewportHeight : Scroll.ActualHeight;
        return _naturalW * _zoom > vw + 0.5 || _naturalH * _zoom > vh + 0.5;
    }

    /// <summary>以视口坐标 viewportPos 为锚点缩放（保持鼠标指向的图片位置不动）。</summary>
    internal void ZoomAt(Point viewportPos, double factor)
    {
        if (_bitmap == null) return;
        double oldZoom = _zoom;
        double newZoom = Math.Clamp(oldZoom * factor, MinZoom, MaxZoom);
        if (Math.Abs(newZoom - oldZoom) < 0.0001) return;
        double imgX = (Scroll.HorizontalOffset + viewportPos.X) / oldZoom;
        double imgY = (Scroll.VerticalOffset + viewportPos.Y) / oldZoom;
        _zoom = newZoom;
        _fitKind = FitKind.None;
        ApplyZoom();
        Scroll.UpdateLayout();
        Scroll.ScrollToHorizontalOffset(imgX * newZoom - viewportPos.X);
        Scroll.ScrollToVerticalOffset(imgY * newZoom - viewportPos.Y);
    }

    private void SetZoom(double zoom)
    {
        if (_bitmap == null) return;
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        double vw = Scroll.ViewportWidth > 0 ? Scroll.ViewportWidth : Scroll.ActualWidth;
        double vh = Scroll.ViewportHeight > 0 ? Scroll.ViewportHeight : Scroll.ActualHeight;
        ZoomAt(new Point(vw / 2, vh / 2), zoom / _zoom);
    }

    private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSlider || _bitmap == null) return;
        _sliderDriving = true;
        try { SetZoom(e.NewValue / 100.0); }
        finally { _sliderDriving = false; }
    }

    private void ZoomPreset_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string s && double.TryParse(s, out var pct)) SetZoom(pct / 100.0);
    }

    private void FitWidth_Click(object sender, RoutedEventArgs e)
    {
        if (_bitmap == null) return;
        _fitKind = FitKind.Width;
        FitInternal();
    }

    private void FitHeight_Click(object sender, RoutedEventArgs e)
    {
        if (_bitmap == null) return;
        _fitKind = FitKind.Height;
        FitInternal();
    }

    private void ToggleDoubleClickZoom()
    {
        if (_bitmap == null) return;
        if (Math.Abs(_zoom - 1.0) < 0.01)
        {
            _fitKind = FitKind.Height;
            FitInternal();
        }
        else
        {
            _fitKind = FitKind.None;
            _zoom = 1.0;
            ApplyZoom();
        }
    }

    private void Scroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (_bitmap == null) return;
        e.Handled = true;
        ZoomAt(e.GetPosition(Scroll), e.Delta > 0 ? 1.15 : 1 / 1.15);
    }

    private void Scroll_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_bitmap != null && _fitKind != FitKind.None) FitInternal();
    }

    // ================= 图片区拖动：放大后平移，未放大时移动面板 =================

    private static bool IsInScrollBar(DependencyObject? d)
    {
        try
        {
            while (d != null)
            {
                if (d is ScrollBar) return true;
                d = VisualTreeHelper.GetParent(d);
            }
        }
        catch { }
        return false;
    }

    private void Scroll_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInScrollBar(e.OriginalSource as DependencyObject)) return;
        if (e.ClickCount == 2)
        {
            if (_bitmap != null)
            {
                e.Handled = true;
                ToggleDoubleClickZoom();
            }
            return;
        }
        if (_bitmap != null && IsScrollable())
        {
            _panning = true;
            _panStart = e.GetPosition(Scroll);
            _panStartH = Scroll.HorizontalOffset;
            _panStartV = Scroll.VerticalOffset;
            Scroll.CaptureMouse();
            e.Handled = true;
        }
        else
        {
            StartPanelDrag(Scroll, e);
        }
    }

    private void Scroll_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_panning)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndPan();
                return;
            }
            var cur = e.GetPosition(Scroll);
            Scroll.ScrollToHorizontalOffset(_panStartH - (cur.X - _panStart.X));
            Scroll.ScrollToVerticalOffset(_panStartV - (cur.Y - _panStart.Y));
            e.Handled = true;
        }
        else if (_draggingPanel)
        {
            MovePanelDrag(e);
        }
    }

    private void Scroll_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_panning) EndPan();
        else if (_draggingPanel) EndPanelDrag();
    }

    private void Scroll_LostMouseCapture(object sender, MouseEventArgs e)
    {
        _panning = false;
        if (_draggingPanel && ReferenceEquals(_dragSource, Scroll)) EndPanelDrag();
    }

    // ================= 清理 =================

    private void ClearImage()
    {
        PreviewImage.Source = null;
        PreviewImage.Visibility = Visibility.Collapsed;
        PreviewImage.Width = double.NaN;
        PreviewImage.Height = double.NaN;
        _bitmap = null;
        _fitKind = FitKind.None;
        ZoomText.Text = "";
        _suppressSlider = true;
        ZoomSlider.Value = 100;
        _suppressSlider = false;
        UpdateCursor();
    }

    private void SetMessage(string text)
    {
        ClearImage();
        MessageText.Text = text;
        MessageText.Visibility = Visibility.Visible;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
