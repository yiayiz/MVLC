using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Mvlc.Controls;
using Mvlc.Services;

namespace Mvlc.Views;

/// <summary>格子底部的悬浮操作栏（独立透明窗口，避免 WPF 与 mpv 原生窗口的 airspace 问题）。</summary>
public partial class CellOverlayWindow : Window
{
    public const double BarHeight = 48;

    private readonly VideoCellControl _cell;
    private bool _suppressSeek;
    private bool _suppressVolume;
    private bool _seeking;
    private bool _trackDragging;

    public bool IsSeeking => _seeking;

    public event Action<double>? SeekPreview;
    public event Action<double>? SeekCommit;
    public event Action? CellActivated;
    public event Action<string[]>? FilesDropped;
    public event Action? PointerEntered;
    public event Action? PointerLeft;
    public event Action? ContextMenuRequested;

    public CellOverlayWindow(VideoCellControl cell)
    {
        _cell = cell;
        InitializeComponent();
        SeekSlider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => _seeking = true));
        SeekSlider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => CommitSeek()));
        SeekSlider.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => CommitSeek()), true);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex | NativeMethods.WS_EX_NOACTIVATE | 0x80));
        }
        catch { }
    }

    public void SetBounds(double left, double top, double width, double height)
    {
        Left = left;
        Top = top;
        Width = Math.Max(140, width);
        Height = height;
    }

    public void SetPlaying(bool playing) => PlayBtn.Content = playing ? "\uE769" : "\uE768";

    public void SetTitle(string title, string? tip)
    {
        TitleText.Text = title;
        TitleText.ToolTip = null;
    }

    public void SetTime(string text) => TimeText.Text = text;

    public void SetSpeed(string text) => SpeedBtn.Content = text;

    public void SetMute(bool muted) => MuteBtn.Content = muted ? "\uE74F" : "\uE767";

    public void SetVolume(int v)
    {
        _suppressVolume = true;
        VolumeSlider.Value = Math.Clamp(v, 0, 100);
        _suppressVolume = false;
    }

    public void SetSeek(double value)
    {
        if (_seeking)
        {
            if (Mouse.LeftButton == MouseButtonState.Pressed) return;
            CommitSeek();
        }
        _suppressSeek = true;
        SeekSlider.Value = Math.Clamp(value, 0, 1000);
        _suppressSeek = false;
    }

    /// <summary>标题在操作栏里放不下（被截断或操作栏太窄没显示标题）时返回 true，用于在画面顶部漂浮显示完整标题。</summary>
    public bool IsTitleTruncated()
    {
        var text = TitleText.Text;
        if (string.IsNullOrEmpty(text)) return false;
        if (TitleText.Visibility != Visibility.Visible) return true;
        if (TitleText.ActualWidth <= 1) return false;
        try
        {
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(TitleText.FontFamily, TitleText.FontStyle, TitleText.FontWeight, TitleText.FontStretch),
                TitleText.FontSize, Brushes.White, VisualTreeHelper.GetDpi(TitleText).PixelsPerDip);
            return ft.Width > TitleText.ActualWidth + 1;
        }
        catch
        {
            return false;
        }
    }

    public void UpdateResponsive(double width)
    {
        // 播放 / 停止 / 上一个 / 下一个 / 倍速 / 静音 / 放大 / 关闭 在任何布局下都显示；
        // 标题、时间、音量条在窄格子里隐藏，把空间让给按钮。
        bool full = width >= 560;
        bool medium = width >= 330 && width < 560;
        StopBtn.Visibility = Visibility.Visible;
        PrevBtn.Visibility = Visibility.Visible;
        NextBtn.Visibility = Visibility.Visible;
        SpeedBtn.Visibility = Visibility.Visible;
        MuteBtn.Visibility = Visibility.Visible;
        ZoomBtn.Visibility = Visibility.Visible;
        CloseBtn.Visibility = Visibility.Visible;
        PlayBtn.Visibility = Visibility.Visible;
        VolumeSlider.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        TitleText.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        TimeText.Visibility = full || medium ? Visibility.Visible : Visibility.Collapsed;
        TimeText.FontSize = width < 430 ? 10 : 11;
        TimeText.Margin = width < 430 ? new Thickness(2, 0, 4, 0) : new Thickness(2, 0, 6, 0);
        ButtonRow.Margin = width < 330 ? new Thickness(2, 0, 2, 0) : new Thickness(4, 0, 4, 0);
        SpeedBtn.Padding = width < 330 ? new Thickness(3, 0, 3, 0) : new Thickness(6, 0, 6, 0);
    }

    private void CommitSeek()
    {
        if (!_seeking) return;
        _seeking = false;
        SeekCommit?.Invoke(SeekSlider.Value / 1000.0);
    }

    private void Root_MouseDown(object sender, MouseButtonEventArgs e) => CellActivated?.Invoke();

    private void Root_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ContextMenuRequested?.Invoke();
    }

    private void Root_MouseEnter(object sender, MouseEventArgs e) => PointerEntered?.Invoke();

    private void Root_MouseLeave(object sender, MouseEventArgs e) => PointerLeft?.Invoke();

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Root_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            e.Handled = true;
            FilesDropped?.Invoke(files);
        }
    }

    private void PlayBtn_Click(object sender, RoutedEventArgs e) => _cell.TogglePlayPause();

    private void StopBtn_Click(object sender, RoutedEventArgs e) => _cell.Stop();

    private void PrevBtn_Click(object sender, RoutedEventArgs e) => _ = _cell.PrevAsync();

    private void NextBtn_Click(object sender, RoutedEventArgs e) => _ = _cell.NextAsync();

    private void MuteBtn_Click(object sender, RoutedEventArgs e) => _cell.ToggleMute();

    private void ZoomBtn_Click(object sender, RoutedEventArgs e) => _cell.RequestZoom();

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => _cell.CloseCell();

    private void SpeedBtn_Click(object sender, RoutedEventArgs e) => _cell.ShowSpeedMenu(SpeedBtn);

    private void SeekSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSeek) return;
        _seeking = true;
        SeekPreview?.Invoke(e.NewValue / 1000.0);
    }

    private Track? SeekTrack => SeekSlider.Template?.FindName("PART_Track", SeekSlider) as Track;

    private void SeekSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var track = SeekTrack;
        if (track == null) return;
        if (track.Thumb != null && track.Thumb.IsMouseOver) return;
        _trackDragging = true;
        _seeking = true;
        SeekSlider.CaptureMouse();
        SetSeekFromSliderPoint(e.GetPosition(SeekSlider));
        e.Handled = true;
    }

    private void SeekSlider_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_trackDragging) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndTrackDrag();
            return;
        }
        SetSeekFromSliderPoint(e.GetPosition(SeekSlider));
        e.Handled = true;
    }

    private void SeekSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_trackDragging) return;
        EndTrackDrag();
        e.Handled = true;
    }

    private void SeekSlider_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_trackDragging) EndTrackDrag();
    }

    private void SetSeekFromSliderPoint(Point pt)
    {
        double w = SeekSlider.ActualWidth;
        if (w <= 1) return;
        double thumb = 15;
        var track = SeekTrack;
        if (track?.Thumb != null && track.Thumb.ActualWidth > 0) thumb = track.Thumb.ActualWidth;
        double usable = Math.Max(1, w - thumb);
        double ratio = Math.Clamp((pt.X - thumb / 2) / usable, 0, 1);
        SeekSlider.Value = SeekSlider.Minimum + ratio * (SeekSlider.Maximum - SeekSlider.Minimum);
    }

    private void EndTrackDrag()
    {
        if (!_trackDragging) return;
        _trackDragging = false;
        if (SeekSlider.IsMouseCaptured) SeekSlider.ReleaseMouseCapture();
        CommitSeek();
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressVolume) return;
        _cell.SetVolume((int)Math.Round(e.NewValue));
    }
}
