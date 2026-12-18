using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace MemoryViewer
{
    static class Native
    {
        public const uint PROCESS_TERMINATE = 0x0001;
        public const uint PROCESS_SET_QUOTA = 0x0100;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint SYNCHRONIZE = 0x00100000;
        public const int STATUS_INFO_LENGTH_MISMATCH = unchecked((int)0xC0000004);
        public const int ERROR_ACCESS_DENIED = 5;
        public const int ERROR_INVALID_PARAMETER = 87;

        [DllImport("ntdll.dll")]
        public static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);

        [DllImport("ntdll.dll")]
        public static extern int NtQueryInformationProcess(IntPtr process, int infoClass, IntPtr buffer, int length, out int returnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool TerminateProcess(IntPtr h, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);

        [DllImport("kernel32.dll")]
        public static extern uint WaitForSingleObject(IntPtr h, uint ms);

        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool EmptyWorkingSet(IntPtr h);

        [StructLayout(LayoutKind.Sequential)]
        public struct PERFORMANCE_INFORMATION
        {
            public uint cb;
            public UIntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable,
                SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
            public uint HandleCount, ProcessCount, ThreadCount;
        }

        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION info, int size);

        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr h);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);

        [DllImport("user32.dll")]
        public static extern int GetWindowTextLength(IntPtr h);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr h, uint cmd);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr h, int index);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr OpenSCManager(string machine, string database, uint access);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool EnumServicesStatusEx(IntPtr scm, int infoLevel, uint serviceType, uint serviceState,
            IntPtr buffer, int bufSize, out int bytesNeeded, out int returned, ref int resume, string group);

        [DllImport("advapi32.dll")]
        public static extern bool CloseServiceHandle(IntPtr h);

        /// <summary>可见的顶层主窗口（不含工具窗、被隐藏的商店应用窗、子对话框）。</summary>
        public static Dictionary<int, string> GetAppWindows()
        {
            var result = new Dictionary<int, string>();
            EnumWindowsProc cb = (h, l) =>
            {
                if (!IsWindowVisible(h)) return true;
                if (GetWindow(h, 4) != IntPtr.Zero) return true; // 有所有者的是对话框
                int ex = GetWindowLong(h, -20);
                if ((ex & 0x80) != 0) return true; // 工具窗
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                int len = GetWindowTextLength(h);
                if (len <= 0) return true;
                var sb = new StringBuilder(len + 1);
                GetWindowText(h, sb, sb.Capacity);
                int pid;
                GetWindowThreadProcessId(h, out pid);
                string t = sb.ToString();
                if (t == "Program Manager") return true;
                string old;
                if (!result.TryGetValue(pid, out old) || t.Length > old.Length) result[pid] = t;
                return true;
            };
            EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return result;
        }

        /// <summary>这些进程有几个能正常关闭的窗口（包括在别的虚拟桌面上的）。</summary>
        public static int CountCloseableWindows(HashSet<int> pids)
        {
            return PostCloseToWindows(pids, false);
        }

        /// <summary>给这些进程的所有可见顶层窗口发送“关闭”，相当于点窗口右上角的 ×。</summary>
        public static int PostCloseToWindows(HashSet<int> pids, bool send = true)
        {
            int count = 0;
            EnumWindowsProc cb = (h, l) =>
            {
                if (!IsWindowVisible(h)) return true;
                if (GetWindow(h, 4) != IntPtr.Zero) return true;
                int pid;
                GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains(pid)) return true;
                // 桌面和任务栏本身不能发“关闭”（给桌面发会弹出关机对话框）
                var cls = new StringBuilder(64);
                GetClassName(h, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return true;
                if ((GetWindowLong(h, -20) & 0x80) != 0) return true;
                if (GetWindowTextLength(h) <= 0) return true;
                if (send) PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
                count++;
                return true;
            };
            EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return count;
        }

        /// <summary>每个服务所在进程：pid → 服务名和显示名。</summary>
        public static Dictionary<int, List<KeyValuePair<string, string>>> GetServicesByPid()
        {
            var map = new Dictionary<int, List<KeyValuePair<string, string>>>();
            IntPtr scm = OpenSCManager(null, null, 0x0004);
            if (scm == IntPtr.Zero) return map;
            IntPtr buf = IntPtr.Zero;
            try
            {
                int needed, returned, resume = 0;
                uint types = 0x30 | 0x40; // 普通服务 + 每个用户各自的服务
                EnumServicesStatusEx(scm, 0, types, 1, IntPtr.Zero, 0, out needed, out returned, ref resume, null);
                if (needed <= 0) return map;
                int size = needed + 4096;
                buf = Marshal.AllocHGlobal(size);
                resume = 0;
                if (!EnumServicesStatusEx(scm, 0, types, 1, buf, size, out needed, out returned, ref resume, null)) return map;
                int stride = IntPtr.Size == 8 ? 56 : 44;
                int pidOffset = IntPtr.Size * 2 + 28;
                for (int i = 0; i < returned; i++)
                {
                    IntPtr e = buf + i * stride;
                    string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, 0)) ?? "";
                    string display = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, IntPtr.Size)) ?? name;
                    int pid = Marshal.ReadInt32(e, pidOffset);
                    if (pid == 0) continue;
                    List<KeyValuePair<string, string>> list;
                    if (!map.TryGetValue(pid, out list)) { list = new List<KeyValuePair<string, string>>(); map[pid] = list; }
                    list.Add(new KeyValuePair<string, string>(name, display));
                }
            }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                CloseServiceHandle(scm);
            }
            return map;
        }

        public static string GetImagePath(IntPtr h)
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }

        public static string GetCommandLine(IntPtr h)
        {
            int size = 2048;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                IntPtr buf = Marshal.AllocHGlobal(size);
                try
                {
                    int ret;
                    int status = NtQueryInformationProcess(h, 60, buf, size, out ret);
                    if (status == STATUS_INFO_LENGTH_MISMATCH || status == unchecked((int)0x80000005) || status == unchecked((int)0xC0000023))
                    {
                        size = Math.Max(ret, size * 2) + 64;
                        continue;
                    }
                    if (status != 0) return null;
                    int len = (ushort)Marshal.ReadInt16(buf, 0);
                    IntPtr str = Marshal.ReadIntPtr(buf, IntPtr.Size);
                    if (len == 0 || str == IntPtr.Zero) return null;
                    return Marshal.PtrToStringUni(str, len / 2);
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            return null;
        }

        public static void SetDarkTitleBar(IntPtr hwnd, bool dark)
        {
            int v = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref v, 4);
        }
    }
}
