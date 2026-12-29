using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mvlc.Mpv;

namespace Mvlc.Services;

/// <summary>
/// 视频小缩略图：_previewimg\视频文件名.mini.jpg（384 宽），供文件浏览器列表 / 缩略图视图使用。
/// 播放视频时用正在播放的 mpv 自动截一帧写入；九宫格大图（_previewimg\视频文件名.jpg）由 GridPreviewService 负责。
/// </summary>
public static class PreviewService
{
    public const string DirName = GridPreviewService.DirName;
    public const int PreviewWidth = 384;

    /// <summary>(媒体路径, 缩略图路径)，在后台线程触发。</summary>
    public static event Action<string, string>? Ready;

    public static bool IsLocalMedia(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        if (path.Contains("://", StringComparison.Ordinal)) return false;
        try { return File.Exists(path); } catch { return false; }
    }

    public static string PreviewDir(string mediaPath) => GridPreviewService.PreviewDir(mediaPath);

    public static string MiniPath(string mediaPath) => GridPreviewService.MiniPath(mediaPath);

    public static string? TryGetMini(string? mediaPath)
    {
        if (string.IsNullOrEmpty(mediaPath)) return null;
        try
        {
            var p = MiniPath(mediaPath);
            if (p.Length > 0 && GridPreviewService.IsValidFile(p)) return p;
            var fb = GridPreviewService.FallbackMiniPath(mediaPath);
            if (fb.Length > 0 && GridPreviewService.IsValidFile(fb)) return fb;
        }
        catch { }
        return null;
    }

    /// <summary>列表 / 缩略图视图用：优先 .mini.jpg，没有就退回九宫格大图（外部程序生成的也直接展示）。</summary>
    public static string? TryGetThumbnail(string? mediaPath)
    {
        return TryGetMini(mediaPath) ?? GridPreviewService.TryGetGrid(mediaPath);
    }

    /// <summary>播放自动截图前检查：已有 .mini.jpg 就不再截。</summary>
    public static string? TryGetPreview(string? mediaPath) => TryGetMini(mediaPath);

    /// <summary>
    /// 批量解析一个目录下视频的缩略图路径（在后台线程调用）。
    /// 对 SMB/UNC 目录只列一次 _previewimg / _九宫格 并读一次 index.json，
    /// 避免逐个文件做多次网络往返导致大目录卡顿。返回：文件名 → 缩略图路径。
    /// </summary>
    public static Dictionary<string, string> BuildThumbnailMap(string dir, IEnumerable<string> mediaFileNames)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(dir)) return map;
        var names = mediaFileNames.Where(n => !string.IsNullOrEmpty(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0) return map;

        var previewDir = Path.Combine(dir, GridPreviewService.DirName);
        var legacyDir = Path.Combine(dir, GridPreviewService.LegacyDirName);
        var previewFiles = ListFilesSafe(previewDir);
        var legacyFiles = ListFilesSafe(legacyDir);
        var indexMap = previewFiles.Count > 0 ? GridPreviewService.ReadIndexNameMap(previewDir) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in names)
        {
            string? hit = FindFile(previewFiles, name + GridPreviewService.MiniSuffix)
                ?? FindFile(previewFiles, name + GridPreviewService.GridSuffix)
                ?? FindFile(previewFiles, name + ".png");
            if (hit == null && indexMap.TryGetValue(name, out var gridName))
                hit = FindFile(previewFiles, gridName);
            if (hit == null)
            {
                hit = FindFile(legacyFiles, name + GridPreviewService.GridSuffix)
                    ?? FindFile(legacyFiles, name + ".png");
            }
            if (hit == null)
            {
                var mediaPath = Path.Combine(dir, name);
                var fb = GridPreviewService.FallbackMiniPath(mediaPath);
                if (fb.Length > 0 && GridPreviewService.IsValidFile(fb)) hit = fb;
                else
                {
                    fb = GridPreviewService.FallbackGridPath(mediaPath);
                    if (fb.Length > 0 && GridPreviewService.IsValidFile(fb)) hit = fb;
                }
            }
            if (hit != null) map[name] = hit;
        }
        return map;
    }

    private static Dictionary<string, string> ListFilesSafe(string dir)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!Directory.Exists(dir)) return map;
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                var n = Path.GetFileName(f);
                if (!string.IsNullOrEmpty(n)) map[n] = f;
            }
        }
        catch { }
        return map;
    }

    private static string? FindFile(Dictionary<string, string> files, string name) =>
        files.TryGetValue(name, out var p) ? p : null;

    public static void NotifyReady(string mediaPath)
    {
        var p = TryGetThumbnail(mediaPath);
        if (p != null) Ready?.Invoke(mediaPath, p);
    }

    public static string EnsurePreviewDir(string mediaPath) => GridPreviewService.EnsurePreviewDir(mediaPath);

    /// <summary>用正在播放的 mpv 截取当前帧（不额外启动进程），缩到 384 宽存成 .mini.jpg；视频目录不可写时存到程序缓存。</summary>
    public static async Task<bool> CaptureFromMpvAsync(MpvProcess mpv, string mediaPath)
    {
        if (!IsLocalMedia(mediaPath)) return false;
        var dest = MiniPath(mediaPath);
        if (dest.Length == 0) return false;
        if (GridPreviewService.IsValidFile(dest)) return true;
        var fb = GridPreviewService.FallbackMiniPath(mediaPath);
        if (fb.Length > 0 && GridPreviewService.IsValidFile(fb)) return true;
        var dir = EnsurePreviewDir(mediaPath);
        bool usePreviewDir = dir.Length > 0 && GridPreviewService.IsDirWritable(dir);
        string outDir;
        if (usePreviewDir)
        {
            outDir = dir;
        }
        else
        {
            outDir = GridPreviewService.FallbackDir;
            try { Directory.CreateDirectory(outDir); } catch { return false; }
            if (!GridPreviewService.IsDirWritable(outDir)) return false;
            dest = fb;
            if (dest.Length == 0) return false;
        }
        var tmp = Path.Combine(outDir, "_cap_" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            await mpv.SendCommandAsync("screenshot-to-file", tmp, "video");
            long lastLen = -1;
            for (int i = 0; i < 40; i++)
            {
                await Task.Delay(100);
                if (!File.Exists(tmp)) continue;
                long len;
                try { len = new FileInfo(tmp).Length; } catch { continue; }
                if (len > 0 && len == lastLen) break;
                lastLen = len;
            }
            if (!File.Exists(tmp)) return false;
            var ok = await Task.Run(() => ConvertToJpeg(tmp, dest, PreviewWidth));
            if (ok) NotifyReady(mediaPath);
            return ok;
        }
        catch (Exception ex)
        {
            Log.Warn("截取缩略图失败: " + ex.Message);
            return false;
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    /// <summary>把任意图片缩放到指定宽度并存成 JPEG（质量 85），先写 .tmp 再原子替换。</summary>
    public static bool ConvertToJpeg(string srcImage, string destJpg, int width)
    {
        try
        {
            var bytes = File.ReadAllBytes(srcImage);
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = Math.Max(16, width);
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();

            var encoder = new JpegBitmapEncoder { QualityLevel = 85 };
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            var dir = Path.GetDirectoryName(destJpg);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = destJpg + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                encoder.Save(fs);
            }
            File.Move(tmp, destJpg, true);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("转换缩略图失败: " + ex.Message);
            return false;
        }
    }
}
