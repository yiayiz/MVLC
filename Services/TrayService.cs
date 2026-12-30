using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Mvlc.Services;

/// <summary>右下角托盘图标：老板键 / 关闭到托盘时显示，双击还原，右键可退出。</summary>
public sealed class TrayService : IDisposable
{
    private const int NIM_ADD = 0;
    private const int NIM_DELETE = 2;
    private const int NIF_MESSAGE = 0x1;
    private const int NIF_ICON = 0x2;
    private const int NIF_TIP = 0x4;

    private NotifyIcon? _icon;
    private readonly ContextMenuStrip _menu;

    public event Action? ShowRequested;
    public event Action? ExitRequested;

    public TrayService()
    {
        _menu = new ContextMenuStrip();
        var show = new ToolStripMenuItem("显示主窗口");
        show.Click += (_, _) => ShowRequested?.Invoke();
        var exit = new ToolStripMenuItem("退出 MVLC");
        exit.Click += (_, _) => ExitRequested?.Invoke();
        _menu.Items.Add(show);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(exit);
    }

    /// <summary>
    /// 托盘图标是否可用：以低完整性级别运行时（如受限沙箱 / 受保护目录中的程序），Windows 的 UIPI
    /// 会拒绝 Shell_NotifyIcon（ACCESS_DENIED），托盘里不会出现图标；此时不能把窗口隐藏到托盘，
    /// 否则窗口消失、进程还在却无法恢复，应改为最小化到任务栏。
    /// </summary>
    public static bool IsTrayAvailable()
    {
        var window = new ProbeWindow();
        try
        {
            var data = new NotifyIconData
            {
                cbSize = Marshal.SizeOf<NotifyIconData>(),
                hWnd = window.Handle,
                uID = 0x4D56,
                uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
                uCallbackMessage = 0x8001,
                hIcon = SystemIcons.Application.Handle,
                szTip = "MVLC"
            };
            if (!Shell_NotifyIcon(NIM_ADD, ref data)) return false;
            Shell_NotifyIcon(NIM_DELETE, ref data);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            window.Destroy();
        }
    }

    public void Show(bool balloon = false)
    {
        if (_icon == null)
        {
            Icon? icon = null;
            try
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe)) icon = Icon.ExtractAssociatedIcon(exe);
            }
            catch { }
            _icon = new NotifyIcon
            {
                Icon = icon ?? SystemIcons.Application,
                Text = "MVLC",
                ContextMenuStrip = _menu
            };
            _icon.DoubleClick += (_, _) => ShowRequested?.Invoke();
            _icon.BalloonTipClicked += (_, _) => ShowRequested?.Invoke();
        }
        _icon.Visible = true;
        if (balloon)
        {
            try { _icon.ShowBalloonTip(5000, "MVLC", "已最小化到托盘，点击此通知或双击托盘图标恢复窗口", ToolTipIcon.Info); }
            catch { }
        }
    }

    public void Hide()
    {
        if (_icon != null) _icon.Visible = false;
    }

    public void Dispose()
    {
        if (_icon != null)
        {
            _icon.Visible = false;
            _icon.Dispose();
            _icon = null;
        }
        _menu.Dispose();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    private sealed class ProbeWindow : NativeWindow
    {
        public ProbeWindow() => CreateHandle(new CreateParams());
        public void Destroy() => DestroyHandle();
    }
}
