using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Mvlc.Services;

namespace Mvlc.Mpv;

/// <summary>mpv 进程启动参数。</summary>
public sealed class MpvStartOptions
{
    public string Hwdec { get; set; } = "auto-safe";
    public bool SubtitleAutoLoad { get; set; } = true;
    public string ScreenshotDir { get; set; } = "";
    public int Volume { get; set; } = 100;
    /// <summary>网络路径（SMB / HTTP / WebDAV）：缓存稍大一些。</summary>
    public bool IsNetwork { get; set; }
    /// <summary>当前布局可见格子数：多路同时播放时限制每路解码线程数，避免线程过度竞争。</summary>
    public int CellCount { get; set; } = 1;
    /// <summary>指定 D3D11 显卡名称子串（空 = 自动）。</summary>
    public string GpuAdapter { get; set; } = "";
}

/// <summary>一个 mpv 子进程 + 命名管道 IPC 客户端。</summary>
public sealed class MpvProcess : IDisposable
{
    private static readonly string[] ObservedProperties =
    {
        "time-pos", "duration", "pause", "speed", "path", "media-title", "filename",
        "width", "height", "eof-reached", "mute", "volume", "idle-active", "core-idle",
        "seeking", "track-list", "video-format", "audio-codec-name", "hwdec-current",
        "user-data/mvlc/activate", "user-data/mvlc/contextmenu"
    };

    private readonly string _pipeName;
    private readonly string _logPath;
    private readonly string _cellTag;
    private Process? _proc;
    private NamedPipeClientStream? _pipe;
    private StreamWriter? _writer;
    private StreamReader? _reader;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private int _requestId;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly Dictionary<string, int> _observeIds = new();
    private readonly Dictionary<int, string> _observeNames = new();
    private readonly Dictionary<string, JsonElement> _props = new();
    private readonly object _propGate = new();
    private int _nextObserveId = 1;
    private CancellationTokenSource? _cts;
    private volatile bool _disposed;
    private volatile bool _started;

    public bool IsRunning => _proc != null && !_proc.HasExited;
    public bool IsConnected => _pipe != null && _pipe.IsConnected;
    public string LogPath => _logPath;
    public int ProcessId => _proc?.Id ?? 0;

    /// <summary>属性变化（在读线程触发，调用方需自行切回 UI 线程）。</summary>
    public event Action<string, JsonElement>? PropertyChanged;

    /// <summary>mpv 事件（end-file / file-loaded / start-file / shutdown 等）。</summary>
    public event Action<string, JsonElement>? EventReceived;

    /// <summary>mpv 进程退出（非主动 Dispose 时触发）。</summary>
    public event Action? Exited;

    public MpvProcess(string cellTag)
    {
        _cellTag = cellTag;
        _pipeName = $"mvlc-{Environment.ProcessId}-{Guid.NewGuid():N}".Substring(0, 28);
        _logPath = Path.Combine(AppInfo.LogDir, $"mpv-{cellTag}.log");
    }

