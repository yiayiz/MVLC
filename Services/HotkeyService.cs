using System.Windows.Input;

namespace Mvlc.Services;

public sealed class HotkeyAction
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string DefaultGesture { get; init; } = "";
    /// <summary>默认的额外手势（用户自定义后失效）。</summary>
    public string[] ExtraGestures { get; init; } = Array.Empty<string>();
    public string Group { get; init; } = "";
}

public static class HotkeyService
{
    public static readonly IReadOnlyList<HotkeyAction> Actions = new List<HotkeyAction>
    {
        new() { Id = "SpeedDown", Name = "减速（上一档倍速）", DefaultGesture = "Z", Group = "播放" },
        new() { Id = "SpeedUp", Name = "加速（下一档倍速）", DefaultGesture = "C", Group = "播放" },
        new() { Id = "SpeedReset", Name = "还原 1.0x", DefaultGesture = "X", Group = "播放" },
        new() { Id = "PlayPause", Name = "播放 / 暂停（当前格子）", DefaultGesture = "Space", Group = "播放" },
        new() { Id = "Stop", Name = "停止播放（保留播放列表）", DefaultGesture = "G", Group = "播放" },
        new() { Id = "CloseCell", Name = "关闭当前视频（清空此格，同右下角 ×）", DefaultGesture = "T", Group = "播放" },
        new() { Id = "SeekBack", Name = "快退 5 秒", DefaultGesture = "Left", Group = "播放" },
        new() { Id = "SeekForward", Name = "快进 5 秒", DefaultGesture = "Right", Group = "播放" },
        new() { Id = "SeekBackLong", Name = "快退 30 秒", DefaultGesture = "Ctrl+Left", Group = "播放" },
        new() { Id = "SeekForwardLong", Name = "快进 30 秒", DefaultGesture = "Ctrl+Right", Group = "播放" },
        new() { Id = "VolumeUp", Name = "音量 +5", DefaultGesture = "Up", Group = "播放" },
        new() { Id = "VolumeDown", Name = "音量 -5", DefaultGesture = "Down", Group = "播放" },
        new() { Id = "Mute", Name = "静音", DefaultGesture = "M", Group = "播放" },
        new() { Id = "Prev", Name = "上一个", DefaultGesture = "Alt+Left", ExtraGestures = new[] { "PageUp" }, Group = "播放" },
        new() { Id = "Next", Name = "下一个", DefaultGesture = "Alt+Right", ExtraGestures = new[] { "PageDown" }, Group = "播放" },
        new() { Id = "Screenshot", Name = "截图", DefaultGesture = "S", Group = "播放" },
        new() { Id = "ZoomCell", Name = "放大 / 还原当前格子", DefaultGesture = "F", Group = "窗口" },
        new() { Id = "Fullscreen", Name = "全屏 / 退出全屏", DefaultGesture = "F11", Group = "窗口" },
        new() { Id = "ToggleFileBrowser", Name = "显示 / 隐藏文件浏览器", DefaultGesture = "F3", Group = "窗口" },
        new() { Id = "TogglePlaylist", Name = "显示 / 隐藏播放列表", DefaultGesture = "F4", Group = "窗口" },
        new() { Id = "OpenFile", Name = "打开文件到当前格子", DefaultGesture = "Ctrl+O", Group = "窗口" },
        new() { Id = "NewInstance", Name = "新开一个实例窗口", DefaultGesture = "Ctrl+N", Group = "窗口" },
        new() { Id = "GlobalMute", Name = "全局静音（所有格子）", DefaultGesture = "Ctrl+R", Group = "全局" },
        new() { Id = "GlobalUnmute", Name = "还原全局音量", DefaultGesture = "Ctrl+T", Group = "全局" },
        new() { Id = "BossKey", Name = "老板键（静音暂停并缩到托盘）", DefaultGesture = "Ctrl+L", Group = "全局" },
    };

    public static string DefaultOf(string id) => Actions.FirstOrDefault(a => a.Id == id)?.DefaultGesture ?? "";

    public static string GetGesture(string id)
    {
        var map = SettingsService.Current.Hotkeys;
        if (map != null && map.TryGetValue(id, out var g) && !string.IsNullOrWhiteSpace(g)) return g;
        return DefaultOf(id);
    }

