using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Mvlc.Services;

[StructLayout(LayoutKind.Sequential)]
public struct POINTL
{
    public int x;
    public int y;
}

[ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IOleDropTarget
{
    [PreserveSig]
    int DragEnter([MarshalAs(UnmanagedType.Interface)] IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect);

    [PreserveSig]
    int DragOver(uint grfKeyState, POINTL pt, ref uint pdwEffect);

    [PreserveSig]
    int DragLeave();

    [PreserveSig]
    int Drop([MarshalAs(UnmanagedType.Interface)] IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect);
}

public sealed class DropTarget : IOleDropTarget
{
    private const uint DropEffectCopy = 1;
    private const uint DropEffectNone = 0;
    private const short CfHDrop = 15;

    private readonly Action _onDragEnter;
    private readonly Action _onDragLeave;
    private readonly Action<string[]> _onDrop;

    public DropTarget(Action onDragEnter, Action onDragLeave, Action<string[]> onDrop)
    {
        _onDragEnter = onDragEnter;
        _onDragLeave = onDragLeave;
        _onDrop = onDrop;
    }

    public int DragEnter(IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect)
    {
        if (HasFiles(pDataObj))
        {
            pdwEffect = DropEffectCopy;
            try { _onDragEnter(); } catch { }
        }
        else
        {
            pdwEffect = DropEffectNone;
        }
        return 0;
    }

    public int DragOver(uint grfKeyState, POINTL pt, ref uint pdwEffect)
    {
        pdwEffect = DropEffectCopy;
        return 0;
    }

    public int DragLeave()
    {
        try { _onDragLeave(); } catch { }
        return 0;
    }

    public int Drop(IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect)
    {
        var files = ExtractFiles(pDataObj);
        if (files.Length > 0)
        {
            pdwEffect = DropEffectCopy;
            try { _onDrop(files); } catch { }
        }
        else
        {
            pdwEffect = DropEffectNone;
        }
        return 0;
    }

    private static bool HasFiles(IDataObject? data)
    {
        if (data == null) return false;
        try
        {
            var fmt = new FORMATETC
            {
                cfFormat = CfHDrop,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = -1,
                tymed = TYMED.TYMED_HGLOBAL
            };
            return data.QueryGetData(ref fmt) == 0;
        }
        catch
        {
            return false;
        }
    }

    public static string[] ExtractFiles(IDataObject? data)
    {
        if (data == null) return Array.Empty<string>();
        var result = new List<string>();
        try
        {
            var fmt = new FORMATETC
            {
                cfFormat = CfHDrop,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = -1,
                tymed = TYMED.TYMED_HGLOBAL
            };
            if (data.QueryGetData(ref fmt) != 0) return Array.Empty<string>();
            data.GetData(ref fmt, out STGMEDIUM medium);
            try
            {
                var hDrop = medium.unionmember;
                if (hDrop == IntPtr.Zero) return Array.Empty<string>();
                uint count = NativeMethods.DragQueryFile(hDrop, 0xFFFFFFFF, null, 0);
                for (uint i = 0; i < count; i++)
                {
                    uint len = NativeMethods.DragQueryFile(hDrop, i, null, 0);
                    var sb = new StringBuilder((int)len + 2);
                    NativeMethods.DragQueryFile(hDrop, i, sb, len + 1);
                    var s = sb.ToString();
                    if (!string.IsNullOrEmpty(s)) result.Add(s);
                }
            }
            finally
            {
                NativeMethods.ReleaseStgMedium(ref medium);
            }
        }
        catch
        {
            // 忽略格式异常
        }
        return result.ToArray();
    }
}

public static class DropTargetRegistry
{
    private static readonly Dictionary<IntPtr, DropTarget> Registered = new();
    private static readonly object Gate = new();

    public static bool Register(IntPtr hwnd, DropTarget target)
    {
        if (hwnd == IntPtr.Zero) return false;
        lock (Gate)
        {
            if (Registered.ContainsKey(hwnd)) return true;
            try
            {
                int hr = NativeMethods.RegisterDragDrop(hwnd, target);
                if (hr == unchecked((int)0x80040101)) // DRAGDROP_E_ALREADYREGISTERED：mpv 自己注册过，先撤销再接管
                {
                    NativeMethods.RevokeDragDrop(hwnd);
                    hr = NativeMethods.RegisterDragDrop(hwnd, target);
                }
                if (hr == 0)
                {
                    Registered[hwnd] = target;
                    return true;
                }
                Log.Warn($"RegisterDragDrop 失败 hwnd=0x{hwnd.ToInt64():X} hr=0x{hr:X8}");
                return false;
            }
            catch (Exception ex)
            {
                Log.Warn("RegisterDragDrop 异常: " + ex.Message);
                return false;
            }
        }
    }

    public static void Unregister(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        lock (Gate)
        {
            if (!Registered.Remove(hwnd)) return;
            try { NativeMethods.RevokeDragDrop(hwnd); } catch { }
        }
    }
}
