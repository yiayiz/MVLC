using System.Runtime.InteropServices;
using System.Windows.Interop;
using Mvlc.Services;

namespace Mvlc.Controls;

/// <summary>承载 mpv 子窗口的原生宿主窗口（HwndHost）。</summary>
public sealed class MpvHost : HwndHost
{
    private const string ClassName = "MvlcVideoHost";
    private static bool _classRegistered;
    private static NativeMethods.WndProcDelegate? _wndProcKeepAlive;
    private IntPtr _hwnd;

    public IntPtr HostHandle => _hwnd;

    /// <summary>宿主窗口收到按键时转发（焦点落在宿主 HWND 上的情况）。</summary>
    public event Action<int>? KeyDownForwarded;

    private static void EnsureClass()
    {
        if (_classRegistered) return;
        _wndProcKeepAlive = HostWndProc;
        var wc = new NativeMethods.WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEX>(),
            style = 0,
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcKeepAlive),
            hInstance = NativeMethods.GetModuleHandle(null),
            hCursor = NativeMethods.LoadCursor(IntPtr.Zero, (IntPtr)32512),
            hbrBackground = NativeMethods.GetStockObject(4),
            lpszClassName = ClassName
        };
        NativeMethods.RegisterClassEx(ref wc);
        _classRegistered = true;
    }

    private static IntPtr HostWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        EnsureClass();
        _hwnd = NativeMethods.CreateWindowEx(
            0, ClassName, "",
            NativeMethods.WS_CHILD | NativeMethods.WS_VISIBLE | NativeMethods.WS_CLIPCHILDREN | NativeMethods.WS_CLIPSIBLINGS,
            0, 0, 16, 16, hwndParent.Handle, IntPtr.Zero, NativeMethods.GetModuleHandle(null), IntPtr.Zero);
        return new HandleRef(this, _hwnd);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        if (hwnd.Handle != IntPtr.Zero)
        {
            NativeMethods.DestroyWindow(hwnd.Handle);
        }
        _hwnd = IntPtr.Zero;
    }

    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_KEYDOWN = 0x0100;
        const int WM_SYSKEYDOWN = 0x0104;
        if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
        {
            KeyDownForwarded?.Invoke(wParam.ToInt32());
        }
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    public List<IntPtr> GetChildWindows()
    {
        var list = new List<IntPtr>();
        if (_hwnd == IntPtr.Zero) return list;
        NativeMethods.EnumChildWindows(_hwnd, (h, _) => { list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }

    /// <summary>直接显示 / 隐藏宿主原生窗口（空格预览面板盖在格子上方时用，避免原生窗口穿透 WPF 内容）。</summary>
    public void SetNativeVisible(bool visible)
    {
        if (_hwnd == IntPtr.Zero) return;
        NativeMethods.ShowWindow(_hwnd, visible ? 5 /*SW_SHOW*/ : 0 /*SW_HIDE*/);
    }

    /// <summary>让所有子窗口铺满宿主客户区（mpv 正常会自动跟随，这里是兜底）。</summary>
    public void FitChildrenToHost()
    {
        if (_hwnd == IntPtr.Zero) return;
        if (!NativeMethods.GetClientRect(_hwnd, out var rc)) return;
        int w = Math.Max(1, rc.Right - rc.Left);
        int h = Math.Max(1, rc.Bottom - rc.Top);
        foreach (var child in GetChildWindows())
        {
            NativeMethods.SetWindowPos(child, IntPtr.Zero, 0, 0, w, h,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
            NativeMethods.EnableWindow(child, true);
        }
    }

    /// <summary>mpv 以 --wid 嵌入时创建的子窗口默认是禁用状态（收不到鼠标消息），需要重新启用。</summary>
    public void EnableChildren()
    {
        if (_hwnd == IntPtr.Zero) return;
        foreach (var child in GetChildWindows())
        {
            NativeMethods.EnableWindow(child, true);
            if (_subclassed.Add(child))
            {
                lock (SubclassMap)
                {
                    SubclassMap[child] = this;
                }
                NativeMethods.SetWindowSubclass(child, _subclassProc, 1, IntPtr.Zero);
            }
        }
    }

    private static readonly NativeMethods.SubclassProc _subclassProc = ChildSubclassProc;
    private static readonly Dictionary<IntPtr, MpvHost> SubclassMap = new();
    private readonly HashSet<IntPtr> _subclassed = new();

    /// <summary>焦点落在 mpv 子窗口上时，把按键转发给 WPF 处理快捷键。</summary>
    private static IntPtr ChildSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, UIntPtr uIdSubclass, IntPtr dwRefData)
    {
        const uint WM_KEYDOWN = 0x0100;
        const uint WM_SYSKEYDOWN = 0x0104;
        if (uMsg == WM_KEYDOWN || uMsg == WM_SYSKEYDOWN)
        {
            MpvHost? host = null;
            lock (SubclassMap)
            {
                if (SubclassMap.TryGetValue(hWnd, out var h)) host = h;
            }
            if (host != null)
            {
                try { host.KeyDownForwarded?.Invoke(wParam.ToInt32()); } catch { }
                return IntPtr.Zero;
            }
        }
        return NativeMethods.DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }
}
