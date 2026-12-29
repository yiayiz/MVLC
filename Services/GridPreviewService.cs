using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Mvlc.Services;

public sealed record GridResult(bool Ok, string? Path, string Message, double Seconds);

/// <summary>
/// 视频九宫格预览图：_previewimg\视频文件名.jpg（3×3、2px 深灰缝、JPEG q3）。
/// 与 FolderDeck 等外部程序共用同一套缓存规范：已有图只读展示，没有时在按空格预览时现场生成。
/// 旧目录 _九宫格 只读兼容。
/// </summary>
public static class GridPreviewService
{
    public const string DirName = "_previewimg";
    public const string LegacyDirName = "_九宫格";
    public const string GridSuffix = ".jpg";
    public const string MiniSuffix = ".mini.jpg";
    public const int DefaultScale = 50;
    public const int FrameTimeoutMs = 60000;
    public const int JobTimeoutMs = 40000;

    private static readonly object IndexGate = new();
    private static readonly Regex DurationRegex = new(@"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions IndexJsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static bool PluginEnabled => SettingsService.Current.VideoPluginEnabled;

    public static int GridScale
    {
        get
        {
            var v = SettingsService.Current.GridScale;
            return v >= 10 && v <= 100 ? v : DefaultScale;
        }
    }

    public static bool HideCacheFolders => SettingsService.Current.HidePreviewFolder;

    public static bool IsCacheFolderName(string name) =>
        string.Equals(name, DirName, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, LegacyDirName, StringComparison.OrdinalIgnoreCase);

    public static bool IsValidFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            var fi = new FileInfo(path);
            return fi.Exists && fi.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    // ================= 路径 =================

    public static string PreviewDir(string mediaPath)
    {
        try
        {
            var dir = Path.GetDirectoryName(mediaPath);
            return string.IsNullOrEmpty(dir) ? "" : Path.Combine(dir, DirName);
        }
        catch { return ""; }
    }

    public static string LegacyDir(string mediaPath)
    {
        try
        {
            var dir = Path.GetDirectoryName(mediaPath);
            return string.IsNullOrEmpty(dir) ? "" : Path.Combine(dir, LegacyDirName);
        }
        catch { return ""; }
    }

    public static string GridPath(string mediaPath)
    {
        try
        {
            var dir = PreviewDir(mediaPath);
            if (string.IsNullOrEmpty(dir)) return "";
            return Path.Combine(dir, Path.GetFileName(mediaPath) + GridSuffix);
        }
        catch { return ""; }
    }

    public static string MiniPath(string mediaPath)
    {
        try
        {
            var dir = PreviewDir(mediaPath);
            if (string.IsNullOrEmpty(dir)) return "";
            return Path.Combine(dir, Path.GetFileName(mediaPath) + MiniSuffix);
        }
        catch { return ""; }
    }

    /// <summary>视频目录不可写（没有权限）时的兜底缓存目录：config\gridcache。</summary>
    public static string FallbackDir => Path.Combine(AppInfo.ConfigDir, "gridcache");

    private static string FallbackKey(string mediaPath)
    {
        try
        {
            var full = Path.GetFullPath(mediaPath).ToLowerInvariant();
            var hash = System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(full));
            return Convert.ToHexString(hash, 0, 10).ToLowerInvariant();
        }
        catch
        {
            return "";
        }
    }

    public static string FallbackGridPath(string mediaPath)
    {
        var key = FallbackKey(mediaPath);
        return key.Length == 0 ? "" : Path.Combine(FallbackDir, key + GridSuffix);
    }

    public static string FallbackMiniPath(string mediaPath)
    {
        var key = FallbackKey(mediaPath);
        return key.Length == 0 ? "" : Path.Combine(FallbackDir, key + MiniSuffix);
    }

