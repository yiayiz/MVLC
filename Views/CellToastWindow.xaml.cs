using System.Windows;
using System.Windows.Interop;
using Mvlc.Services;

namespace Mvlc.Views;

/// <summary>格子左上角的浅黄色提示（快进 / 快退等），点击穿透，1 秒后自动隐藏。</summary>
public partial class CellToastWindow : Window
{
    public CellToastWindow()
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

    public void SetBounds(double left, double top, double width, double height)
    {
        Left = left;
        Top = top;
        Width = Math.Max(60, width);
        Height = height;
    }

    public void SetText(string text) => ToastText.Text = text;
}
