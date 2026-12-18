using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace MemoryViewer
{
    sealed class ProcInfo
    {
        public int Pid, ParentPid, SessionId;
        public long CreateTime, PrivateWS, WorkingSet, Commit;
        public string Exe = "", ExeKey = "";
        public string Path, CommandLine, FileDesc, Company, Product;
        public string WindowTitle;
        public bool HasWindow;
        public List<KeyValuePair<string, string>> Services;
    }

    sealed class Snapshot
    {
        public List<ProcInfo> Procs = new List<ProcInfo>();
        public Dictionary<int, ProcInfo> ByPid = new Dictionary<int, ProcInfo>();
        public long TotalPhys, AvailPhys, CommitTotal, CommitLimit, KernelPaged, KernelNonpaged, SystemCache;
        public DateTime Time;
    }

    sealed class ProcData
    {
        public ProcInfo P;
        public string Role;
        public bool Critical;
    }

    sealed class GroupData
    {
        public string Key, Name, Desc, Tip, Note, IconPath;
        public Cat Cat;
        public Safety Safety;
        public bool HasWindow, IsScript;
        public long Private, WorkingSet, Commit;
        public List<ProcData> Procs = new List<ProcData>();
        public ProcInfo Main;
    }

    /// <summary>读取所有进程和整机内存。只在后台线程上使用。</summary>
    sealed class Collector
    {
        sealed class Static
        {
            public string Path, CommandLine;
        }

        sealed class VerInfo
        {
            public string Desc, Company, Product;
        }

        readonly Dictionary<string, Static> cache = new Dictionary<string, Static>();
        readonly Dictionary<string, VerInfo> verCache = new Dictionary<string, VerInfo>(StringComparer.OrdinalIgnoreCase);
        Dictionary<int, List<KeyValuePair<string, string>>> services = new Dictionary<int, List<KeyValuePair<string, string>>>();
        DateTime servicesAt = DateTime.MinValue;
        IntPtr buffer = IntPtr.Zero;
        int bufferSize = 0;

        public Snapshot Collect()
        {
            var s = new Snapshot { Time = DateTime.Now };
            ReadProcesses(s);

            Native.PERFORMANCE_INFORMATION pi;
            if (Native.GetPerformanceInfo(out pi, Marshal.SizeOf(typeof(Native.PERFORMANCE_INFORMATION))))
            {
                long page = (long)pi.PageSize.ToUInt64();
                s.TotalPhys = (long)pi.PhysicalTotal.ToUInt64() * page;
                s.AvailPhys = (long)pi.PhysicalAvailable.ToUInt64() * page;
                s.CommitTotal = (long)pi.CommitTotal.ToUInt64() * page;
                s.CommitLimit = (long)pi.CommitLimit.ToUInt64() * page;
                s.KernelPaged = (long)pi.KernelPaged.ToUInt64() * page;
                s.KernelNonpaged = (long)pi.KernelNonpaged.ToUInt64() * page;
                s.SystemCache = (long)pi.SystemCache.ToUInt64() * page;
            }

            if ((DateTime.Now - servicesAt).TotalSeconds > 8)
            {
                try { services = Native.GetServicesByPid(); } catch { }
                servicesAt = DateTime.Now;
            }

            Dictionary<int, string> windows;
            try { windows = Native.GetAppWindows(); } catch { windows = new Dictionary<int, string>(); }

            var alive = new HashSet<string>();
            foreach (var p in s.Procs)
            {
                string key = p.Pid + ":" + p.CreateTime;
                alive.Add(key);
                Static st;
                if (!cache.TryGetValue(key, out st))
                {
                    st = ReadStatic(p.Pid);
                    cache[key] = st;
                }
                p.Path = st.Path;
                p.CommandLine = st.CommandLine;
                if (p.Path != null)
                {
                    var v = GetVersion(p.Path);
                    p.FileDesc = v.Desc;
                    p.Company = v.Company;
                    p.Product = v.Product;
                }
                string title;
                if (windows.TryGetValue(p.Pid, out title)) { p.HasWindow = true; p.WindowTitle = title; }
                List<KeyValuePair<string, string>> svc;
                if (services.TryGetValue(p.Pid, out svc)) p.Services = svc;
            }
            foreach (var k in cache.Keys.Where(k => !alive.Contains(k)).ToList()) cache.Remove(k);
            return s;
        }

        void ReadProcesses(Snapshot s)
        {
            if (buffer == IntPtr.Zero) { bufferSize = 1 << 20; buffer = Marshal.AllocHGlobal(bufferSize); }
            int ret;
            int status;
            while ((status = Native.NtQuerySystemInformation(5, buffer, bufferSize, out ret)) == Native.STATUS_INFO_LENGTH_MISMATCH)
            {
                Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
                bufferSize = Math.Max(ret + (1 << 16), bufferSize * 2);
                buffer = Marshal.AllocHGlobal(bufferSize);
            }
            if (status != 0) throw new InvalidOperationException("无法读取程序列表（错误码 0x" + status.ToString("X8") + "）");

            int offset = 0;
            while (true)
            {
                IntPtr e = buffer + offset;
                int next = Marshal.ReadInt32(e, 0x00);
                var p = new ProcInfo();
                p.PrivateWS = Marshal.ReadInt64(e, 0x08);
                p.CreateTime = Marshal.ReadInt64(e, 0x20);
                int nameLen = (ushort)Marshal.ReadInt16(e, 0x38);
                IntPtr namePtr = Marshal.ReadIntPtr(e, 0x40);
                p.Pid = (int)Marshal.ReadIntPtr(e, 0x50).ToInt64();
                p.ParentPid = (int)Marshal.ReadIntPtr(e, 0x58).ToInt64();
                p.SessionId = Marshal.ReadInt32(e, 0x64);
                p.WorkingSet = Marshal.ReadInt64(e, 0x90);
                p.Commit = Marshal.ReadInt64(e, 0xC8);
                p.Exe = p.Pid == 0 ? "Idle" : (namePtr != IntPtr.Zero && nameLen > 0 ? Marshal.PtrToStringUni(namePtr, nameLen / 2) : "System");
                p.ExeKey = ExeKeyOf(p.Exe);
                if (p.Pid != 0)
                {
                    s.Procs.Add(p);
                    s.ByPid[p.Pid] = p;
                }
                if (next == 0) break;
                offset += next;
            }
        }

        /// <summary>快速读一次每个进程实际占用的内存（进程号:启动时间 → 字节），用来算“释放”前后差多少。</summary>
        public static Dictionary<string, long> QuickPrivate()
        {
            var map = new Dictionary<string, long>();
            int size = 1 << 20;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                int ret, status;
                while ((status = Native.NtQuerySystemInformation(5, buf, size, out ret)) == Native.STATUS_INFO_LENGTH_MISMATCH)
                {
                    Marshal.FreeHGlobal(buf);
                    buf = IntPtr.Zero;
                    size = Math.Max(ret + (1 << 16), size * 2);
                    buf = Marshal.AllocHGlobal(size);
                }
                if (status != 0) return map;
                int offset = 0;
                while (true)
                {
                    IntPtr e = buf + offset;
                    int next = Marshal.ReadInt32(e, 0);
                    int pid = (int)Marshal.ReadIntPtr(e, 0x50).ToInt64();
                    map[pid + ":" + Marshal.ReadInt64(e, 0x20)] = Marshal.ReadInt64(e, 0x08);
                    if (next == 0) break;
                    offset += next;
                }
            }
            finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
            return map;
        }

        public static string ExeKeyOf(string exe)
        {
            string k = exe.ToLowerInvariant();
            return k.EndsWith(".exe") ? k.Substring(0, k.Length - 4) : k;
        }

        static Static ReadStatic(int pid)
        {
            var st = new Static();
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return st;
            try
            {
                st.Path = Native.GetImagePath(h);
                st.CommandLine = Native.GetCommandLine(h);
            }
            catch { }
            finally { Native.CloseHandle(h); }
            return st;
        }

        VerInfo GetVersion(string path)
        {
            VerInfo v;
            if (verCache.TryGetValue(path, out v)) return v;
            v = new VerInfo();
            try
            {
                var fv = FileVersionInfo.GetVersionInfo(path);
                v.Desc = Clean(fv.FileDescription);
                v.Company = Clean(fv.CompanyName);
                v.Product = Clean(fv.ProductName);
            }
            catch { }
            verCache[path] = v;
            return v;
        }

        static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            return s.Trim();
        }
    }

    /// <summary>把进程按“属于哪个软件”分组，并写出每个进程具体在干什么。</summary>
    static class Grouper
    {
        static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        static readonly Regex VersionSeg = new Regex(@"^(app-|v)?\d+([._-]\d+)+.*$|^\d+$|^[0-9a-f]{16,}$", RegexOptions.IgnoreCase);
        static readonly HashSet<string> GenericSeg = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "bin", "app", "application", "resources", "x64", "x86", "amd64", "program", "current", "lib", "runtime", "dist", "build",
            "release", "win64", "win32", "windows", "binaries", "scripts", "cef", "core", "main", "launcher", "plugins", "node", "python"
        };
        static readonly HashSet<string> GenericScript = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "main", "app", "server", "run", "launch", "index", "start", "cli", "__main__", "webui", "api", "entry", "bootstrap", "watch", "mcp", "worker", "daemon", "service"
        };
        static readonly HashSet<string> UvValueOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "--index-strategy", "--keyring-provider", "--exclude-newer", "--from", "--with", "--with-editable", "--with-requirements", "--python", "-p",
            "--index", "--index-url", "--extra-index-url", "--default-index", "--cache-dir", "--directory", "--project", "--config-file", "--link-mode",
            "--resolution", "--prerelease", "--env-file", "--find-links", "-f", "--refresh-package", "--reinstall-package", "--upgrade-package", "-P",
            "--python-preference", "--color", "--allow-insecure-host", "--exclude-newer-package", "--fork-strategy", "--config-setting", "-C",
        };

        static readonly HashSet<string> GenericDir = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "src", "bin", "dist", "lib", "launcher", "scripts", "script", "runtime", "app", "build", "out", "node", "python", "server", "tools", "node_modules", ".bin", "cli", "resources", "Scripts"
        };

        // 这些目录里的软件按惯例装在“厂商\产品”两级文件夹下，可以按前两级合并同一软件的多个程序
        static readonly string[] InstallBases = BuildInstallBases();

        static string[] BuildInstallBases()
        {
            var list = new List<string>();
            Action<string> add = p => { if (!string.IsNullOrEmpty(p)) list.Add(p.TrimEnd('\\') + "\\"); };
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            add(Path.Combine(local, "Programs"));
            add(local);
            add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            add(Environment.GetEnvironmentVariable("ProgramW6432"));
            add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
            return list.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Length).ToArray();
        }

        public static List<GroupData> Build(Snapshot s, int selfPid)
        {
            // 第一遍：已知软件的安装目录，用来把同目录下的其他进程也归过去
            var knownRoots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in s.Procs)
            {
                string gid = Knowledge.GroupIdForExe(p.ExeKey);
                if (gid == null || p.Path == null || IsUnderWindows(p.Path)) continue;
                var g = Knowledge.Group(gid);
                if (g != null && g.Cat == Cat.System) continue;
                string root = AppRoot(p.Path);
                if (root != null && !knownRoots.ContainsKey(root)) knownRoots[root] = "k:" + gid;
            }

            int selfSession = System.Diagnostics.Process.GetCurrentProcess().SessionId;
            var memo = new Dictionary<int, string>();
            var visiting = new HashSet<int>();
            Func<ProcInfo, string> keyOf = null;

            Func<ProcInfo, ProcInfo> parentOf = p =>
            {
                ProcInfo par;
                if (p.ParentPid == 0 || p.ParentPid == p.Pid) return null;
                if (!s.ByPid.TryGetValue(p.ParentPid, out par)) return null;
                if (par.CreateTime > p.CreateTime) return null; // 父进程号已被别的程序重新使用
                return par;
            };

            Func<ProcInfo, bool> isGenericHost = p => p == null || Knowledge.KindOf(p.ExeKey) == Kind.Host;
            Func<ProcInfo, bool> isTerminal = p => p != null && Knowledge.KindOf(p.ExeKey) == Kind.Terminal;
            Func<string, bool> isSystemKey = k =>
            {
                if (k.StartsWith("w:") || k.StartsWith("d:")) return true;
                if (k.StartsWith("k:")) { var g = Knowledge.Group(k.Substring(2)); return g != null && g.Cat == Cat.System; }
                return false;
            };

            keyOf = p =>
            {
                string memoKey;
                if (memo.TryGetValue(p.Pid, out memoKey)) return memoKey;
                if (!visiting.Add(p.Pid)) return "n:" + p.ExeKey;
                string k = Compute(p, s, parentOf, keyOf, isGenericHost, isTerminal, isSystemKey, knownRoots, selfPid);
                visiting.Remove(p.Pid);
                memo[p.Pid] = k;
                return k;
            };

            var groups = new Dictionary<string, GroupData>();
            foreach (var p in s.Procs)
            {
                string k = keyOf(p);
                // 同一台电脑上其他登录用户的程序单独成组，免得关自己的软件时连带关掉别人的
                if (p.SessionId != 0 && p.SessionId != selfSession) k += "@" + p.SessionId;
                GroupData g;
                if (!groups.TryGetValue(k, out g)) { g = new GroupData { Key = k }; groups[k] = g; }
                g.Procs.Add(new ProcData { P = p });
                long priv = p.ExeKey == "memory compression" ? p.WorkingSet : p.PrivateWS;
                g.Private += priv;
                g.WorkingSet += p.WorkingSet;
                g.Commit += p.Commit;
                if (p.HasWindow) g.HasWindow = true;
            }

            foreach (var g in groups.Values)
            {
                int at = g.Key.LastIndexOf('@');
                string baseKey = at > 0 && g.Key.Substring(at + 1).All(char.IsDigit) ? g.Key.Substring(0, at) : g.Key;
                string realKey = g.Key;
                g.Key = baseKey;
                Describe(g, s, parentOf);
                g.Key = realKey;
                if (realKey != baseKey)
                {
                    g.Name += "（其他登录用户）";
                    g.Note = "这是同一台电脑上另一个登录用户的程序。" + (g.Note ?? "");
                }
            }
            return groups.Values.ToList();
        }

        static string Compute(ProcInfo p, Snapshot s, Func<ProcInfo, ProcInfo> parentOf, Func<ProcInfo, string> keyOf,
            Func<ProcInfo, bool> isGenericHost, Func<ProcInfo, bool> isTerminal, Func<string, bool> isSystemKey,
            Dictionary<string, string> knownRoots, int selfPid)
        {
            if (p.Pid == selfPid) return "k:self";
            if (p.Pid == 4) return "k:syscore";
            if (p.Path != null && p.Path.IndexOf("\\Wuthering Waves", StringComparison.OrdinalIgnoreCase) >= 0 && Knowledge.KindOf(p.ExeKey) == Kind.Normal) return "k:wutheringwaves";
            string gid = Knowledge.GroupIdForExe(p.ExeKey);
            var parent = parentOf(p);
            var kind = Knowledge.KindOf(p.ExeKey);

            if (kind == Kind.WebView)
            {
                var a = parent;
                while (a != null && Knowledge.KindOf(a.ExeKey) == Kind.WebView) a = parentOf(a);
                if (a != null && !isGenericHost(a)) return keyOf(a);
                return "k:webview2";
            }

            if (gid != null) return "k:" + gid;

            if (kind == Kind.Shell || kind == Kind.Helper)
            {
                if (parent != null && !isGenericHost(parent) && !isTerminal(parent))
                {
                    string pk = keyOf(parent);
                    if (!isSystemKey(pk)) return pk;
                }
                return "s:" + p.Pid + ":" + p.CreateTime;
            }

            if (p.Path != null && IsUnderWindows(p.Path))
            {
                if (p.Path.IndexOf("\\DriverStore\\", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "d:" + (p.Company ?? p.ExeKey);
                return "k:winother";
            }

            // 没有窗口、由某个软件启动的后台进程，算在那个软件名下
            if (!p.HasWindow && parent != null && !isGenericHost(parent) && !isTerminal(parent))
            {
                string pk = keyOf(parent);
                if (!isSystemKey(pk)) return pk;
            }

            if (p.Path != null)
            {
                string root = AppRoot(p.Path);
                if (root != null)
                {
                    string known;
                    if (knownRoots.TryGetValue(root, out known)) return known;
                    return "a:" + root;
                }
            }
            if (p.Path == null && p.SessionId == 0) return "n:" + p.ExeKey;
            return "n:" + p.ExeKey;
        }

        static bool IsUnderWindows(string path)
        {
            return path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>软件的安装目录，比如 Google\Chrome、Tencent\Weixin、商店应用的包名。</summary>
        public static string AppRoot(string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (dir == null) return null;
            dir = dir.TrimEnd('\\') + "\\";
            int wa = dir.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase);
            if (wa >= 0)
            {
                string rest = dir.Substring(wa + 13);
                string pkg = rest.Split('\\')[0];
                int us = pkg.IndexOf('_');
                return "pkg\\" + (us > 0 ? pkg.Substring(0, us) : pkg);
            }
            int steam = dir.IndexOf("\\steamapps\\common\\", StringComparison.OrdinalIgnoreCase);
            if (steam >= 0)
            {
                string game = dir.Substring(steam + 18).Split('\\')[0];
                return "steam\\" + game;
            }
            string rel = null;
            foreach (var b in InstallBases)
            {
                if (dir.StartsWith(b, StringComparison.OrdinalIgnoreCase)) { rel = dir.Substring(b.Length); break; }
            }
            if (rel != null)
            {
                var segs = rel.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                int limit = segs.Length > 0 && segs[0].Equals("Common Files", StringComparison.OrdinalIgnoreCase) ? 3 : 2;
                var take = new List<string>();
                foreach (var seg in segs)
                {
                    if (take.Count >= limit) break;
                    if (VersionSeg.IsMatch(seg) || GenericSeg.Contains(seg)) break;
                    take.Add(seg);
                }
                if (take.Count == 0) return segs.Length > 0 ? segs[0] : null;
                return string.Join("\\", take);
            }
            // 其他位置（别的盘、桌面、下载文件夹等）：用程序所在的完整文件夹，只去掉末尾的版本号和 bin 之类的通用文件夹，
            // 免得不同文件夹里的两个软件被当成一个
            var parts = dir.TrimEnd('\\').Split('\\').ToList();
            while (parts.Count > 2 && (VersionSeg.IsMatch(parts[parts.Count - 1]) || GenericSeg.Contains(parts[parts.Count - 1])))
                parts.RemoveAt(parts.Count - 1);
            return "dir\\" + string.Join("\\", parts);
        }

        static void Describe(GroupData g, Snapshot s, Func<ProcInfo, ProcInfo> parentOf)
        {
            string k = g.Key;
            var procs = g.Procs.Select(x => x.P).ToList();
            var pidSet = new HashSet<int>(procs.Select(x => x.Pid));

            // 主程序：有窗口的、或者父进程不在组里的、占内存最多的非辅助进程
            g.Main = procs
                .OrderByDescending(p => Knowledge.KindOf(p.ExeKey) == Kind.Normal || Knowledge.KindOf(p.ExeKey) == Kind.Terminal)
                .ThenByDescending(p => p.HasWindow)
                .ThenByDescending(p => !pidSet.Contains(p.ParentPid))
                .ThenByDescending(p => p.PrivateWS)
                .First();
            g.IconPath = (g.Main.Path != null) ? g.Main.Path : procs.Where(p => p.Path != null).Select(p => p.Path).FirstOrDefault();

            if (k.StartsWith("k:"))
            {
                var info = Knowledge.Group(k.Substring(2));
                g.Name = info.Name;
                g.Desc = info.Desc;
                g.Tip = info.Tip;
                g.Note = info.Note;
                g.Safety = info.Safety;
                g.Cat = info.Cat ?? (g.HasWindow ? Cat.App : Cat.Background);
                if (info.Id == "winother" || info.Id == "syscore" || info.Id == "svchost" || info.Id == "defender" || info.Id == "winui") g.IconPath = null;
            }
            else if (k.StartsWith("s:"))
            {
                g.IsScript = true;
                DescribeScript(g, procs);
            }
            else
            {
                var m = g.Main;
                string name = BestName(m);
                g.Name = name;
                string desc = m.FileDesc != null && !string.Equals(m.FileDesc, name, StringComparison.OrdinalIgnoreCase) ? m.FileDesc : null;
                var parts = new List<string>();
                if (desc != null) parts.Add(desc);
                if (m.Company != null) parts.Add(m.Company);
                if (k.StartsWith("d:")) { parts.Insert(0, "硬件驱动的配套程序"); }
                if (parts.Count == 0)
                {
                    parts.Add(m.Path == null ? "后台程序（没有权限读取它的详细信息，以管理员身份打开本工具能看到更多）" : "位于 " + Path.GetDirectoryName(m.Path));
                }
                g.Desc = string.Join(" · ", parts);
                g.Cat = k.StartsWith("d:") ? Cat.System : (g.HasWindow ? Cat.App : Cat.Background);
                g.Safety = k.StartsWith("d:") ? Safety.Caution : Safety.Normal;
                g.Tip = g.Cat == Cat.App ? Knowledge.TipApp : Knowledge.TipBackground;
                if (k.StartsWith("d:")) g.Note = "这是硬件驱动的配套程序，结束后相关硬件功能可能失效。";
                if (procs.Any(p => p.SessionId == 0) && g.Cat != Cat.System && m.Path == null)
                    g.Note = "这是系统后台服务，结束后它对应的功能会停止，有的会自动重新启动。";
            }

            foreach (var pd in g.Procs)
            {
                pd.Role = RoleOf(pd.P, g);
                pd.Critical = Knowledge.CriticalExe.Contains(pd.P.ExeKey) || g.Safety == Safety.Critical;
            }
            g.Procs.Sort((a, b) => (b.P.ExeKey == "memory compression" ? b.P.WorkingSet : b.P.PrivateWS)
                .CompareTo(a.P.ExeKey == "memory compression" ? a.P.WorkingSet : a.P.PrivateWS));
        }

        static readonly Regex ShippingExe = new Regex(@"-(Win64|Win32|WinGDK)-Shipping$", RegexOptions.IgnoreCase);
        static readonly HashSet<string> GameDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "Binaries", "Win64", "Win32", "WinGDK", "Client", "Game", "Engine", "Bin", "x64" };

        static string BestName(ProcInfo m)
        {
            if (m.Path != null && ShippingExe.IsMatch(Path.GetFileNameWithoutExtension(m.Path)) && m.FileDesc == null)
            {
                // 虚幻引擎做的游戏，程序名都是 xxx-Win64-Shipping，用游戏所在文件夹的名字更好认
                string d = Path.GetDirectoryName(m.Path);
                while (!string.IsNullOrEmpty(d))
                {
                    string leaf = Path.GetFileName(d.TrimEnd('\\'));
                    if (string.IsNullOrEmpty(leaf)) break;
                    if (!GameDirs.Contains(leaf)) return Regex.Replace(leaf, @"\s*[\(（][^\)）]*[\)）]\s*$", "").Trim();
                    d = Path.GetDirectoryName(d.TrimEnd('\\'));
                }
            }
            string desc = m.FileDesc;
            if (desc != null && desc.Length <= 40 && !Regex.IsMatch(desc, @"^(electron|chromium|node\.?js|python|java\(tm\).*|.*helper.*|.*host.*)$", RegexOptions.IgnoreCase))
                return desc;
            if (m.Product != null && m.Product.Length <= 40 && !Regex.IsMatch(m.Product, @"^(electron|chromium|node\.?js|microsoft® windows® operating system)$", RegexOptions.IgnoreCase))
                return m.Product;
            string f;
            if (Knowledge.Friendly.TryGetValue(m.ExeKey, out f)) return f;
            return Path.GetFileNameWithoutExtension(m.Exe);
        }

        static void DescribeScript(GroupData g, List<ProcInfo> procs)
        {
            var big = procs.OrderByDescending(p => p.PrivateWS).First();
            bool comfy = procs.Any(p => p.CommandLine != null && p.CommandLine.IndexOf("comfyui", StringComparison.OrdinalIgnoreCase) >= 0);
            g.Cat = g.HasWindow ? Cat.App : Cat.Background;
            g.Safety = Safety.Normal;
            if (comfy)
            {
                g.Name = "ComfyUI";
                g.Desc = "AI 出图、出视频用的 ComfyUI（用 Python 运行）。生成时会把 AI 模型放进内存。";
                g.Tip = Knowledge.TipAI;
                g.Note = "结束后正在进行的生成任务会中断。";
                g.Main = procs.Where(p => p.CommandLine != null && p.CommandLine.IndexOf("comfyui", StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderByDescending(p => p.PrivateWS).First();
                g.IconPath = null;
                return;
            }
            var kind = Knowledge.KindOf(big.ExeKey);
            string friendly;
            Knowledge.Friendly.TryGetValue(big.ExeKey, out friendly);
            string script = ScriptName(big);
            if (script != null && friendly != null)
            {
                g.Name = script + "（" + friendly + "）";
                g.Desc = "用 " + friendly.Replace("程序", "").Replace("命令行", "").Trim() + " 运行的程序 · " + ScriptPath(big);
            }
            else if (friendly != null)
            {
                g.Name = friendly;
                g.Desc = kind == Kind.Shell ? "命令行窗口，以及在里面运行的程序。" : (big.Path ?? big.Exe);
            }
            else
            {
                g.Name = BestName(big);
                g.Desc = big.FileDesc ?? big.Path ?? big.Exe;
            }
            if (big.PrivateWS > 4L << 30 && (big.ExeKey.StartsWith("python")))
                g.Tip = "Python 程序占这么多内存，通常是在运行 AI 模型或处理大量数据。用完关掉就能腾出来。";
            else
                g.Tip = "这是用脚本或命令行启动的程序。用不到的话可以关掉。";
            g.Note = "结束后这个程序正在做的事会中断。";
            g.Main = big;
            g.IconPath = big.Path;
        }

        static string Tokenize(string cmd, out List<string> args)
        {
            args = new List<string>();
            if (cmd == null) return null;
            int i = 0;
            while (i < cmd.Length)
            {
                while (i < cmd.Length && char.IsWhiteSpace(cmd[i])) i++;
                if (i >= cmd.Length) break;
                var sb = new System.Text.StringBuilder();
                bool q = false;
                while (i < cmd.Length && (q || !char.IsWhiteSpace(cmd[i])))
                {
                    if (cmd[i] == '"') q = !q; else sb.Append(cmd[i]);
                    i++;
                }
                args.Add(sb.ToString());
            }
            return args.Count > 0 ? args[0] : null;
        }

        /// <summary>脚本程序的名字，比如 ComfyUI、comfyui-gateway、godot_ai。</summary>
        public static string ScriptName(ProcInfo p)
        {
            List<string> a;
            Tokenize(p.CommandLine, out a);
            if (a.Count < 2) return null;
            for (int i = 1; i < a.Count; i++)
            {
                string t = a[i];
                if (t == "-m" && i + 1 < a.Count) return a[i + 1];
                if (p.ExeKey == "uv" || p.ExeKey == "uvx")
                {
                    if (t.StartsWith("-"))
                    {
                        if (!t.Contains("=") && UvValueOptions.Contains(t)) i++; // 跳过这个选项后面跟的值
                        continue;
                    }
                    if (t == "tool" || t == "run" || t == "uvx" || t == "pip") continue;
                    return t;
                }
                if (t.StartsWith("-")) continue;
                bool isScriptFile = Regex.IsMatch(t, @"\.(py|pyw|js|mjs|cjs|ts|mts|jar|rb|php|pl|ps1|bat|cmd)$", RegexOptions.IgnoreCase);
                if (!isScriptFile && i == 1 && (t.Contains("\\") || t.Contains("/")) && Knowledge.KindOf(p.ExeKey) == Kind.Helper)
                {
                    // 没有扩展名的脚本（比如 uv 生成的 Scripts\godot-ai），直接用文件名
                    string leaf = Path.GetFileName(t.Replace('/', '\\').TrimEnd('\\'));
                    if (leaf.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) leaf = leaf.Substring(0, leaf.Length - 4);
                    if (!string.IsNullOrEmpty(leaf) && !GenericScript.Contains(leaf)) return leaf;
                }
                if (isScriptFile)
                {
                    string file = t.Replace('/', '\\');
                    string nameNoExt = Path.GetFileNameWithoutExtension(file);
                    if (!GenericScript.Contains(nameNoExt)) return nameNoExt;
                    string dir = Path.GetDirectoryName(file);
                    while (!string.IsNullOrEmpty(dir))
                    {
                        string leaf = Path.GetFileName(dir.TrimEnd('\\'));
                        if (string.IsNullOrEmpty(leaf) || leaf == "..") break;
                        if (!GenericDir.Contains(leaf) && !leaf.EndsWith(":")) return leaf;
                        dir = Path.GetDirectoryName(dir.TrimEnd('\\'));
                    }
                    // 相对路径：看解释器所在目录
                    if (p.Path != null)
                    {
                        string d = Path.GetDirectoryName(p.Path);
                        while (!string.IsNullOrEmpty(d))
                        {
                            string leaf = Path.GetFileName(d.TrimEnd('\\'));
                            if (string.IsNullOrEmpty(leaf)) break;
                            if (!GenericDir.Contains(leaf) && !VersionSeg.IsMatch(leaf) && !leaf.StartsWith("Python", StringComparison.OrdinalIgnoreCase) && !leaf.Equals("nodejs", StringComparison.OrdinalIgnoreCase))
                                return leaf;
                            d = Path.GetDirectoryName(d.TrimEnd('\\'));
                        }
                    }
                    return nameNoExt;
                }
            }
            return null;
        }

        static string ScriptPath(ProcInfo p)
        {
            List<string> a;
            Tokenize(p.CommandLine, out a);
            for (int i = 1; i < a.Count; i++)
            {
                if (a[i] == "-m" && i + 1 < a.Count) return "模块 " + a[i + 1];
                if (Regex.IsMatch(a[i], @"\.(py|pyw|js|mjs|cjs|ts|mts|jar|rb|php|pl|ps1|bat|cmd)$", RegexOptions.IgnoreCase)) return a[i];
            }
            return p.Path ?? p.Exe;
        }

        static readonly Dictionary<string, string> UtilitySub = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "network.mojom.NetworkService", "网络服务（负责所有上网请求）" },
            { "storage.mojom.StorageService", "存储服务（缓存、本地数据）" },
            { "audio.mojom.AudioService", "声音服务" },
            { "video_capture.mojom.VideoCaptureService", "摄像头服务" },
            { "data_decoder.mojom.DataDecoderService", "数据解析" },
            { "chrome.mojom.UtilWin", "系统辅助工具" },
            { "on_device_model.mojom.OnDeviceModelService", "本地 AI 模型" },
            { "proxy_resolver.mojom.ProxyResolverFactory", "网络代理设置解析" },
            { "printing.mojom.PrintBackendService", "打印" },
            { "media.mojom.MediaFoundationServiceBroker", "视频播放解码" },
            { "media.mojom.CdmServiceBroker", "受保护视频播放" },
            { "edge_search_indexer.mojom.SearchIndexerInterfaceBroker", "历史记录搜索" },
            { "edge_collections.mojom.CollectionsDataManager", "收藏集" },
            { "unzip.mojom.Unzipper", "解压" },
            { "screen_ai.mojom.ScreenAIServiceFactory", "屏幕文字识别" },
            { "tracing.mojom.TracingService", "性能跟踪" },
        };

        static string RoleOf(ProcInfo p, GroupData g)
        {
            if (p.ExeKey == "svchost")
            {
                if (p.Services == null || p.Services.Count == 0) return "系统服务";
                var names = p.Services.Select(x => Knowledge.ServiceText(x.Key, x.Value)).Distinct().ToList();
                string list = string.Join("、", names.Take(4));
                return "服务：" + list + (names.Count > 4 ? " 等 " + names.Count + " 个" : "");
            }

            string cmd = p.CommandLine ?? "";
            var mt = Regex.Match(cmd, @"--type=([\w-]+)");
            string chromium = null;
            if (mt.Success)
            {
                string t = mt.Groups[1].Value;
                if (t == "renderer")
                {
                    if (cmd.Contains("--extension-process")) chromium = "扩展程序";
                    else if (g.Key == "k:chrome" || g.Key == "k:edge" || g.Key == "k:firefox" || g.Key.StartsWith("k:browser") || g.Key == "k:brave" || g.Key == "k:vivaldi" || g.Key == "k:opera")
                        chromium = "网页（一个或几个标签页）";
                    else chromium = "界面页面";
                }
                else if (t == "gpu-process") chromium = "显卡加速（画面绘制）";
                else if (t == "utility")
                {
                    var ms = Regex.Match(cmd, @"--utility-sub-type=([\w.]+)");
                    string sub;
                    chromium = ms.Success && UtilitySub.TryGetValue(ms.Groups[1].Value, out sub) ? sub : "辅助服务";
                }
                else if (t == "crashpad-handler") chromium = "崩溃时收集错误报告";
                else if (t == "broker") chromium = "权限辅助进程";
                else chromium = "辅助进程（" + t + "）";
            }

            string role;
            if (Knowledge.KindOf(p.ExeKey) == Kind.WebView)
            {
                role = "内嵌网页组件" + (chromium != null ? "：" + chromium : "：主程序");
            }
            else if (chromium != null)
            {
                role = chromium;
            }
            else if (Knowledge.ExeRole.TryGetValue(p.ExeKey, out role))
            {
                // 用说明库里的
            }
            else if (p.FileDesc == "Claude Code")
            {
                role = "Claude Code 会话（或它启动的子任务）";
            }
            else if (Knowledge.KindOf(p.ExeKey) == Kind.Helper || Knowledge.KindOf(p.ExeKey) == Kind.Shell)
            {
                string friendly;
                Knowledge.Friendly.TryGetValue(p.ExeKey, out friendly);
                string script = ScriptName(p);
                bool mcp = cmd.IndexOf("mcp", StringComparison.OrdinalIgnoreCase) >= 0;
                if (cmd.IndexOf("comfyui", StringComparison.OrdinalIgnoreCase) >= 0 && cmd.IndexOf("main.py", StringComparison.OrdinalIgnoreCase) >= 0)
                    role = "ComfyUI 主程序（AI 模型在这里）";
                else if (mcp && script != null) role = "外接工具（MCP）：" + script;
                else if (script != null) role = (friendly ?? p.Exe) + "：" + script;
                else if (Knowledge.KindOf(p.ExeKey) == Kind.Shell) role = (friendly ?? p.Exe) + (p.HasWindow ? "（" + p.WindowTitle + "）" : "");
                else role = friendly ?? p.FileDesc ?? p.Exe;
            }
            else if (p == g.Main || (p.Path != null && g.Main != null && string.Equals(p.Path, g.Main.Path, StringComparison.OrdinalIgnoreCase) && !mt.Success))
            {
                role = "主程序";
            }
            else
            {
                role = p.FileDesc ?? Path.GetFileNameWithoutExtension(p.Exe);
            }

            if (role == "主程序" && p.HasWindow) role = "主程序 · 窗口：" + p.WindowTitle;
            else if (p.HasWindow && !role.Contains(p.WindowTitle ?? "\u0000") && Knowledge.KindOf(p.ExeKey) != Kind.Shell) role += " · 窗口：" + p.WindowTitle;
            return role;
        }
    }
}