    public async Task StartAsync(IntPtr hostHwnd, string mpvExe, MpvStartOptions options)
    {
        var hwdec = options.Hwdec;
        bool subtitleAutoLoad = options.SubtitleAutoLoad;
        string screenshotDir = options.ScreenshotDir;
        int volume = options.Volume;
        if (_started) throw new InvalidOperationException("mpv 已启动");
        _started = true;
        _disposed = false;
        _cts = new CancellationTokenSource();

        try
        {
            if (File.Exists(_logPath)) File.Delete(_logPath);
        }
        catch { }

        var psi = new ProcessStartInfo
        {
            FileName = mpvExe,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(mpvExe) ?? AppContext.BaseDirectory
        };

        void A(string s) => psi.ArgumentList.Add(s);

        A("--no-config");
        A("--load-scripts=no");
        A("--idle=yes");
        A("--keep-open=yes");
        A("--force-window=no");
        A($"--wid={hostHwnd.ToInt64()}");
        A($@"--input-ipc-server=\\.\pipe\{_pipeName}");
        A("--hwdec=" + (string.IsNullOrWhiteSpace(hwdec) ? "auto-safe" : hwdec));
        A("--vo=gpu-next,gpu");
        if (!string.IsNullOrWhiteSpace(options.GpuAdapter))
            A("--d3d11-adapter=" + options.GpuAdapter.Trim());
        int threads = Math.Clamp(Environment.ProcessorCount / Math.Max(1, options.CellCount), 2, 8);
        A("--vd-lavc-threads=" + threads);
        A("--osc=no");
        A("--osd-level=0");
        A("--input-default-bindings=no");
        A("--input-vo-keyboard=no");
        A("--drag-and-drop=no");
        A("--no-window-dragging");
        A("--input-conf=" + AppInfo.MpvInputConfPath);
        A("--audio-pitch-correction=yes");
        A("--sub-auto=" + (subtitleAutoLoad ? "fuzzy" : "no"));
        A("--sub-codepage=gb18030");
        A("--screenshot-format=png");
        A("--screenshot-directory=" + screenshotDir);
        A("--cache=yes");
        A(options.IsNetwork ? "--demuxer-max-bytes=64MiB" : "--demuxer-max-bytes=32MiB");
        A(options.IsNetwork ? "--demuxer-max-back-bytes=16MiB" : "--demuxer-max-back-bytes=8MiB");
        A("--ytdl=no");
        A("--terminal=no");
        A("--volume=" + Math.Clamp(volume, 0, 100));
        A("--msg-level=all=warn");
        A("--title=MVLC");
        // mpv 的 --log-file 固定按 debug 级别写盘（每路每秒十几 KB），默认关闭；排查问题时设 MVLC_MPV_LOG=1 开启
        if (Environment.GetEnvironmentVariable("MVLC_MPV_LOG") == "1") A("--log-file=" + _logPath);

        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        proc.Exited += (_, _) =>
        {
            if (_disposed) return;
            Log.Warn($"[{_cellTag}] mpv 进程退出 code={(TryGetExitCode(proc))}");
            Exited?.Invoke();
        };
        _proc = proc;
        proc.Start();
        JobObject.Assign(proc);
        Log.Info($"[{_cellTag}] mpv 已启动 pid={proc.Id} hwnd=0x{hostHwnd.ToInt64():X}");

        // 连接命名管道（mpv 启动后创建）
        var deadline = DateTime.UtcNow.AddSeconds(10);
        Exception? last = null;
        while (DateTime.UtcNow < deadline)
        {
            if (proc.HasExited) throw new InvalidOperationException("mpv 进程启动后立即退出");
            try
            {
                var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(250, _cts.Token);
                _pipe = pipe;
                _reader = new StreamReader(pipe, new UTF8Encoding(false), false, 16384, leaveOpen: true);
                _writer = new StreamWriter(pipe, new UTF8Encoding(false), 16384, leaveOpen: true) { AutoFlush = true };
                break;
            }
            catch (TimeoutException ex) { last = ex; }
            catch (IOException ex) { last = ex; await Task.Delay(80); }
            catch (OperationCanceledException) { throw; }
        }
        if (_pipe == null)
            throw new TimeoutException("连接 mpv IPC 超时: " + last?.Message);

        _ = Task.Run(ReadLoopAsync);

        foreach (var p in ObservedProperties)
        {
            int id = _nextObserveId++;
            _observeIds[p] = id;
            _observeNames[id] = p;
            await SendCommandAsync("observe_property", id, p);
        }
    }

    private static int TryGetExitCode(Process p)
    {
        try { return p.ExitCode; } catch { return -1; }
    }

    private async Task ReadLoopAsync()
    {
        try
        {
            while (!_disposed && _reader != null)
            {
                var line = await _reader.ReadLineAsync();
                if (line == null) break;
                if (line.Length == 0) continue;
                HandleLine(line);
            }
        }
        catch (Exception ex)
        {
            if (!_disposed) Log.Warn($"[{_cellTag}] IPC 读取结束: {ex.Message}");
        }
        finally
        {
            foreach (var kv in _pending)
                kv.Value.TrySetException(new IOException("mpv IPC 连接已断开"));
            _pending.Clear();
        }
    }

    private void HandleLine(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;

            if (root.TryGetProperty("event", out var evEl))
            {
                var ev = evEl.GetString() ?? "";
                if (ev == "property-change")
                {
                    if (root.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var id) &&
                        _observeNames.TryGetValue(id, out var name))
                    {
                        JsonElement value = default;
                        bool hasValue = root.TryGetProperty("data", out var data) && data.ValueKind != JsonValueKind.Null && data.ValueKind != JsonValueKind.Undefined;
                        if (hasValue) value = data.Clone();
                        lock (_propGate) { _props[name] = hasValue ? value : default; }
                        try { PropertyChanged?.Invoke(name, value); } catch (Exception ex) { Log.Error($"[{_cellTag}] PropertyChanged 处理异常", ex); }
                    }
                }
                else
                {
                    try { EventReceived?.Invoke(ev, root.Clone()); } catch (Exception ex) { Log.Error($"[{_cellTag}] EventReceived 处理异常", ex); }
                }
                return;
            }

