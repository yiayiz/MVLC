using System.Reflection;
using System.Text;

namespace Mvlc.Services;

public sealed class ChangelogEntry
{
    public string Version { get; init; } = "";
    public List<string> Lines { get; init; } = new();
}

public static class Changelog
{
    private static List<ChangelogEntry>? _entries;

    public static IReadOnlyList<ChangelogEntry> Entries => _entries ??= Load();

    public static string BuildDisplayText()
    {
        var sb = new StringBuilder();
        foreach (var e in Entries)
        {
            sb.Append(e.Version);
            if (e.Version == AppInfo.Version) sb.Append("   当前版本");
            sb.AppendLine();
            foreach (var line in e.Lines)
            {
                sb.Append("· ").AppendLine(line);
            }
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    private static List<ChangelogEntry> Load()
    {
        var list = new List<ChangelogEntry>();
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG.md");
            if (stream == null) return list;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            ChangelogEntry? current = null;
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                var t = line.Trim();
                if (t.StartsWith("## "))
                {
                    current = new ChangelogEntry { Version = t[3..].Trim() };
                    list.Add(current);
                }
                else if (current != null && (t.StartsWith("- ") || t.StartsWith("* ")))
                {
                    current.Lines.Add(t[2..].Trim());
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("读取更新日志失败", ex);
        }
        return list;
    }
}
