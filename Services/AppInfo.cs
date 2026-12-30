namespace Mvlc.Services;

public static class AppInfo
{
    public const string AppName = "MVLC";
    public const string Version = "1.9";
    public const string WindowTitle = "MVLC";

    private static string? _configDir;
    private static readonly object ConfigGate = new();

    /// <summary>
    /// 配置目录：优先 %AppData%\MVLC（所有实例/版本共享）；若该目录不可写（受限环境），
    /// 回退到程序目录下的 config 文件夹。
    /// </summary>
    public static string ConfigDir
    {
        get
        {
            if (_configDir != null) return _configDir;
            lock (ConfigGate)
            {
                if (_configDir != null) return _configDir;
                var candidates = new List<string>();
                var overrideDir = (Environment.GetEnvironmentVariable("MVLC_CONFIG_DIR") ?? "").Trim();
                if (overrideDir.Length > 0) candidates.Add(overrideDir);
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (!string.IsNullOrEmpty(appData)) candidates.Add(Path.Combine(appData, "MVLC"));
                candidates.Add(Path.Combine(AppContext.BaseDirectory, "config"));
                candidates.Add(Path.Combine(Path.GetTempPath(), "MVLC"));
                foreach (var c in candidates)
                {
                    try
                    {
                        Directory.CreateDirectory(c);
                        var probe = Path.Combine(c, ".write_test");
                        File.WriteAllText(probe, "ok");
                        File.Delete(probe);
                        _configDir = c;
                        MigrateFromSiblingConfig(c);
                        return c;
                    }
                    catch
                    {
                        // 尝试下一个候选目录
                    }
                }
                _configDir = candidates[^1];
                return _configDir;
            }
        }
    }

    /// <summary>
    /// 便携 / 回退到程序目录 config 时，若当前版本还没有配置，自动沿用同级上一版本（如 ..\v1.7\config）的配置，
    /// 避免每次升级版本目录都要重新添加网络位置、收藏夹、主题等设置。
    /// </summary>
    private static void MigrateFromSiblingConfig(string targetConfigDir)
    {
        try
        {
            var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var expected = Path.Combine(baseDir, "config");
            if (!string.Equals(Path.GetFullPath(targetConfigDir).TrimEnd('\\'), Path.GetFullPath(expected).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                return;
            if (File.Exists(Path.Combine(targetConfigDir, "settings.json"))) return;
            var parent = Directory.GetParent(baseDir);
            if (parent == null) return;
            string? best = null;
            DateTime bestTime = DateTime.MinValue;
            foreach (var dir in parent.GetDirectories())
            {
                if (string.Equals(dir.FullName.TrimEnd('\\'), baseDir, StringComparison.OrdinalIgnoreCase)) continue;
                var cfg = Path.Combine(dir.FullName, "config");
                var st = Path.Combine(cfg, "settings.json");
                if (!File.Exists(st)) continue;
                var t = File.GetLastWriteTimeUtc(st);
                if (t > bestTime) { bestTime = t; best = cfg; }
            }
            if (best == null) return;
            foreach (var name in new[] { "settings.json", "network.json", "favorites.json", "playcounts.json", "lock.dat" })
            {
                var src = Path.Combine(best, name);
                var dst = Path.Combine(targetConfigDir, name);
                if (File.Exists(src) && !File.Exists(dst)) File.Copy(src, dst);
            }
        }
        catch
        {
            // 迁移失败不影响启动
        }
    }

    public static string SettingsPath => Path.Combine(ConfigDir, "settings.json");
    public static string FavoritesPath => Path.Combine(ConfigDir, "favorites.json");
    public static string LockPath => Path.Combine(ConfigDir, "lock.dat");
    public static string MpvInputConfPath => Path.Combine(ConfigDir, "mpv-input.conf");
    public static string NetworkPath => Path.Combine(ConfigDir, "network.json");
    public static string PlayCountPath => Path.Combine(ConfigDir, "playcounts.json");

    /// <summary>mpv 鼠标绑定：单击激活格子、双击播放/暂停、滚轮调音量。</summary>
    public static void EnsureMpvInputConf()
    {
        try
        {
            var content = "MBTN_LEFT set user-data/mvlc/activate 1\n" +
                          "MBTN_LEFT_DBL cycle pause\n" +
                          "MBTN_RIGHT set user-data/mvlc/contextmenu 1\n" +
                          "WHEEL_UP add volume 5\n" +
                          "WHEEL_DOWN add volume -5\n";
            var path = MpvInputConfPath;
            if (!File.Exists(path) || File.ReadAllText(path) != content)
                File.WriteAllText(path, content, new System.Text.UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Log.Warn("写入 mpv 输入配置失败: " + ex.Message);
        }
    }
    public static string LogDir
    {
        get
        {
            var d = Path.Combine(ConfigDir, "logs");
            Directory.CreateDirectory(d);
            return d;
        }
    }

    public static string DefaultScreenshotDir
    {
        get
        {
            var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "MVLC");
            return d;
        }
    }

    /// <summary>mpv 运行时目录：优先 exe 同级 mpv\，开发环境回退到源码 third_party\mpv。</summary>
    public static string? FindMpvDir()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "mpv"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "third_party", "mpv")),
            Path.GetFullPath(Path.Combine(baseDir, "..", "third_party", "mpv")),
        };
        foreach (var c in candidates)
        {
            if (File.Exists(Path.Combine(c, "mpv.exe"))) return c;
        }
        return null;
    }

    public static string? MpvExePath
    {
        get
        {
            var dir = FindMpvDir();
            return dir == null ? null : Path.Combine(dir, "mpv.exe");
        }
    }
}
