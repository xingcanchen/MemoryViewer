using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MemoryViewer
{
    sealed class InvBoolVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return (v is bool && (bool)v) ? Visibility.Collapsed : Visibility.Visible; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }

    static class Theme
    {
        public static bool IsDark()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k != null ? k.GetValue("AppsUseLightTheme") : null;
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        static readonly string[] Dark =
        {
            "BgBrush", "#1C1C1C", "CardBrush", "#272727", "CardBorderBrush", "#353535", "ControlBrush", "#323232", "ControlHoverBrush", "#3C3C3C",
            "TextBrush", "#F3F3F3", "SubTextBrush", "#B9B9B9", "FaintBrush", "#8A8A8A", "AccentBrush", "#4CC2FF", "AccentTextBrush", "#00243D",
            "DangerBrush", "#E5484D", "DangerTextBrush", "#FF8A8A", "WarnBgBrush", "#3A3014", "WarnTextBrush", "#F2D27A", "RowHoverBrush", "#2E2E2E",
            "TrackBrush", "#383838", "SegProgBrush", "#4CC2FF", "SegKernelBrush", "#A78BFA", "SegCompBrush", "#F472B6", "SegOtherBrush", "#8E8E93",
            "SegAvailBrush", "#3A3A3A", "TagAppBg", "#123447", "TagAppFg", "#8FD3FF", "TagBgBg", "#353535", "TagBgFg", "#C4C4C4", "TagSysBg", "#2D2845",
            "TagSysFg", "#C9BBFF", "OverlayBrush", "#A0000000", "DividerBrush", "#323232", "InputBrush", "#202020", "ChildBgBrush", "#222222",
        };

        static readonly string[] Light =
        {
            "BgBrush", "#F3F3F3", "CardBrush", "#FFFFFF", "CardBorderBrush", "#E3E3E3", "ControlBrush", "#FBFBFB", "ControlHoverBrush", "#F0F0F0",
            "TextBrush", "#1B1B1B", "SubTextBrush", "#5C5C5C", "FaintBrush", "#8A8A8A", "AccentBrush", "#0F6CBD", "AccentTextBrush", "#FFFFFF",
            "DangerBrush", "#C42B1C", "DangerTextBrush", "#C42B1C", "WarnBgBrush", "#FFF4CE", "WarnTextBrush", "#6B4400", "RowHoverBrush", "#F7F7F7",
            "TrackBrush", "#E8E8E8", "SegProgBrush", "#0F6CBD", "SegKernelBrush", "#7C5CC4", "SegCompBrush", "#C239B3", "SegOtherBrush", "#8A8A8A",
            "SegAvailBrush", "#E3E3E3", "TagAppBg", "#E1EFFB", "TagAppFg", "#0F5A9E", "TagBgBg", "#EEEEEE", "TagBgFg", "#555555", "TagSysBg", "#EEE8FA",
            "TagSysFg", "#5B3FA6", "OverlayBrush", "#66000000", "DividerBrush", "#EDEDED", "InputBrush", "#FFFFFF", "ChildBgBrush", "#FAFAFA",
        };

        static readonly string[] LetterColors = { "#3B82F6", "#8B5CF6", "#EC4899", "#F59E0B", "#10B981", "#06B6D4", "#EF4444", "#6366F1", "#84CC16", "#F97316" };

        // B 版“内存地图”：偏蓝的深色，方块按类型上色
        static readonly string[] MapDark =
        {
            "BgBrush", "#12161C", "CardBrush", "#1A2029", "CardBorderBrush", "#263041", "ControlBrush", "#222A36", "ControlHoverBrush", "#2A3442",
            "RowHoverBrush", "#202835", "ChildBgBrush", "#161B23", "InputBrush", "#151A21", "DividerBrush", "#263041", "TrackBrush", "#263041",
            "AccentBrush", "#5AA9FF", "AccentTextBrush", "#06203A", "SegAvailBrush", "#263041",
            "TileAppBrush", "#2F6FD6", "TileBgBrush", "#4B5A70", "TileSysBrush", "#6B4FC8", "TileOtherBrush", "#36404F", "TileFreeBrush", "#1E2631", "TileTextBrush", "#FFFFFF", "TileFreeTextBrush", "#7D8AA0",
        };
        static readonly string[] MapLight =
        {
            "BgBrush", "#F2F5F9", "CardBrush", "#FFFFFF", "CardBorderBrush", "#DDE3EC", "ControlBrush", "#F7F9FC", "ControlHoverBrush", "#EDF1F7",
            "RowHoverBrush", "#F5F8FC", "ChildBgBrush", "#F8FAFD", "AccentBrush", "#1D63D8", "AccentTextBrush", "#FFFFFF",
            "TileAppBrush", "#3B7BE8", "TileBgBrush", "#7A889E", "TileSysBrush", "#7B61D9", "TileOtherBrush", "#A9B4C4", "TileFreeBrush", "#E6EBF2", "TileTextBrush", "#FFFFFF", "TileFreeTextBrush", "#6B778A",
        };
        // C 版“紧凑清单”：中性灰，青绿色强调
        static readonly string[] ListDark =
        {
            "BgBrush", "#171717", "CardBrush", "#1E1E1E", "CardBorderBrush", "#2C2C2C", "ControlBrush", "#262626", "ControlHoverBrush", "#2F2F2F",
            "RowHoverBrush", "#232323", "ChildBgBrush", "#1B1B1B", "InputBrush", "#1B1B1B", "DividerBrush", "#2A2A2A", "TrackBrush", "#2E2E2E",
            "AccentBrush", "#2DD4BF", "AccentTextBrush", "#032B26", "SegProgBrush", "#2DD4BF", "SegKernelBrush", "#A78BFA", "SegCompBrush", "#F59E0B", "SegOtherBrush", "#737373", "SegAvailBrush", "#2E2E2E",
            "TagAppBg", "#0E3B36", "TagAppFg", "#5EEAD4",
        };
        static readonly string[] ListLight =
        {
            "BgBrush", "#FFFFFF", "CardBrush", "#FAFAFA", "CardBorderBrush", "#E7E7E7", "ControlBrush", "#F5F5F5", "ControlHoverBrush", "#EDEDED",
            "RowHoverBrush", "#F6F6F6", "ChildBgBrush", "#FAFAFA", "DividerBrush", "#EEEEEE", "TrackBrush", "#ECECEC",
            "AccentBrush", "#0F766E", "AccentTextBrush", "#FFFFFF", "SegProgBrush", "#0F766E", "SegKernelBrush", "#7C5CC4", "SegCompBrush", "#D97706", "SegOtherBrush", "#9CA3AF", "SegAvailBrush", "#ECECEC",
            "TagAppBg", "#DDF4F1", "TagAppFg", "#0F766E",
        };

        static void Put(ResourceDictionary res, string[] src)
        {
            for (int i = 0; i + 1 < src.Length; i += 2)
            {
                var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(src[i + 1]));
                b.Freeze();
                res[src[i]] = b;
            }
        }

        public static void Apply(ResourceDictionary res, bool dark, string style = "A")
        {
            Put(res, dark ? Dark : Light);
            // 内存地图方块的颜色（A、C 版也备一份，以免缺少）
            var map = dark ? MapDark : MapLight;
            for (int i = 0; i + 1 < map.Length; i += 2)
                if (map[i].StartsWith("Tile")) Put(res, new[] { map[i], map[i + 1] });
            if (style == "B") Put(res, dark ? MapDark : MapLight);
            if (style == "C") Put(res, dark ? ListDark : ListLight);
        }

        public static Brush LetterBrush(string key)
        {
            int h = 0;
            foreach (char ch in key) h = h * 31 + ch;
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(LetterColors[(h & 0x7fffffff) % LetterColors.Length]));
            b.Freeze();
            return b;
        }
    }

    static class App
    {
        static readonly string LogPath = Path.Combine(Path.GetTempPath(), "MemoryViewer.log");

        public static void Log(Exception ex)
        {
            try { File.AppendAllText(LogPath, DateTime.Now.ToString("s") + " " + ex + Environment.NewLine); } catch { }
        }

        static string ReadResource(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
        }

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length > 1 && args[0] == "--selftest") { Environment.Exit(SelfTest.Run(args[1])); return; }
            if (args.Length > 1 && args[0] == "--dump")
            {
                // 测试用：把分组结果写到文本文件
                var snap = new Collector().Collect();
                var groups = Grouper.Build(snap, System.Diagnostics.Process.GetCurrentProcess().Id);
                var sb = new System.Text.StringBuilder();
                foreach (var g in System.Linq.Enumerable.OrderByDescending(groups, x => x.Private))
                {
                    sb.AppendLine(string.Format("== {0} | {1} | {2} | {3} | {4} | {5}", g.Name, Fmt.Size(g.Private), g.Cat, g.Safety, g.Key, g.Desc));
                    foreach (var p in g.Procs)
                        sb.AppendLine(string.Format("     {0,-28} {1,7} ppid {2,7} {3,10}  {4}", p.P.Exe, p.P.Pid, p.P.ParentPid, Fmt.Size(p.P.PrivateWS), p.Role));
                }
                File.WriteAllText(args[1], sb.ToString(), new System.Text.UTF8Encoding(true));
                return;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            bool dark = Array.IndexOf(args, "--light") >= 0 ? false : Array.IndexOf(args, "--dark") >= 0 ? true : Theme.IsDark();
            int si = Array.IndexOf(args, "--style");
            // 默认用“内存地图”这一版；A（卡片列表）、C（紧凑清单）可用 --style 切换
            string style = si >= 0 && si + 1 < args.Length ? args[si + 1].ToUpperInvariant() : "B";
            if (style != "A" && style != "B" && style != "C") style = "B";
            Theme.Apply(app.Resources, dark, style);
            app.Resources["BoolVis"] = new BooleanToVisibilityConverter();
            app.Resources["InvBoolVis"] = new InvBoolVis();
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log(e.Exception);
                e.Handled = true;
            };

            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(ReadResource("Styles.xaml")));
            var win = (Window)XamlReader.Parse(ReadResource("MainWindow." + style + ".xaml"));
            try
            {
                using (var ic = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location))
                {
                    var bs = Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    bs.Freeze();
                    win.Icon = bs;
                }
            }
            catch { }
            win.SourceInitialized += (s, e) => Native.SetDarkTitleBar(new WindowInteropHelper(win).Handle, dark);
            if (Array.IndexOf(args, "--noactivate") >= 0) win.ShowActivated = false; // 测试用：打开时不抢焦点
            var vm = new MainVM(win);
            win.DataContext = vm;
            if (args.Length > 0 && args[0] == "--screenshot")
            {
                // 测试用：打开几秒后自动截图并退出
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(args.Length > 2 ? double.Parse(args[2]) : 4) };
                t.Tick += (s, e) =>
                {
                    t.Stop();
                    try
                    {
                        var root = (FrameworkElement)win.Content;
                        var dpi = VisualTreeHelper.GetDpi(win);
                        var rtb = new RenderTargetBitmap((int)(root.ActualWidth * dpi.DpiScaleX), (int)(root.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                        var bg = new DrawingVisual();
                        using (var dc = bg.RenderOpen()) dc.DrawRectangle((Brush)app.Resources["BgBrush"], null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                        rtb.Render(bg);
                        rtb.Render(root);
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(rtb));
                        using (var f = File.Create(args.Length > 1 ? args[1] : "shot.png")) enc.Save(f);
                    }
                    catch (Exception ex) { Log(ex); }
                    win.Close();
                };
                t.Start();
            }
            app.Run(win);
        }
    }
}
