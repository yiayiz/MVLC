using System.Windows;
using Microsoft.Win32;

namespace Mvlc.Services;

public static class ThemeService
{
    public const string Dark = "Dark";
    public const string Light = "Light";
    public const string System = "System";

    public static bool IsLightEffective { get; private set; }

    /// <summary>主题切换后触发（用于代码里手动取色的控件刷新）。</summary>
    public static event Action? ThemeChanged;

    public static void Apply(string? theme)
    {
        bool light = theme switch
        {
            Light => true,
            System => IsSystemLight(),
            _ => false
        };
        try
        {
            var uri = new Uri(light ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative);
            var dict = new ResourceDictionary { Source = uri };
            var merged = Application.Current.Resources.MergedDictionaries;
            int idx = -1;
            for (int i = 0; i < merged.Count; i++)
            {
                var s = merged[i].Source?.OriginalString ?? "";
                if (s.EndsWith("Dark.xaml", StringComparison.OrdinalIgnoreCase) || s.EndsWith("Light.xaml", StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            if (idx >= 0) merged[idx] = dict;
            else merged.Add(dict);
        }
        catch (Exception ex)
        {
            Log.Error("切换主题失败", ex);
        }
        IsLightEffective = light;
        ThemeChanged?.Invoke();
    }

    private static bool IsSystemLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var v = key?.GetValue("AppsUseLightTheme");
            return v is int i && i != 0;
        }
        catch
        {
            return false;
        }
    }
}
