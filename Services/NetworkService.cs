using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace Mvlc.Services;

public sealed class NetworkBinding
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    /// <summary>smb / webdav</summary>
    public string Type { get; set; } = "smb";
    public string Address { get; set; } = "";
    public string Username { get; set; } = "";
    public string PasswordEnc { get; set; } = "";

    [JsonIgnore]
    public string Password { get; set; } = "";

    [JsonIgnore]
    public string TypeLabel => string.Equals(Type, "webdav", StringComparison.OrdinalIgnoreCase) ? "WebDAV" : "SMB";
}

public sealed class NetEntry
{
    public string Name { get; init; } = "";
    /// <summary>SMB：完整 UNC 路径；WebDAV：相对路径（以 / 开头）</summary>
    public string Path { get; init; } = "";
    public bool IsFolder { get; init; }
    public long Size { get; init; }
}

/// <summary>网络位置（SMB 共享 / WebDAV 网盘）的绑定、浏览与播放地址构造。</summary>
public static class NetworkService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    private static readonly HttpClient Http = CreateClient();

    public static List<NetworkBinding> Bindings { get; private set; } = new();
    public static event Action? Changed;

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
    }

    // ================= 持久化 =================

    public static void Load()
    {
        var list = new List<NetworkBinding>();
        try
        {
            if (File.Exists(AppInfo.NetworkPath))
            {
                var json = File.ReadAllText(AppInfo.NetworkPath, Encoding.UTF8);
                var arr = JsonSerializer.Deserialize<List<NetworkBinding>>(json, JsonOpts);
                if (arr != null)
                {
                    foreach (var b in arr)
                    {
                        b.Password = Unprotect(b.PasswordEnc);
                        list.Add(b);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("读取网络绑定失败", ex);
        }
        Bindings = list;
    }

    public static void Save()
    {
        try
        {
            foreach (var b in Bindings) b.PasswordEnc = Protect(b.Password);
            var json = JsonSerializer.Serialize(Bindings, JsonOpts);
            var tmp = AppInfo.NetworkPath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, AppInfo.NetworkPath, true);
        }
        catch (Exception ex)
        {
            Log.Error("保存网络绑定失败", ex);
        }
        Changed?.Invoke();
    }

    public static NetworkBinding Add(NetworkBinding b)
    {
        Bindings.Add(b);
        Save();
        return b;
    }

    public static void Remove(NetworkBinding b)
    {
        Bindings.Remove(b);
        if (string.Equals(b.Type, "smb", StringComparison.OrdinalIgnoreCase))
        {
            try { NativeMethods.WNetCancelConnection2(NormalizeUnc(b.Address), 0, true); } catch { }
        }
        Save();
    }

    // ================= DPAPI =================

    private static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        try
        {
            var bytes = Encoding.UTF8.GetBytes(plain);
            var inBlob = new NativeMethods.DATA_BLOB { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(bytes.Length) };
            Marshal.Copy(bytes, 0, inBlob.pbData, bytes.Length);
            try
            {
                if (!NativeMethods.CryptProtectData(ref inBlob, "MVLC", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out var outBlob)) return "";
                try
                {
                    var outBytes = new byte[outBlob.cbData];
                    Marshal.Copy(outBlob.pbData, outBytes, 0, outBlob.cbData);
                    return Convert.ToBase64String(outBytes);
                }
                finally { NativeMethods.LocalFree(outBlob.pbData); }
            }
            finally { Marshal.FreeHGlobal(inBlob.pbData); }
        }
        catch (Exception ex)
        {
            Log.Warn("加密密码失败: " + ex.Message);
            return "";
        }
    }

    private static string Unprotect(string enc)
    {
        if (string.IsNullOrEmpty(enc)) return "";
        try
        {
            var bytes = Convert.FromBase64String(enc);
            var inBlob = new NativeMethods.DATA_BLOB { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(bytes.Length) };
            Marshal.Copy(bytes, 0, inBlob.pbData, bytes.Length);
            try
            {
                if (!NativeMethods.CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out var outBlob)) return "";
                try
                {
                    var outBytes = new byte[outBlob.cbData];
                    Marshal.Copy(outBlob.pbData, outBytes, 0, outBlob.cbData);
                    return Encoding.UTF8.GetString(outBytes);
                }
                finally { NativeMethods.LocalFree(outBlob.pbData); }
            }
            finally { Marshal.FreeHGlobal(inBlob.pbData); }
        }
        catch
        {
            return "";
        }
    }

    // ================= SMB =================

    public static string NormalizeUnc(string? address)
    {
        var s = (address ?? "").Trim().Replace('/', '\\');
        if (s.Length == 0) return "";
        if (!s.StartsWith(@"\\", StringComparison.Ordinal)) s = @"\\" + s.TrimStart('\\');
        return s.TrimEnd('\\');
    }

    /// <summary>\\server 形式（只有服务器名，没有共享名）。</summary>
    public static bool IsServerRoot(string? unc)
    {
        var s = NormalizeUnc(unc);
        if (!s.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        var rest = s[2..];
        return rest.Length > 0 && !rest.Contains('\\');
    }

    private static string ServerOf(string unc)
    {
        var s = NormalizeUnc(unc);
        var rest = s.StartsWith(@"\\", StringComparison.Ordinal) ? s[2..] : s;
        int idx = rest.IndexOf('\\');
        return idx >= 0 ? rest[..idx] : rest;
    }

    public static bool ConnectSmb(NetworkBinding b, out string error)
    {
        error = "";
        var addr = NormalizeUnc(b.Address);
        if (addr.Length <= 2)
        {
            error = @"地址无效，应为 \\服务器 或 \\服务器\共享名";
            return false;
        }
        string? user = string.IsNullOrWhiteSpace(b.Username) ? null : b.Username.Trim();
        string? pass = string.IsNullOrEmpty(b.Password) ? null : b.Password;
        int rc = TryConnect(addr, user, pass);
        if (rc != 0 && IsServerRoot(addr))
        {
            // 有些系统不允许直接连接服务器根，改用 IPC$ 建立会话
            rc = TryConnect(addr + @"\IPC$", user, pass);
        }
        if (rc == 0) return true;
        error = rc switch
        {
            5 => "拒绝访问（用户名或密码错误）",
            53 => "找不到网络路径",
            67 => "找不到网络名",
            86 => "密码无效",
            1219 => "凭据冲突，请先断开已有连接",
            1326 => "用户名或密码错误",
            1203 => "网络提供商无效",
            _ => "错误码 " + rc
        };
        return false;
    }

    private static int TryConnect(string addr, string? user, string? pass)
    {
        var nr = new NativeMethods.NETRESOURCE { dwType = NativeMethods.RESOURCETYPE_DISK, lpRemoteName = addr };
        int rc = NativeMethods.WNetAddConnection2(ref nr, pass, user, NativeMethods.CONNECT_TEMPORARY);
        if (rc == 1219)
        {
            try { NativeMethods.WNetCancelConnection2(addr, 0, true); } catch { }
            rc = NativeMethods.WNetAddConnection2(ref nr, pass, user, NativeMethods.CONNECT_TEMPORARY);
        }
        return rc;
    }

    /// <summary>枚举服务器上的磁盘共享（跳过 C$ 等管理共享）。</summary>
    public static List<NetEntry> ListShares(string server)
    {
        var result = new List<NetEntry>();
        var srv = server.StartsWith(@"\\", StringComparison.Ordinal) ? server : @"\\" + server;
        int resume = 0;
        int rc = NativeMethods.NetShareEnum(srv, 1, out var buf, -1, out var read, out var total, ref resume);
        if (rc != 0 && rc != 234) return result;
        try
        {
            if (buf == IntPtr.Zero) return result;
            int size = Marshal.SizeOf<NativeMethods.SHARE_INFO_1>();
            for (int i = 0; i < read; i++)
            {
                var info = Marshal.PtrToStructure<NativeMethods.SHARE_INFO_1>(buf + i * size);
                if ((info.shi1_type & 0xFFFF) != NativeMethods.STYPE_DISKTREE) continue;
                if ((info.shi1_type & NativeMethods.STYPE_SPECIAL) != 0) continue;
                var name = info.shi1_netname ?? "";
                if (name.Length == 0 || name.EndsWith("$", StringComparison.Ordinal)) continue;
                result.Add(new NetEntry { Name = name, Path = srv.TrimEnd('\\') + "\\" + name, IsFolder = true });
            }
        }
        finally
        {
            if (buf != IntPtr.Zero) NativeMethods.NetApiBufferFree(buf);
        }
        result.Sort((a, b) => MediaTypes.NaturalCompare(a.Name, b.Name));
        return result;
    }

    public static List<NetEntry> ListSmb(NetworkBinding b, string uncDir)
    {
        var result = new List<NetEntry>();
        if (IsServerRoot(uncDir))
        {
            return ListShares(ServerOf(uncDir));
        }
        var di = new DirectoryInfo(uncDir);
        foreach (var info in di.EnumerateFileSystemInfos())
        {
            if (info is DirectoryInfo d)
            {
                try
                {
                    if (d.Attributes.HasFlag(FileAttributes.System) && d.Attributes.HasFlag(FileAttributes.Hidden)) continue;
                }
                catch { }
                result.Add(new NetEntry { Name = d.Name, Path = d.FullName, IsFolder = true });
            }
            else if (info is FileInfo f)
            {
                result.Add(new NetEntry { Name = f.Name, Path = f.FullName, IsFolder = false, Size = f.Length });
            }
        }
        return result;
    }

    // ================= WebDAV =================

    public static string NormalizeWebDavBase(string? address)
    {
        var s = (address ?? "").Trim();
        if (s.Length == 0) return "";
        if (!s.Contains("://", StringComparison.Ordinal)) s = "http://" + s;
        return s.TrimEnd('/');
    }

    public static string BuildWebDavUrl(string baseUrl, string relPath)
    {
        var b = baseUrl.TrimEnd('/');
        var rel = (relPath ?? "").Replace('\\', '/').Trim('/');
        if (rel.Length == 0) return b + "/";
        var segs = rel.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString);
        return b + "/" + string.Join("/", segs);
    }

    /// <summary>播放地址：把用户名密码嵌进 URL（ffmpeg 的 http 协议会自动转成 Basic 认证头）。</summary>
    public static string BuildWebDavPlayUrl(NetworkBinding b, string relPath)
    {
        var url = BuildWebDavUrl(NormalizeWebDavBase(b.Address), relPath);
        if (string.IsNullOrEmpty(b.Username)) return url;
        try
        {
            var ub = new UriBuilder(url) { UserName = b.Username, Password = b.Password };
            return ub.Uri.AbsoluteUri;
        }
        catch
        {
            return url;
        }
    }

    public static async Task<List<NetEntry>> ListWebDavAsync(NetworkBinding b, string relPath, CancellationToken ct = default)
    {
        var baseUrl = NormalizeWebDavBase(b.Address);
        if (baseUrl.Length == 0) throw new InvalidOperationException("WebDAV 地址为空");
        var baseUri = new Uri(baseUrl + "/");
        var basePath = baseUri.AbsolutePath.TrimEnd('/');
        var url = BuildWebDavUrl(baseUrl, relPath);
        using var req = new HttpRequestMessage(new HttpMethod("PROPFIND"), url);
        req.Headers.Add("Depth", "1");
        if (!string.IsNullOrEmpty(b.Username))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes(b.Username + ":" + b.Password));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
        }
        req.Content = new StringContent(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><D:propfind xmlns:D=\"DAV:\"><D:prop><D:resourcetype/><D:getcontentlength/><D:displayname/></D:prop></D:propfind>",
            Encoding.UTF8, "application/xml");
        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"WebDAV 返回 {(int)resp.StatusCode} {resp.ReasonPhrase}");
        var xml = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ParsePropfind(xml, baseUri, basePath, relPath);
    }

    private static List<NetEntry> ParsePropfind(string xml, Uri baseUri, string basePath, string relPath)
    {
        var result = new List<NetEntry>();
        var doc = XDocument.Parse(xml);
        XNamespace d = "DAV:";
        var selfPath = "/" + (relPath ?? "").Trim('/');
        if (selfPath == "/") selfPath = "/";
        foreach (var resp in doc.Descendants(d + "response"))
        {
            var href = resp.Element(d + "href")?.Value ?? "";
            if (string.IsNullOrEmpty(href)) continue;
            string absPath;
            try
            {
                absPath = Uri.UnescapeDataString(new Uri(baseUri, href).AbsolutePath);
            }
            catch
            {
                absPath = Uri.UnescapeDataString(href);
            }
            string rel;
            if (basePath.Length > 0 && absPath.StartsWith(basePath, StringComparison.OrdinalIgnoreCase))
                rel = absPath[basePath.Length..];
            else
                rel = absPath;
            rel = "/" + rel.Trim('/');
            if (rel.Length > 1 && selfPath.Length > 1 && string.Equals(rel.TrimEnd('/'), selfPath.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)) continue;
            if (rel == "/" && selfPath == "/") continue;

            var prop = resp.Elements(d + "propstat")
                .Select(ps => ps.Element(d + "prop"))
                .FirstOrDefault(p => p != null);
            bool isFolder = prop?.Element(d + "resourcetype")?.Element(d + "collection") != null;
            long size = 0;
            if (long.TryParse(prop?.Element(d + "getcontentlength")?.Value, out var sz)) size = sz;
            var name = prop?.Element(d + "displayname")?.Value;
            if (string.IsNullOrWhiteSpace(name))
            {
                var trimmed = rel.TrimEnd('/');
                int idx = trimmed.LastIndexOf('/');
                name = idx >= 0 ? trimmed[(idx + 1)..] : trimmed;
            }
            if (string.IsNullOrEmpty(name)) continue;
            result.Add(new NetEntry { Name = name!, Path = isFolder ? rel.TrimEnd('/') + "/" : rel, IsFolder = isFolder, Size = size });
        }
        result.Sort((a, b) =>
        {
            if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
            return MediaTypes.NaturalCompare(a.Name, b.Name);
        });
        return result;
    }

    /// <summary>递归展开 WebDAV 文件夹里的媒体文件（用于拖到格子里播放整个文件夹）。</summary>
    public static async Task<List<string>> ExpandWebDavAsync(NetworkBinding b, string relPath, int max = 300, CancellationToken ct = default)
    {
        var files = new List<string>();
        var queue = new Queue<string>();
        queue.Enqueue(relPath);
        while (queue.Count > 0 && files.Count < max)
        {
            var dir = queue.Dequeue();
            List<NetEntry> entries;
            try { entries = await ListWebDavAsync(b, dir, ct).ConfigureAwait(false); }
            catch { continue; }
            foreach (var e in entries)
            {
                if (e.IsFolder) queue.Enqueue(e.Path);
                else if (MediaTypes.IsMediaFile(e.Name) && files.Count < max) files.Add(BuildWebDavPlayUrl(b, e.Path));
            }
        }
        return files;
    }

    public static async Task<(bool ok, string message)> TestAsync(NetworkBinding b)
    {
        try
        {
            if (string.Equals(b.Type, "webdav", StringComparison.OrdinalIgnoreCase))
            {
                var list = await ListWebDavAsync(b, "/").ConfigureAwait(false);
                return (true, $"连接成功，根目录有 {list.Count} 项");
            }
            if (!ConnectSmb(b, out var err)) return (false, err);
            var unc = NormalizeUnc(b.Address);
            if (IsServerRoot(unc))
            {
                var shares = ListShares(ServerOf(unc));
                if (shares.Count == 0) return (false, "已连接，但没有找到可访问的共享文件夹：" + unc);
                return (true, $"连接成功，找到 {shares.Count} 个共享文件夹");
            }
            if (!Directory.Exists(unc)) return (false, "已连接但无法访问目录：" + unc);
            var entries = ListSmb(b, unc);
            return (true, $"连接成功，目录有 {entries.Count} 项");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