            if (root.TryGetProperty("request_id", out var ridEl) && ridEl.TryGetInt32(out var rid))
            {
                if (_pending.TryRemove(rid, out var tcs))
                {
                    tcs.TrySetResult(root.Clone());
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[{_cellTag}] 解析 IPC 行失败: {ex.Message}");
        }
    }

    public async Task<JsonElement> SendCommandAsync(params object?[] args)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(MpvProcess));
        if (_writer == null) throw new InvalidOperationException("mpv IPC 尚未连接");
        int id = Interlocked.Increment(ref _requestId);
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;

        var payload = new Dictionary<string, object?> { ["command"] = args, ["request_id"] = id };
        var json = JsonSerializer.Serialize(payload);

        await _writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await _writer.WriteLineAsync(json).ConfigureAwait(false);
            await _writer.FlushAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _pending.TryRemove(id, out _);
            throw new IOException("发送 mpv 命令失败: " + ex.Message, ex);
        }
        finally
        {
            _writeLock.Release();
        }

        using var cts = new CancellationTokenSource(6000);
        using var reg = cts.Token.Register(() =>
        {
            if (_pending.TryRemove(id, out var t)) t.TrySetException(new TimeoutException("mpv 命令超时"));
        });
        var result = await tcs.Task.ConfigureAwait(false);
        if (result.TryGetProperty("error", out var err) && err.GetString() is { } es && es != "success")
            throw new InvalidOperationException($"mpv 命令失败: {es}");
        return result;
    }

    public void PostCommand(params object?[] args)
    {
        _ = Task.Run(async () =>
        {
            try { await SendCommandAsync(args).ConfigureAwait(false); }
            catch (Exception ex) { if (!_disposed) Log.Warn($"[{_cellTag}] 命令 {string.Join(" ", args)} 失败: {ex.Message}"); }
        });
    }

    public Task SetPropertyAsync(string name, object? value) => SendCommandAsync("set_property", name, value);

    public Task LoadFileAsync(string path, string mode = "replace") => SendCommandAsync("loadfile", path, mode);

    public Task SeekAsync(double seconds, string mode = "absolute") => SendCommandAsync("seek", seconds, mode);

    public Task ScreenshotAsync(string mode = "subtitles") => SendCommandAsync("screenshot", mode);

    public bool TryGetProp(string name, out JsonElement value)
    {
        lock (_propGate)
        {
            if (_props.TryGetValue(name, out value) && value.ValueKind != JsonValueKind.Undefined && value.ValueKind != JsonValueKind.Null)
                return true;
        }
        value = default;
        return false;
    }

    public double GetDouble(string name, double fallback = 0)
    {
        if (TryGetProp(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)) return d;
        return fallback;
    }

    public bool GetBool(string name, bool fallback = false)
    {
        if (TryGetProp(name, out var v))
        {
            if (v.ValueKind == JsonValueKind.True) return true;
            if (v.ValueKind == JsonValueKind.False) return false;
        }
        return fallback;
    }

    public string GetString(string name, string fallback = "")
    {
        if (TryGetProp(name, out var v) && v.ValueKind == JsonValueKind.String) return v.GetString() ?? fallback;
        return fallback;
    }

    public async Task QuitAsync()
    {
        try
        {
            if (IsConnected)
            {
                using var cts = new CancellationTokenSource(800);
                await SendCommandAsync("quit").WaitAsync(TimeSpan.FromMilliseconds(800)).ConfigureAwait(false);
            }
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts?.Cancel(); } catch { }
        try
        {
            if (_writer != null && _pipe != null && _pipe.IsConnected)
            {
                _writer.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?> { ["command"] = new object?[] { "quit" } }));
                _writer.Flush();
            }
        }
        catch { }
        try { _pipe?.Dispose(); } catch { }
        var p = _proc;
        _proc = null;
        _pipe = null;
        _writer = null;
        _reader = null;
        try { _cts?.Dispose(); } catch { }
        _cts = null;
        foreach (var kv in _pending) kv.Value.TrySetException(new ObjectDisposedException(nameof(MpvProcess)));
        _pending.Clear();
        if (p != null)
        {
            // 不在 UI 线程等待 mpv 退出：后台等一小会儿，还没退就强杀
            _ = Task.Run(() =>
            {
                try
                {
                    if (!p.WaitForExit(350))
                    {
                        try { p.Kill(entireProcessTree: true); } catch { }
                        try { p.WaitForExit(500); } catch { }
                    }
                }
                catch { }
                try { p.Dispose(); } catch { }
            });
        }
    }
}
