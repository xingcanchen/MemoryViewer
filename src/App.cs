using System;
using System.Globalization;
using System.IO;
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

        public static void Apply(ResourceDictionary res, bool dark)
        {
            var src = dark ? Dark : Light;
            for (int i = 0; i + 1 < src.Length; i += 2)
            {
                var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(src[i + 1]));
                b.Freeze();
                res[src[i]] = b;
            }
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
            Theme.Apply(app.Resources, dark);
            app.Resources["BoolVis"] = new BooleanToVisibilityConverter();
            app.Resources["InvBoolVis"] = new InvBoolVis();
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log(e.Exception);
                e.Handled = true;
            };

            Window win;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"))
            using (var reader = new StreamReader(stream))
            {
                win = (Window)XamlReader.Parse(reader.ReadToEnd());
            }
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
