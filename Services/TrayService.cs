using System.Drawing;
using System.Windows.Forms;

namespace Mvlc.Services;

/// <summary>右下角托盘图标：老板键 / 关闭到托盘时显示，双击还原，右键可退出。</summary>
public sealed class TrayService : IDisposable
{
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
}
