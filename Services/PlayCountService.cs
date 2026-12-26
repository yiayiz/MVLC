using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Mvlc.Services;

/// <summary>记录每个视频文件被播放的次数（config/playcounts.json）。</summary>
public static class PlayCountService
{
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static Dictionary<string, int> _counts = new(StringComparer.OrdinalIgnoreCase);
    private static bool _loaded;

    /// <summary>播放次数变化（在调用线程触发）。</summary>
    public static event Action? Changed;

    private static string Key(string path) => (path ?? "").Trim().ToLowerInvariant();

    public static void Load()
    {
        lock (Gate)
        {
            _counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(AppInfo.PlayCountPath))
                {
                    var json = File.ReadAllText(AppInfo.PlayCountPath, Encoding.UTF8);
                    var d = JsonSerializer.Deserialize<Dictionary<string, int>>(json, JsonOpts);
                    if (d != null)
                    {
                        foreach (var kv in d) _counts[kv.Key] = kv.Value;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("读取播放次数失败: " + ex.Message);
            }
            _loaded = true;
        }
    }

    private static void EnsureLoaded()
    {
        if (!_loaded) Load();
    }

    public static int Get(string? path)
    {
        if (string.IsNullOrEmpty(path)) return 0;
        lock (Gate)
        {
            EnsureLoaded();
            return _counts.TryGetValue(Key(path), out var n) ? n : 0;
        }
    }

    public static int Increment(string? path)
    {
        if (string.IsNullOrEmpty(path)) return 0;
        int n;
        lock (Gate)
        {
            EnsureLoaded();
            var k = Key(path);
            _counts.TryGetValue(k, out n);
            n++;
            _counts[k] = n;
            SaveLocked();
        }
        Changed?.Invoke();
        return n;
    }

    private static void SaveLocked()
    {
        try
        {
            var json = JsonSerializer.Serialize(_counts, JsonOpts);
            var tmp = AppInfo.PlayCountPath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, AppInfo.PlayCountPath, true);
        }
        catch (Exception ex)
        {
            Log.Warn("保存播放次数失败: " + ex.Message);
        }
    }
}
