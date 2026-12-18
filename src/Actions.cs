using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace MemoryViewer
{
    enum KillResult { Ok, Gone, Denied, Failed }

    struct Target
    {
        public int Pid, ParentPid;
        public long CreateTime;
    }

    /// <summary>结束进程、整理内存。每次动手前都核对进程的启动时间，防止进程号被别的程序重新使用后误伤。</summary>
    static class Actions
    {
        static bool SameProcess(IntPtr h, long createTime)
        {
            long c, e, k, u;
            if (!Native.GetProcessTimes(h, out c, out e, out k, out u)) return true; // 读不到就不拦
            return c == createTime;
        }

        public static bool IsAlive(Target t)
        {
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.SYNCHRONIZE, false, t.Pid);
            if (h == IntPtr.Zero) return Marshal.GetLastWin32Error() == Native.ERROR_ACCESS_DENIED;
            try
            {
                if (!SameProcess(h, t.CreateTime)) return false;
                return Native.WaitForSingleObject(h, 0) != 0;
            }
            finally { Native.CloseHandle(h); }
        }

        public static KillResult Kill(Target t, int selfPid)
        {
            if (t.Pid == selfPid || t.Pid <= 4) return KillResult.Failed;
            IntPtr h = Native.OpenProcess(Native.PROCESS_TERMINATE | Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.SYNCHRONIZE, false, t.Pid);
            if (h == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == Native.ERROR_INVALID_PARAMETER) return KillResult.Gone;
                if (err == Native.ERROR_ACCESS_DENIED) return KillResult.Denied;
                return KillResult.Failed;
            }
            try
            {
                if (!SameProcess(h, t.CreateTime)) return KillResult.Gone;
                if (Native.WaitForSingleObject(h, 0) == 0) return KillResult.Gone;
                if (!Native.TerminateProcess(h, 1))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (Native.WaitForSingleObject(h, 0) == 0) return KillResult.Gone;
                    return err == Native.ERROR_ACCESS_DENIED ? KillResult.Denied : KillResult.Failed;
                }
                Native.WaitForSingleObject(h, 3000);
                return KillResult.Ok;
            }
            finally { Native.CloseHandle(h); }
        }

        /// <summary>先结束最上层的进程，免得它把刚结束的子进程又拉起来。</summary>
        public static Dictionary<KillResult, int> KillMany(IList<Target> targets, int selfPid)
        {
            var set = new HashSet<int>(targets.Select(t => t.Pid));
            var ordered = targets.OrderBy(t => set.Contains(t.ParentPid) ? 1 : 0).ToList();
            var result = new Dictionary<KillResult, int> { { KillResult.Ok, 0 }, { KillResult.Gone, 0 }, { KillResult.Denied, 0 }, { KillResult.Failed, 0 } };
            foreach (var t in ordered) result[Kill(t, selfPid)]++;
            return result;
        }

        public static bool Trim(Target t)
        {
            IntPtr h = Native.OpenProcess(Native.PROCESS_SET_QUOTA | Native.PROCESS_QUERY_LIMITED_INFORMATION, false, t.Pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                if (!SameProcess(h, t.CreateTime)) return false;
                return Native.EmptyWorkingSet(h);
            }
            finally { Native.CloseHandle(h); }
        }

        public static long AvailablePhys()
        {
            Native.PERFORMANCE_INFORMATION pi;
            if (!Native.GetPerformanceInfo(out pi, Marshal.SizeOf(typeof(Native.PERFORMANCE_INFORMATION)))) return 0;
            return (long)pi.PhysicalAvailable.ToUInt64() * (long)pi.PageSize.ToUInt64();
        }
    }
}
