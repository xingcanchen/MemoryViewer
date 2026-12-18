using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace MemoryViewer
{
    /// <summary>
    /// 自检：MemoryViewer.exe --selftest 结果文件。把审查里退回过的问题写成能自动判断的检查，改代码后跑一遍。
    /// </summary>
    static class SelfTest
    {
        public static int Run(string outFile)
        {
            var log = new StringBuilder();
            int failed = 0;
            Action<string, bool> check = (name, ok) =>
            {
                log.AppendLine((ok ? "通过  " : "失败  ") + name);
                if (!ok) failed++;
            };

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            // 不同文件夹里的两个软件不能被分到一组（否则“关闭”会连带结束另一个）
            check("别的盘上不同文件夹的软件分开",
                Grouper.AppRoot(@"D:\Tools\Portable\A\a.exe") != Grouper.AppRoot(@"E:\Tools\Portable\B\b.exe"));
            check("同一个盘上不同文件夹的软件分开",
                Grouper.AppRoot(@"D:\Tools\Portable\A\a.exe") != Grouper.AppRoot(@"D:\Tools\Portable\B\b.exe"));
            check("下载文件夹里不同子文件夹的软件分开",
                Grouper.AppRoot(Path.Combine(user, @"Downloads\x\x.exe")) != Grouper.AppRoot(Path.Combine(user, @"Downloads\y\y.exe")));
            check("同一厂商的不同产品分开",
                Grouper.AppRoot(Path.Combine(pf, @"Tencent\Weixin\Weixin.exe")) != Grouper.AppRoot(Path.Combine(pf, @"Tencent\QQNT\QQ.exe")));
            check("Common Files 下不同组件分开",
                Grouper.AppRoot(Path.Combine(pf, @"Common Files\Microsoft Shared\ClickToRun\a.exe")) != Grouper.AppRoot(Path.Combine(pf, @"Common Files\Microsoft Shared\ink\b.exe")));
            // 同一个软件的多个程序仍然合在一起
            check("Chrome 识别为 Google\\Chrome",
                Grouper.AppRoot(Path.Combine(pf, @"Google\Chrome\Application\chrome.exe")) == @"Google\Chrome");
            check("同一软件 bin 子文件夹里的程序合在一起",
                Grouper.AppRoot(Path.Combine(local, @"Programs\antigravity\resources\bin\language_server.exe")) == Grouper.AppRoot(Path.Combine(local, @"Programs\antigravity\Antigravity.exe")));
            check("带版本号文件夹的程序合在一起",
                Grouper.AppRoot(Path.Combine(pf, @"Tencent\Weixin\4.2.0.53\crashpad_handler.exe")) == Grouper.AppRoot(Path.Combine(pf, @"Tencent\Weixin\Weixin.exe")));
            check("商店应用按包名分组",
                Grouper.AppRoot(@"C:\Program Files\WindowsApps\OpenAI.Codex_26.1_x64__abc\app\ChatGPT.exe") == Grouper.AppRoot(@"C:\Program Files\WindowsApps\OpenAI.Codex_26.1_x64__abc\app\resources\codex.exe"));

            // 复制和悬停时，启动命令里的密钥要遮住
            string red = ProcVM.Redact("node server.js --api-key=sk-abc123 --token xyz789 PASSWORD=hunter2 --port 8000");
            check("启动命令里的密钥被遮住", !red.Contains("sk-abc123") && !red.Contains("xyz789") && !red.Contains("hunter2") && red.Contains("--port 8000"));
            string red2 = ProcVM.Redact("curl -H \"Authorization: Bearer DEMO_KEY\" https://u:p4ss@host/x?access_token=T0K&page=2 --password s3cret --cookie SID=c00kie");
            check("Bearer、网址里的密码、带空格的参数都被遮住",
                !red2.Contains("DEMO_KEY") && !red2.Contains("p4ss") && !red2.Contains("T0K") && !red2.Contains("s3cret") && !red2.Contains("c00kie") && red2.Contains("page=2"));

            // 其他登录用户的进程不在“整组关闭”的对象里
            check("整组关闭不含其他登录用户的进程", MainVM.TargetsForTest(Process.GetCurrentProcess().SessionId + 1000) == 0 && MainVM.TargetsForTest(Process.GetCurrentProcess().SessionId) == 1);

            // 脚本程序的名字
            var uv = new ProcInfo { Exe = "uv.exe", ExeKey = "uv", CommandLine = "\"C:\\x\\uv.exe\" tool uvx --isolated --index-strategy first-index --keyring-provider disabled --exclude-newer 2026-01-01 godot-ai --port 8000" };
            check("uv 启动的工具名识别为 godot-ai", Grouper.ScriptName(uv) == "godot-ai");
            var py = new ProcInfo { Exe = "python.exe", ExeKey = "python", Path = @"D:\a\python\python.exe", CommandLine = "\"D:\\a\\python\\python.exe\" -s -u \"D:\\a\\ComfyUI\\main.py\" --listen" };
            check("main.py 用所在文件夹名 ComfyUI", Grouper.ScriptName(py) == "ComfyUI");

            // 进程号被别的程序重新使用时，不能误杀
            Process victim = null;
            try
            {
                victim = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 30 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false });
                System.Threading.Thread.Sleep(300);
                long ct = victim.StartTime.ToFileTimeUtc();
                var wrong = new Target { Pid = victim.Id, CreateTime = ct + 1 };
                var r1 = Actions.Kill(wrong, -1);
                victim.Refresh();
                check("启动时间对不上时不结束进程", r1 == KillResult.Gone && !victim.HasExited);
                check("启动时间对不上时不释放内存", !Actions.Trim(wrong));
                var right = new Target { Pid = victim.Id, CreateTime = ct };
                check("启动时间对得上时能识别为同一进程", Actions.IsAlive(right));
                var r2 = Actions.Kill(right, -1);
                victim.WaitForExit(3000);
                check("启动时间对得上时能结束", r2 == KillResult.Ok && victim.HasExited);
            }
            catch (Exception ex) { check("结束进程测试出错：" + ex.Message, false); }
            finally { try { if (victim != null && !victim.HasExited) victim.Kill(); } catch { } }

            // 内存地图：排一次版后不能又把自己标成“需要重新排版”（否则会一直占满 CPU），面积要和占用成正比
            try
            {
                var panel = new TreemapPanel { Gap = 0 };
                for (int i = 1; i <= 6; i++)
                    panel.Children.Add(new System.Windows.Controls.ContentControl { DataContext = new TileVM { Weight = i * 100 }, Content = new System.Windows.Controls.TextBlock { Text = "程序 " + i } });
                panel.Measure(new System.Windows.Size(600, 240));
                panel.Arrange(new System.Windows.Rect(0, 0, 600, 240));
                bool stable = panel.IsMeasureValid && panel.IsArrangeValid;
                foreach (System.Windows.UIElement c in panel.Children) stable &= c.IsMeasureValid && c.IsArrangeValid;
                check("内存地图排版一次就稳定，不会反复重算", stable);
                var big = (System.Windows.FrameworkElement)panel.Children[5];
                var small = (System.Windows.FrameworkElement)panel.Children[0];
                double ratio = (big.RenderSize.Width * big.RenderSize.Height) / Math.Max(1, small.RenderSize.Width * small.RenderSize.Height);
                check("内存地图方块面积和占用成正比（6 倍占用 → " + ratio.ToString("0.0") + " 倍面积）", ratio > 5.5 && ratio < 6.5);
            }
            catch (Exception ex) { check("内存地图测试出错：" + ex.Message, false); }

            check("不会结束本工具自己", Actions.Kill(new Target { Pid = Process.GetCurrentProcess().Id }, Process.GetCurrentProcess().Id) == KillResult.Failed);

            // 桌面和任务栏不在“可关闭窗口”里（给桌面发关闭会弹出关机框）
            var explorers = new HashSet<int>();
            foreach (var p in Process.GetProcessesByName("explorer")) explorers.Add(p.Id);
            int deskWindows = 0;
            Native.EnumWindows((h, l) =>
            {
                int pid; Native.GetWindowThreadProcessId(h, out pid);
                if (!explorers.Contains(pid)) return true;
                var cls = new StringBuilder(64); Native.GetClassName(h, cls, 64);
                if (cls.ToString() == "Progman" || cls.ToString() == "Shell_TrayWnd") deskWindows++;
                return true;
            }, IntPtr.Zero);
            int closeable = Native.CountCloseableWindows(explorers);
            int folders = 0;
            Native.EnumWindows((h, l) =>
            {
                int pid; Native.GetWindowThreadProcessId(h, out pid);
                if (!explorers.Contains(pid) || !Native.IsWindowVisible(h)) return true;
                var cls = new StringBuilder(64); Native.GetClassName(h, cls, 64);
                if (cls.ToString() == "CabinetWClass") folders++;
                return true;
            }, IntPtr.Zero);
            check("桌面和任务栏不算可关闭的窗口（找到 " + deskWindows + " 个桌面/任务栏窗口，可关闭 " + closeable + " 个，文件夹窗口 " + folders + " 个）",
                deskWindows > 0 && closeable <= folders);

            log.AppendLine(failed == 0 ? "全部通过" : failed + " 项失败");
            File.WriteAllText(outFile, log.ToString(), new UTF8Encoding(true));
            return failed;
        }
    }
}