    /// <summary>目录是否可写（不存在则尝试创建并写一个探针文件）。</summary>
    public static bool IsDirWritable(string dir)
    {
        if (string.IsNullOrEmpty(dir)) return false;
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, ".write_test_" + Guid.NewGuid().ToString("N")[..6]);
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string EnsurePreviewDir(string mediaPath)
    {
        var dir = PreviewDir(mediaPath);
        if (string.IsNullOrEmpty(dir)) return "";
        try
        {
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
                try { File.SetAttributes(dir, File.GetAttributes(dir) | FileAttributes.Hidden); } catch { }
            }
        }
        catch { return ""; }
        return dir;
    }

    // ================= 缓存查找 =================

    /// <summary>按规范查找九宫格缓存：_previewimg 直接名 → index.json（v / size+mtime）→ 旧 _九宫格。没有返回 null。</summary>
    public static string? TryGetGrid(string? mediaPath)
    {
        if (string.IsNullOrEmpty(mediaPath)) return null;
        if (mediaPath.Contains("://", StringComparison.Ordinal)) return null;
        try
        {
            if (!File.Exists(mediaPath)) return null;
            var fi = new FileInfo(mediaPath);
            var hit = FindInDir(PreviewDir(mediaPath), fi);
            if (hit != null) return hit;
            hit = FindInDir(LegacyDir(mediaPath), fi);
            if (hit != null) return hit;
            var fb = FallbackGridPath(mediaPath);
            if (fb.Length > 0 && IsValidFile(fb)) return fb;
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string? FindInDir(string dir, FileInfo source)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
        var name = source.Name;
        foreach (var ext in new[] { ".jpg", ".png" })
        {
            var direct = Path.Combine(dir, name + ext);
            if (IsValidFile(direct)) return direct;
        }
        var index = ReadIndex(dir);
        if (index.Count == 0) return null;
        foreach (var kv in index)
        {
            var e = kv.Value;
            if (e == null || string.IsNullOrEmpty(e.G)) continue;
            if (string.Equals(e.V, name, StringComparison.OrdinalIgnoreCase))
            {
                var p = Path.Combine(dir, e.G);
                if (IsValidFile(p)) return p;
            }
        }
        long size = source.Length;
        long mtime = source.LastWriteTimeUtc.Ticks;
        foreach (var kv in index)
        {
            var e = kv.Value;
            if (e == null || string.IsNullOrEmpty(e.G)) continue;
            if (e.Size == size && e.Mtime == mtime)
            {
                var p = Path.Combine(dir, e.G);
                if (IsValidFile(p)) return p;
            }
        }
        return null;
    }

    private sealed class IndexEntry
    {
        public string? V { get; set; }
        public long Size { get; set; }
        public long Mtime { get; set; }
        public string? G { get; set; }
    }

    /// <summary>读取目录的 index.json：源文件名 → 九宫格文件名（批量缩略图解析用，避免逐文件网络往返）。</summary>
    public static Dictionary<string, string> ReadIndexNameMap(string dir)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in ReadIndex(dir))
        {
            var e = kv.Value;
            if (e == null || string.IsNullOrEmpty(e.G)) continue;
            var v = string.IsNullOrEmpty(e.V) ? kv.Key : e.V;
            if (!string.IsNullOrEmpty(v)) map[v] = e.G!;
        }
        return map;
    }

    private static Dictionary<string, IndexEntry> ReadIndex(string dir)
    {
        var result = new Dictionary<string, IndexEntry>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var path = Path.Combine(dir, "index.json");
            if (!File.Exists(path)) return result;
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                var e = new IndexEntry
                {
                    V = GetString(prop.Value, "v"),
                    G = GetString(prop.Value, "g"),
                    Size = GetLong(prop.Value, "size"),
                    Mtime = GetLong(prop.Value, "mtime")
                };
                result[prop.Name] = e;
            }
        }
        catch { }
        return result;
    }

    private static string? GetString(JsonElement obj, string name)
    {
        foreach (var p in obj.EnumerateObject())
        {
            if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            return p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : p.Value.ToString();
        }
        return null;
    }

    private static long GetLong(JsonElement obj, string name)
    {
        foreach (var p in obj.EnumerateObject())
        {
            if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt64(out var n)) return n;
            if (p.Value.ValueKind == JsonValueKind.String && long.TryParse(p.Value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s)) return s;
        }
        return 0;
    }

    private static void WriteIndexEntry(string previewDir, string sourceName, long size, long mtimeTicks, string gridFileName, double seconds)
    {
        lock (IndexGate)
        {
            try
            {
                var path = Path.Combine(previewDir, "index.json");
                JsonObject root = new();
                if (File.Exists(path))
                {
                    try
                    {
                        if (JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) is JsonObject existing) root = existing;
                    }
                    catch { }
                }
                root[sourceName] = new JsonObject
                {
                    ["v"] = sourceName,
                    ["size"] = size,
                    ["mtime"] = mtimeTicks,
                    ["g"] = gridFileName,
                    ["sec"] = Math.Round(seconds, 2),
                    ["t"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                };
                var json = root.ToJsonString(IndexJsonOpts);
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, path, true);
            }
            catch (Exception ex)
            {
                Log.Warn("写入九宫格索引失败: " + ex.Message);
            }
        }
    }

    // ================= ffmpeg 查找 =================

    public static string? FindFfmpeg() => FindFfmpeg(SettingsService.Current.FfmpegPath);

    /// <summary>自动检测顺序：设置值（空则默认 D:\_tools\ffmpeg.exe）→ 程序目录 ffmpeg.exe → 程序目录 bin\ → 程序目录 ffmpeg\ → PATH → 注册表 HKLM\SOFTWARE\FFmpeg。</summary>
    public static string? FindFfmpeg(string? configuredPath)
    {
        var configured = (configuredPath ?? "").Trim().Trim('"');
        if (configured.Length == 0) configured = AppSettings.DefaultFfmpegPath;
        if (configured.Length > 0 && File.Exists(configured)) return configured;
        try
        {
            var baseDir = AppContext.BaseDirectory;
            var candidates = new[]
            {
                Path.Combine(baseDir, "ffmpeg.exe"),
                Path.Combine(baseDir, "bin", "ffmpeg.exe"),
                Path.Combine(baseDir, "ffmpeg", "ffmpeg.exe")
            };
            foreach (var c in candidates)
            {
                if (File.Exists(c)) return c;
            }
        }
        catch { }
        try
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var raw in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var dir = raw.Trim().Trim('"');
                    if (dir.Length == 0) continue;
                    var p = Path.Combine(dir, "ffmpeg.exe");
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
        }
        catch { }
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\FFmpeg");
            if (key?.GetValue("InstallPath") is string install && install.Length > 0)
            {
                var p = Path.Combine(install, "bin", "ffmpeg.exe");
                if (File.Exists(p)) return p;
            }
        }
        catch { }
        return null;
    }

    // ================= 生成 =================

    public static async Task<GridResult> GenerateGridAsync(string mediaPath, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        if (!PluginEnabled) return new GridResult(false, null, "视频九宫格插件已关闭", 0);
        if (string.IsNullOrEmpty(mediaPath) || mediaPath.Contains("://", StringComparison.Ordinal) || !File.Exists(mediaPath))
            return new GridResult(false, null, "文件不存在", 0);
        if (!MediaTypes.IsVideoFile(mediaPath)) return new GridResult(false, null, "不是视频文件", 0);
        var existing = TryGetGrid(mediaPath);
        if (existing != null) return new GridResult(true, existing, "已有预览图", 0);
        var ffmpeg = FindFfmpeg();
        if (ffmpeg == null) return new GridResult(false, null, "未找到 ffmpeg.exe，请在 设置 → 插件 中指定路径", 0);
        var previewDir = PreviewDir(mediaPath);
        if (previewDir.Length == 0) return new GridResult(false, null, "无法确定保存目录", 0);
        bool usePreviewDir = IsDirWritable(previewDir);
        string outDir = usePreviewDir ? previewDir : FallbackDir;
        if (!usePreviewDir && !IsDirWritable(outDir))
            return new GridResult(false, null, "无法写入预览目录（没有权限）：" + previewDir, 0);

        string tmpDir = "";
        try
        {
            Directory.CreateDirectory(outDir);
            try { File.SetAttributes(outDir, File.GetAttributes(outDir) | FileAttributes.Hidden); } catch { }
            CleanupStaleFiles(outDir);
            tmpDir = CreateTempDir();

            double duration = GetDurationViaShell(mediaPath);
            if (duration <= 0.2)
            {
                try { duration = await GetDurationViaFfmpegAsync(ffmpeg, mediaPath, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { throw; }
                catch { duration = 0; }
            }
            if (duration <= 0.2) return new GridResult(false, null, "读不出时长", sw.Elapsed.TotalSeconds);

            double factor = GridScale / 100.0;
            string factorText = factor.ToString("0.###", CultureInfo.InvariantCulture);
            string vf = $"scale=trunc(iw*{factorText}/2)*2:-2";

            for (int i = 0; i < 9; i++)
            {
                ct.ThrowIfCancellationRequested();
                double t = duration * (i + 0.5) / 9.0;
                string outPath = Path.Combine(tmpDir, $"s{i + 1}.jpg");
                string tText = t.ToString("0.###", CultureInfo.InvariantCulture);
                var args = new List<string>
                {
                    "-hide_banner", "-nostdin", "-y", "-ss", tText, "-i", mediaPath,
                    "-frames:v", "1", "-vf", vf, "-q:v", "3", outPath
                };
                await RunProcessAsync(ffmpeg, args, FrameTimeoutMs, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (!IsValidFile(outPath))
                {
                    var fallback = new List<string>
                    {
                        "-hide_banner", "-nostdin", "-y", "-i", mediaPath,
                        "-frames:v", "1", "-vf", vf, "-q:v", "3", outPath
                    };
                    await RunProcessAsync(ffmpeg, fallback, FrameTimeoutMs, ct).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                }
                if (!IsValidFile(outPath)) return new GridResult(false, null, $"第 {i + 1} 格截不到画面", sw.Elapsed.TotalSeconds);
            }

            string tileTmp = Path.Combine(outDir, "_tile_" + Guid.NewGuid().ToString("N") + ".tmp.jpg");
            var tileArgs = new List<string>
            {
                "-hide_banner", "-nostdin", "-y", "-framerate", "1", "-i", Path.Combine(tmpDir, "s%d.jpg"),
                "-vf", "tile=3x3:padding=2:color=0x202020", "-frames:v", "1", "-q:v", "3", tileTmp
            };
            await RunProcessAsync(ffmpeg, tileArgs, FrameTimeoutMs, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!IsValidFile(tileTmp))
            {
                try { if (File.Exists(tileTmp)) File.Delete(tileTmp); } catch { }
                return new GridResult(false, null, "拼图失败", sw.Elapsed.TotalSeconds);
            }

            string target = usePreviewDir ? GridPath(mediaPath) : FallbackGridPath(mediaPath);
            if (target.Length == 0) target = Path.Combine(outDir, Path.GetFileName(mediaPath) + GridSuffix);
            try
            {
                File.Move(tileTmp, target, true);
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tileTmp)) File.Delete(tileTmp); } catch { }
                return new GridResult(false, null, "无法保存：" + ex.Message, sw.Elapsed.TotalSeconds);
            }

            try
            {
                var mini = usePreviewDir ? MiniPath(mediaPath) : FallbackMiniPath(mediaPath);
                if (mini.Length > 0 && !IsValidFile(mini))
                    PreviewService.ConvertToJpeg(Path.Combine(tmpDir, "s1.jpg"), mini, PreviewService.PreviewWidth);
            }
            catch { }

            double secs = sw.Elapsed.TotalSeconds;
            if (usePreviewDir)
            {
                var fi = new FileInfo(mediaPath);
                WriteIndexEntry(previewDir, fi.Name, fi.Length, fi.LastWriteTimeUtc.Ticks, Path.GetFileName(target), secs);
                return new GridResult(true, target, "已生成，存进 _previewimg", secs);
            }
            return new GridResult(true, target, "已生成（原目录无写入权限，存到程序缓存）", secs);
        }
        catch (OperationCanceledException)
        {
            return new GridResult(false, null, "生成超时（40 秒）", sw.Elapsed.TotalSeconds);
        }
        catch (Exception ex)
        {
            Log.Warn("生成九宫格失败: " + ex.Message);
            return new GridResult(false, null, ex.Message, sw.Elapsed.TotalSeconds);
        }
        finally
        {
            try { if (tmpDir.Length > 0 && Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
        }
    }

    private static string CreateTempDir()
    {
        var name = $"grid_{Environment.ProcessId}_{Guid.NewGuid().ToString("N")[..8]}";
        var roots = new[] { Path.Combine(AppInfo.ConfigDir, "tmp"), Path.GetTempPath() };
        foreach (var root in roots)
        {
            try
            {
                var d = Path.Combine(root, name);
                Directory.CreateDirectory(d);
                return d;
            }
            catch { }
        }
        throw new IOException("无法创建临时目录");
    }

    /// <summary>清理上次异常退出留下的临时文件（_tile_*.tmp.jpg、_cap_*.png、*.tmp，超过 1 小时才删）。</summary>
    private static void CleanupStaleFiles(string previewDir)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddHours(-1);
            foreach (var pattern in new[] { "_tile_*.tmp.jpg", "_cap_*.png", "*.tmp" })
            {
                foreach (var f in Directory.GetFiles(previewDir, pattern))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(f) < cutoff) File.Delete(f);
                    }
                    catch { }
                }
            }
        }
        catch { }
    }

    /// <summary>清理一天前的临时帧目录（启动时调用）。</summary>
    public static void CleanupOldTemp()
    {
        try
        {
            var root = Path.Combine(AppInfo.ConfigDir, "tmp");
            if (!Directory.Exists(root)) return;
            foreach (var d in Directory.GetDirectories(root, "grid_*"))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddDays(-1)) Directory.Delete(d, true);
                }
                catch { }
            }
        }
        catch { }
    }

    // ================= 时长 =================

    /// <summary>Windows Shell 属性 System.Media.Duration（100ns 单位），在 STA 线程中调用。</summary>
    private static double GetDurationViaShell(string mediaPath)
    {
        double result = 0;
        try
        {
            var t = new Thread(() =>
            {
                try
                {
                    var type = Type.GetTypeFromProgID("Shell.Application");
                    if (type == null) return;
                    dynamic shell = Activator.CreateInstance(type)!;
                    var dir = Path.GetDirectoryName(mediaPath) ?? "";
                    var name = Path.GetFileName(mediaPath);
                    dynamic folder = shell.Namespace(dir);
                    if (folder == null) return;
                    dynamic item = folder.ParseName(name);
                    if (item == null) return;
                    object? val = item.ExtendedProperty("System.Media.Duration");
                    if (val == null) return;
                    double raw;
                    try { raw = Convert.ToDouble(val, CultureInfo.InvariantCulture); }
                    catch { return; }
                    result = raw / 1e7;
                }
                catch { }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            if (!t.Join(5000)) return 0;
        }
        catch { }
        return result;
    }

    private static async Task<double> GetDurationViaFfmpegAsync(string ffmpeg, string mediaPath, CancellationToken ct)
    {
        var (_, stderr) = await RunProcessAsync(ffmpeg, new[] { "-hide_banner", "-i", mediaPath }, 15000, ct).ConfigureAwait(false);
        var m = DurationRegex.Match(stderr);
        if (!m.Success) return 0;
        int h = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        int mi = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        double s = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        return h * 3600 + mi * 60 + s;
    }

    private static async Task<(int ExitCode, string StdErr)> RunProcessAsync(string exe, IEnumerable<string> args, int timeoutMs, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi };
        try
        {
            if (!p.Start()) return (-1, "无法启动进程");
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
        var errTask = p.StandardError.ReadToEndAsync();
        var outTask = p.StandardOutput.ReadToEndAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try
        {
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!p.HasExited) p.Kill(true); } catch { }
            try { await p.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch { }
            if (ct.IsCancellationRequested) throw;
            return (-2, "超时");
        }
        string err = "";
        try { err = await errTask.ConfigureAwait(false); } catch { }
        try { await outTask.ConfigureAwait(false); } catch { }
        return (p.ExitCode, err);
    }
}
