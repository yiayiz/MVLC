using System.Text;

namespace Mvlc.Services;

public static class Log
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Init()
    {
        try
        {
            _path = Path.Combine(AppInfo.LogDir, "mvlc.log");
            if (File.Exists(_path) && new FileInfo(_path).Length > 4 * 1024 * 1024)
            {
                var old = _path + ".old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(_path, old);
            }
        }
        catch
        {
            _path = null;
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        if (_path == null) return;
        try
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
            lock (Gate)
            {
                File.AppendAllText(_path, line, Encoding.UTF8);
            }
        }
        catch
        {
            // 日志失败不影响主流程
        }
    }
}
