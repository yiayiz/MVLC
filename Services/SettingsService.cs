using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Mvlc.Services;

public sealed class AppSettings
{
    public string LayoutId { get; set; } = "4h";
    public string DefaultLayoutId { get; set; } = "4h";
    public double WindowWidth { get; set; } = 1440;
    public double WindowHeight { get; set; } = 860;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool WindowMaximized { get; set; }
    public int DefaultVolume { get; set; } = 100;
    public bool AutoPlayNext { get; set; } = true;
    public bool ApplySpeedToAll { get; set; } = false;
    public bool SubtitleAutoLoad { get; set; } = true;
    public string Hwdec { get; set; } = "auto-safe";
    /// <summary>渲染显卡：discrete（独立显卡，默认）/ auto（系统默认）/ integrated（集成显卡）。</summary>
    public string GpuMode { get; set; } = "discrete";
    public string Theme { get; set; } = "Dark";
    public Dictionary<string, string> Hotkeys { get; set; } = new();
    public string ScreenshotDir { get; set; } = "";
    public List<double> SpeedPresets { get; set; } = new() { 0.75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4, 5 };
    public bool FileBrowserVisible { get; set; } = false;
    public bool PlaylistVisible { get; set; } = false;
    public bool ShowAllFiles { get; set; } = false;
    public string LastDirectory { get; set; } = "";
    public List<string> RecentFiles { get; set; } = new();
    public bool RestoreLastLayout { get; set; } = true;
    /// <summary>旧版设置（仅用于迁移）：点击关闭按钮时最小化到托盘。</summary>
    public bool CloseToTray { get; set; } = false;
    /// <summary>点击关闭按钮时的行为：Taskbar（最小化到任务栏）/ Tray（最小化到托盘）/ Exit（直接退出）。</summary>
    public string CloseAction { get; set; } = "Taskbar";
    public bool LoopWhenNoNext { get; set; } = true;
    /// <summary>最前端方式：None / Always / Playing / Fullscreen</summary>
    public string TopmostMode { get; set; } = "Fullscreen";
    /// <summary>文件浏览器视图：list / thumb</summary>
    public string FileViewMode { get; set; } = "list";
    /// <summary>播放中鼠标静止多少秒后自动隐藏操作栏（0 = 不自动隐藏）</summary>
    public int OverlayAutoHideSeconds { get; set; } = 3;
    /// <summary>文件浏览器列表视图的预览图高度（Ctrl+滚轮缩放）</summary>
    public double FileListThumbHeight { get; set; } = 36;
    /// <summary>文件浏览器缩略图视图的预览图宽度（Ctrl+滚轮缩放）</summary>
    public double FileThumbWidth { get; set; } = 96;
    /// <summary>插件：启用视频九宫格（关闭后空格预览不读缓存、不调用 ffmpeg）</summary>
    public bool VideoPluginEnabled { get; set; } = true;
    /// <summary>插件：ffmpeg.exe 默认路径</summary>
    public const string DefaultFfmpegPath = @"D:\_tools\ffmpeg.exe";
    /// <summary>插件：ffmpeg.exe 路径（空 = 使用默认路径 / 自动检测）</summary>
    public string FfmpegPath { get; set; } = DefaultFfmpegPath;
    /// <summary>插件：九宫格截图比例（百分比 10..100，默认 50）</summary>
    public int GridScale { get; set; } = 50;
    /// <summary>插件：文件列表隐藏 _previewimg / _九宫格 缓存文件夹</summary>
    public bool HidePreviewFolder { get; set; } = true;

    public string NormalizedCloseAction()
    {
        return CloseAction switch
        {
            "Tray" => "Tray",
            "Exit" => "Exit",
            "Taskbar" => "Taskbar",
            _ => "Taskbar"
        };
    }

    public List<double> NormalizedSpeedPresets()
    {
        var list = (SpeedPresets ?? new List<double>())
            .Where(v => v >= 0.1 && v <= 16)
            .Distinct()
            .OrderBy(v => v)
            .ToList();
        if (list.Count == 0) list = new List<double> { 0.75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4, 5 };
        if (!list.Any(v => Math.Abs(v - 1.0) < 0.001)) list.Insert(0, 1.0);
        return list;
    }

    public string EffectiveScreenshotDir()
    {
        if (!string.IsNullOrWhiteSpace(ScreenshotDir)) return ScreenshotDir;
        return AppInfo.DefaultScreenshotDir;
    }
}

public static class SettingsService
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    private static FileSystemWatcher? _watcher;
    private static System.Timers.Timer? _debounce;
    private static DateTime _lastSelfWriteUtc = DateTime.MinValue;

    public static AppSettings Current { get; private set; } = new();

    /// <summary>其他实例修改配置后触发（在后台线程）。</summary>
    public static event Action? Changed;

    public static void Load()
    {
        lock (Gate)
        {
            Current = ReadFromDisk();
        }
        StartWatcher();
    }

    public static void ReloadFromDisk()
    {
        lock (Gate)
        {
            Current = ReadFromDisk();
        }
    }

    public static void Save()
    {
        lock (Gate)
        {
            try
            {
                var json = JsonSerializer.Serialize(Current, JsonOpts);
                var path = AppInfo.SettingsPath;
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, path, true);
                _lastSelfWriteUtc = DateTime.UtcNow;
            }
            catch (Exception ex)
            {
                Log.Error("保存配置失败", ex);
            }
        }
    }

    private static AppSettings ReadFromDisk()
    {
        try
        {
            var path = AppInfo.SettingsPath;
            if (!File.Exists(path)) return new AppSettings();
            var json = File.ReadAllText(path, Encoding.UTF8);
            var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts);
            if (s == null) return new AppSettings();
            bool hasCloseAction;
            try
            {
                using var doc = JsonDocument.Parse(json);
                hasCloseAction = doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("CloseAction", out _);
            }
            catch
            {
                hasCloseAction = false;
            }
            if (!hasCloseAction)
            {
                // 旧配置迁移：之前开启「关闭到托盘」的保留托盘行为，之前关闭的改为新的默认「最小化到任务栏」
                s.CloseAction = s.CloseToTray ? "Tray" : "Taskbar";
            }
            return s;
        }
        catch (Exception ex)
        {
            Log.Error("读取配置失败，使用默认配置", ex);
            try
            {
                var path = AppInfo.SettingsPath;
                if (File.Exists(path)) File.Copy(path, path + ".bad", true);
            }
            catch { }
            return new AppSettings();
        }
    }

    private static void StartWatcher()
    {
        if (_watcher != null) return;
        try
        {
            _debounce = new System.Timers.Timer(350) { AutoReset = false };
            _debounce.Elapsed += (_, _) =>
            {
                if ((DateTime.UtcNow - _lastSelfWriteUtc).TotalMilliseconds < 600) return;
                try
                {
                    ReloadFromDisk();
                    Changed?.Invoke();
                }
                catch (Exception ex)
                {
                    Log.Error("配置热重载失败", ex);
                }
            };
            _watcher = new FileSystemWatcher(AppInfo.ConfigDir, "settings.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            _watcher.Changed += OnFileEvent;
            _watcher.Created += OnFileEvent;
            _watcher.Renamed += OnFileEvent;
        }
        catch (Exception ex)
        {
            Log.Warn("启动配置监听失败: " + ex.Message);
        }
    }

    private static void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        try
        {
            _debounce?.Stop();
            _debounce?.Start();
        }
        catch { }
    }
}
