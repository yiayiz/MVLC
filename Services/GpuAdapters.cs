using Microsoft.Win32;

namespace Mvlc.Services;

/// <summary>枚举本机显卡（读注册表显示适配器 DriverDesc），把设置里的 自动 / 独立显卡 / 集成显卡 解析成 mpv 的 --d3d11-adapter 名称。</summary>
public static class GpuAdapters
{
    public static List<string> List()
    {
        var list = new List<string>();
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (key == null) return list;
            foreach (var sub in key.GetSubKeyNames())
            {
                if (!int.TryParse(sub, out _)) continue;
                try
                {
                    using var sk = key.OpenSubKey(sub);
                    if (sk?.GetValue("DriverDesc") is string name && !string.IsNullOrWhiteSpace(name) && !list.Contains(name))
                        list.Add(name);
                }
                catch { }
            }
        }
        catch { }
        return list;
    }

    public static string ResolveAdapter(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode) || string.Equals(mode, "auto", StringComparison.OrdinalIgnoreCase)) return "";
        var names = List();
        if (string.Equals(mode, "discrete", StringComparison.OrdinalIgnoreCase))
            return names.FirstOrDefault(IsDiscrete) ?? "";
        if (string.Equals(mode, "integrated", StringComparison.OrdinalIgnoreCase))
            return names.FirstOrDefault(IsIntegrated) ?? "";
        return "";
    }

    public static bool IsDiscrete(string name) =>
        name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("AMD", StringComparison.OrdinalIgnoreCase);

    public static bool IsIntegrated(string name) =>
        name.Contains("Intel", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("UHD", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Iris", StringComparison.OrdinalIgnoreCase);
}
