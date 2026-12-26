using System.Windows;
using System.Windows.Interop;
using Mvlc.Services;

namespace Mvlc.Views;

/// <summary>从格子拖动视频时跟随鼠标的小标签（点击穿透）。</summary>
public partial class DragGhostWindow : Window
{
    public DragGhostWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE,
                new IntPtr(ex | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT | 0x80));
        }
        catch { }
    }

    public void SetText(string text)
    {
        GhostText.Text = text;
        SizeToContent = SizeToContent.WidthAndHeight;
    }

    public void MoveTo(double left, double top)
    {
        Left = left;
        Top = top;
    }
}
