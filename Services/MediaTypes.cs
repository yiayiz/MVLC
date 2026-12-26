namespace Mvlc.Services;

public static class MediaTypes
{
    private static readonly HashSet<string> VideoExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".f4v", ".ts", ".m2ts", ".mts", ".m2t",
        ".mpg", ".mpeg", ".vob", ".rmvb", ".rm", ".webm", ".3gp", ".3g2", ".ogv", ".ogm", ".m4v",
        ".asf", ".divx", ".dat", ".mxf", ".m3u8", ".mpd", ".hevc", ".h264", ".h265", ".av1", ".ivf"
    };

    private static readonly HashSet<string> AudioExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".aac", ".m4a", ".ogg", ".opus", ".wma", ".ape", ".alac", ".ac3", ".dts", ".mka"
    };

    private static readonly HashSet<string> SubtitleExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".srt", ".ass", ".ssa", ".vtt", ".sub", ".idx", ".sup", ".smi", ".lrc"
    };

    public static bool IsVideoFile(string path) => VideoExt.Contains(Path.GetExtension(path));

    public static bool IsAudioFile(string path) => AudioExt.Contains(Path.GetExtension(path));

    public static bool IsMediaFile(string path) => IsVideoFile(path) || IsAudioFile(path);

    public static bool IsSubtitleFile(string path) => SubtitleExt.Contains(Path.GetExtension(path));

    public static bool IsPlayableFile(string path) => IsMediaFile(path) || IsSubtitleFile(path);

    public static string DisplayName(string path)
    {
        if (path.Contains("://", StringComparison.Ordinal))
        {
            try
            {
                var uri = new Uri(path);
                var name = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
                return string.IsNullOrEmpty(name) ? path : name;
            }
            catch
            {
                return path;
            }
        }
        var n = Path.GetFileName(path);
        return string.IsNullOrEmpty(n) ? path : n;
    }

    public static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes:00}:{t.Seconds:00}";
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 0) return "";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{bytes} B" : $"{v:0.#} {units[i]}";
    }

    /// <summary>自然排序：数字按数值比较，忽略大小写。</summary>
    public static int NaturalCompare(string? a, string? b)
    {
        if (ReferenceEquals(a, b)) return 0;
        if (a == null) return -1;
        if (b == null) return 1;
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                var na = a.AsSpan(si, i - si).TrimStart('0');
                var nb = b.AsSpan(sj, j - sj).TrimStart('0');
                if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                int c = na.SequenceCompareTo(nb);
                if (c != 0) return c;
            }
            else
            {
                int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }
}
