using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Mvlc.Services;

/// <summary>进程级 Job Object：主程序退出（包括崩溃）时自动结束所有 mpv 子进程。</summary>
public static class JobObject
{
    private static IntPtr _job = IntPtr.Zero;
    private static readonly object Gate = new();

    public static void Init()
    {
        lock (Gate)
        {
            if (_job != IntPtr.Zero) return;
            try
            {
                _job = NativeMethods.CreateJobObject(IntPtr.Zero, null);
                if (_job == IntPtr.Zero) return;
                var info = new NativeMethods.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                info.BasicLimitInformation.LimitFlags = NativeMethods.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
                int size = Marshal.SizeOf<NativeMethods.JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
                if (!NativeMethods.SetInformationJobObject(_job, NativeMethods.JobObjectExtendedLimitInformation, ref info, (uint)size))
                    Log.Warn("设置 Job Object 失败: " + Marshal.GetLastWin32Error());
            }
            catch (Exception ex)
            {
                Log.Warn("初始化 Job Object 失败: " + ex.Message);
            }
        }
    }

    public static void Assign(Process process)
    {
        lock (Gate)
        {
            if (_job == IntPtr.Zero) return;
            try
            {
                if (!NativeMethods.AssignProcessToJobObject(_job, process.Handle))
                    Log.Warn($"加入 Job Object 失败: pid={process.Id} err={Marshal.GetLastWin32Error()}");
            }
            catch (Exception ex)
            {
                Log.Warn("加入 Job Object 失败: " + ex.Message);
            }
        }
    }

    /// <summary>退出时强制结束所有已加入的 mpv 子进程（兜底，确保不残留）。</summary>
    public static void TerminateAll()
    {
        lock (Gate)
        {
            if (_job == IntPtr.Zero) return;
            try { NativeMethods.TerminateJobObject(_job, 1); }
            catch (Exception ex) { Log.Warn("结束 mpv 子进程失败: " + ex.Message); }
        }
    }
}
