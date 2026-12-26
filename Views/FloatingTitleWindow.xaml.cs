using System.Windows;
using System.Windows.Interop;
using Mvlc.Services;

namespace Mvlc.Views;

/// <summary>画面顶部的漂浮标题（浅黄色文字，点击穿透，随操作栏一起显示/隐藏）。</summary>
public partial class FloatingTitleWindow : Window
{
    public FloatingTitleWindow()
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
        Width = Math.Max(80, width);
        Height = height;
    }

    public void SetTitle(string title)
    {
        if (!string.Equals(TitleText.Text, title, StringComparison.Ordinal)) TitleText.Text = title;
    }
}