    private static IEnumerable<string> GetGestures(HotkeyAction a)
    {
        var map = SettingsService.Current.Hotkeys;
        if (map != null && map.TryGetValue(a.Id, out var g) && !string.IsNullOrWhiteSpace(g))
        {
            yield return g;
            yield break;
        }
        if (!string.IsNullOrWhiteSpace(a.DefaultGesture)) yield return a.DefaultGesture;
        foreach (var e in a.ExtraGestures)
        {
            if (!string.IsNullOrWhiteSpace(e)) yield return e;
        }
    }

    public static string? Match(Key key, ModifierKeys mods)
    {
        var g = GestureFromKey(key, mods);
        if (string.IsNullOrEmpty(g)) return null;
        foreach (var a in Actions)
        {
            foreach (var gesture in GetGestures(a))
            {
                if (string.Equals(gesture, g, StringComparison.OrdinalIgnoreCase)) return a.Id;
            }
        }
        return null;
    }

    public static string GestureFromKey(Key key, ModifierKeys mods)
    {
        var name = KeyName(key);
        if (string.IsNullOrEmpty(name)) return "";
        var parts = new List<string>();
        if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
        if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
        if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
        parts.Add(name);
        return string.Join("+", parts);
    }

    public static string KeyName(Key key)
    {
        if (key >= Key.D0 && key <= Key.D9) return ((int)(key - Key.D0)).ToString();
        if (key >= Key.NumPad0 && key <= Key.NumPad9) return "Num" + (int)(key - Key.NumPad0);
        if (key >= Key.F1 && key <= Key.F24) return key.ToString();
        return key switch
        {
            Key.Space => "Space",
            Key.Left => "Left",
            Key.Right => "Right",
            Key.Up => "Up",
            Key.Down => "Down",
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.Enter => "Enter",
            Key.Escape => "Esc",
            Key.Tab => "Tab",
            Key.Back => "Backspace",
            Key.Delete => "Delete",
            Key.Insert => "Insert",
            Key.Home => "Home",
            Key.End => "End",
            Key.OemPlus => "=",
            Key.OemMinus => "-",
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            Key.OemQuestion => "/",
            Key.OemTilde => "`",
            Key.OemOpenBrackets => "[",
            Key.OemCloseBrackets => "]",
            Key.OemPipe => "\\",
            Key.OemSemicolon => ";",
            Key.OemQuotes => "'",
            Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System => "",
            _ => key.ToString()
        };
    }

    /// <summary>把 "Ctrl+Shift+L" 这类手势解析成 Win32 修饰键和虚拟键码（用于全局热键）。</summary>
    public static bool TryParseGesture(string? gesture, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(gesture)) return false;
        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;
        foreach (var p in parts.Take(parts.Length - 1))
        {
            switch (p.ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    modifiers |= 0x0002;
                    break;
                case "alt":
                    modifiers |= 0x0001;
                    break;
                case "shift":
                    modifiers |= 0x0004;
                    break;
                case "win":
                    modifiers |= 0x0008;
                    break;
                default:
                    return false;
            }
        }
        var keyName = parts[^1];
        if (keyName.Length == 1)
        {
            char c = char.ToUpperInvariant(keyName[0]);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
            {
                vk = c;
                return true;
            }
        }
        vk = keyName switch
        {
            "Space" => 0x20,
            "Left" => 0x25,
            "Up" => 0x26,
            "Right" => 0x27,
            "Down" => 0x28,
            "PageUp" => 0x21,
            "PageDown" => 0x22,
            "Home" => 0x24,
            "End" => 0x23,
            "Insert" => 0x2D,
            "Delete" => 0x2E,
            "Enter" => 0x0D,
            "Tab" => 0x09,
            "Esc" => 0x1B,
            "Backspace" => 0x08,
            _ => 0
        };
        if (vk != 0) return true;
        if (keyName.StartsWith("F", StringComparison.OrdinalIgnoreCase) && int.TryParse(keyName[1..], out var fn) && fn >= 1 && fn <= 24)
        {
            vk = (uint)(0x70 + fn - 1);
            return true;
        }
        return false;
    }
}
