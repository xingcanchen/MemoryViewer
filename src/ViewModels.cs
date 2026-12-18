using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MemoryViewer
{
    class Bindable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            Raise(name);
            return true;
        }

        protected void Raise(string name)
        {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }
    }

    sealed class Relay : ICommand
    {
        readonly Action<object> run;
        public Relay(Action<object> run) { this.run = run; }
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object p) { return true; }
        public void Execute(object p) { run(p); }
    }

    static class Fmt
    {
        public static string Size(long bytes)
        {
            if (bytes < 0) bytes = 0;
            double gb = bytes / 1073741824.0;
            if (gb >= 10) return gb.ToString("0.0") + " GB";
            if (gb >= 1) return gb.ToString("0.00") + " GB";
            double mb = bytes / 1048576.0;
            return mb >= 100 ? mb.ToString("0") + " MB" : mb.ToString("0.0") + " MB";
        }

        public static string Pct(double v) { return Math.Round(v * 100).ToString("0") + "%"; }
    }

    sealed class ProcVM : Bindable
    {
        public string Key;
        public ProcData Data;
        string role, info, mem, tooltip;
        bool canKill, canOpen;

        public string Role { get { return role; } set { Set(ref role, value); } }
        public string Info { get { return info; } set { Set(ref info, value); } }
        public string Mem { get { return mem; } set { Set(ref mem, value); } }
        public string Tooltip { get { return tooltip; } set { Set(ref tooltip, value); } }
        public bool CanKill { get { return canKill; } set { Set(ref canKill, value); } }
        public bool CanOpen { get { return canOpen; } set { Set(ref canOpen, value); } }
        public ICommand KillCommand { get; set; }
        public ICommand OpenFolderCommand { get; set; }
        public ICommand CopyCommand { get; set; }

        static readonly System.Text.RegularExpressions.Regex SecretArg = new System.Text.RegularExpressions.Regex(
            @"((?:token|api[_-]?key|access[_-]?key|secret|password|passwd|pwd|auth\w*|bearer|credential|cookie|session[_-]?id)[\w-]*[""']?\s*(?:[=:]\s*|\s+)[""']?(?:(?:bearer|basic|token)\s+)?)[^\s""',;&]+",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex UrlPassword = new System.Text.RegularExpressions.Regex(
            @"(://[^:/@\s""']+:)[^@/\s""']+@", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>启动命令里看起来像密码、密钥的参数换成 ***，免得复制时带出去。</summary>
        internal static string Redact(string s) { return SecretArg.Replace(UrlPassword.Replace(s, "$1***@"), "$1***"); }

        public void Update(ProcData d)
        {
            Data = d;
            var p = d.P;
            Role = d.Role;
            Info = p.Exe + " · 进程号 " + p.Pid;
            long m = p.ExeKey == "memory compression" ? p.WorkingSet : p.PrivateWS;
            Mem = Fmt.Size(m);
            CanKill = !d.Critical;
            CanOpen = p.Path != null;
            var tip = new List<string>();
            tip.Add(p.Exe + "（进程号 " + p.Pid + "）");
            tip.Add("实际占用内存：" + Fmt.Size(m) + "　含共用部分：" + Fmt.Size(p.WorkingSet) + "　虚拟内存用量：" + Fmt.Size(p.Commit));
            if (p.FileDesc != null) tip.Add("文件说明：" + p.FileDesc + (p.Company != null ? "（" + p.Company + "）" : ""));
            if (p.Path != null) tip.Add("位置：" + p.Path);
            if (p.CommandLine != null) { string cl = Redact(p.CommandLine); tip.Add("启动命令：" + (cl.Length > 600 ? cl.Substring(0, 600) + "…" : cl)); }
            if (p.Services != null && p.Services.Count > 0)
                tip.Add("包含的服务：" + string.Join("、", p.Services.Select(x => x.Value + "（" + x.Key + "）")));
            Tooltip = string.Join("\n", tip);
        }
    }

    sealed class GroupVM : Bindable
    {
        public string Key;
        public GroupData Data;
        public long SortKey = -1;
        string name, desc, descTip, memText, pctText, countText, tag, letter, chevron = "\uE76C", closeLabel, statusText, lockText, lockTip;
        double barPx;
        bool expanded, canClose, isCritical;
        ImageSource icon;
        Brush tagBg, tagFg, letterBg;
        public readonly Dictionary<string, ProcVM> ChildMap = new Dictionary<string, ProcVM>();
        public ObservableCollection<ProcVM> Children { get; private set; }
        public ICommand CloseCommand { get; set; }
        public ICommand TrimCommand { get; set; }
        public Action<GroupVM> OnExpand;

        public GroupVM() { Children = new ObservableCollection<ProcVM>(); }

        public string Name { get { return name; } set { Set(ref name, value); } }
        public string Desc { get { return desc; } set { Set(ref desc, value); } }
        public string DescTip { get { return descTip; } set { Set(ref descTip, value); } }
        public string MemText { get { return memText; } set { Set(ref memText, value); } }
        public string PctText { get { return pctText; } set { Set(ref pctText, value); } }
        public string CountText { get { return countText; } set { Set(ref countText, value); } }
        public string Tag { get { return tag; } set { Set(ref tag, value); } }
        public string Letter { get { return letter; } set { Set(ref letter, value); } }
        public string Chevron { get { return chevron; } set { Set(ref chevron, value); } }
        public string CloseLabel { get { return closeLabel; } set { Set(ref closeLabel, value); } }
        public string StatusText { get { return statusText; } set { Set(ref statusText, value); } }
        public string LockText { get { return lockText; } set { Set(ref lockText, value); } }
        public string LockTip { get { return lockTip; } set { Set(ref lockTip, value); } }
        public double BarPx { get { return barPx; } set { Set(ref barPx, value); } }
        public bool CanClose { get { return canClose; } set { Set(ref canClose, value); } }
        public bool IsCritical { get { return isCritical; } set { Set(ref isCritical, value); } }
        public ImageSource Icon { get { return icon; } set { if (Set(ref icon, value)) { Raise("HasIcon"); Raise("NoIcon"); } } }
        public bool HasIcon { get { return icon != null; } }
        public bool NoIcon { get { return icon == null; } }
        public Brush TagBg { get { return tagBg; } set { Set(ref tagBg, value); } }
        public Brush TagFg { get { return tagFg; } set { Set(ref tagFg, value); } }
        public Brush LetterBg { get { return letterBg; } set { Set(ref letterBg, value); } }

        public bool IsExpanded
        {
            get { return expanded; }
            set
            {
                if (Set(ref expanded, value))
                {
                    Chevron = value ? "\uE70D" : "\uE76C";
                    if (value && OnExpand != null) OnExpand(this);
                }
            }
        }
    }

    sealed class DiagVM
    {
        public string Lead { get; set; }
        public string Text { get; set; }
        public string ActionText { get; set; }
        public bool HasAction { get; set; }
        public ICommand ActionCommand { get; set; }
        public Brush Dot { get; set; }
    }

    sealed class MainVM : Bindable
    {
        readonly Window window;
        readonly Collector collector = new Collector();
        readonly int selfPid = Process.GetCurrentProcess().Id;
        readonly DispatcherTimer timer;
        readonly Dictionary<string, GroupVM> master = new Dictionary<string, GroupVM>();
        readonly ConcurrentDictionary<string, ImageSource> icons = new ConcurrentDictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        Snapshot lastSnap;
        bool busy;
        TaskCompletionSource<bool> dialogTcs;

        public ObservableCollection<GroupVM> Groups { get; private set; }
        public ObservableCollection<DiagVM> Diagnosis { get; private set; }
        public ObservableCollection<TileVM> Tiles { get; private set; }
        string topText = "";
        public string TopText { get { return topText; } set { Set(ref topText, value); } }
        public ICommand RefreshCommand { get; private set; }
        public ICommand TrimAllCommand { get; private set; }
        public ICommand ElevateCommand { get; private set; }
        public ICommand DialogPrimaryCommand { get; private set; }
        public ICommand DialogSecondaryCommand { get; private set; }
        public ICommand ClearSearchCommand { get; private set; }
        public bool IsAdmin { get; private set; }
        public bool NotAdmin { get { return !IsAdmin; } }

        string usedText = "…", totalText = "", usedPct = "", progText, kernelText, compText, otherText, availText, commitText, commitWarnText,
            headline = "正在读取…", countText, refreshText = "", status = "点一行可以展开，看到每个进程具体在做什么；鼠标停在进程上能看到它的位置和启动命令。", search = "", filterAppsText = "打开的软件", filterBgText = "后台程序", filterSysText = "Windows 系统", filterAllText = "全部";
        GridLength segProg = new GridLength(0, GridUnitType.Star), segKernel = new GridLength(0, GridUnitType.Star), segComp = new GridLength(0, GridUnitType.Star),
            segOther = new GridLength(0, GridUnitType.Star), segAvail = new GridLength(1, GridUnitType.Star);
        bool commitWarn, autoRefresh = true, fAll = true, fApps, fBg, fSys, dialogVisible, dialogShowSecondary = true, dialogDanger = true;
        string dialogTitle, dialogText, dialogPrimary, dialogSecondary;

        public string UsedText { get { return usedText; } set { Set(ref usedText, value); } }
        public string TotalText { get { return totalText; } set { Set(ref totalText, value); } }
        public string UsedPct { get { return usedPct; } set { Set(ref usedPct, value); } }
        public string ProgText { get { return progText; } set { Set(ref progText, value); } }
        public string KernelText { get { return kernelText; } set { Set(ref kernelText, value); } }
        public string CompText { get { return compText; } set { Set(ref compText, value); } }
        public string OtherText { get { return otherText; } set { Set(ref otherText, value); } }
        public string AvailText { get { return availText; } set { Set(ref availText, value); } }
        public string CommitText { get { return commitText; } set { Set(ref commitText, value); } }
        public string CommitWarnText { get { return commitWarnText; } set { Set(ref commitWarnText, value); } }
        public bool CommitWarn { get { return commitWarn; } set { Set(ref commitWarn, value); } }
        public string Headline { get { return headline; } set { Set(ref headline, value); } }
        public string CountText { get { return countText; } set { Set(ref countText, value); } }
        public string Status { get { return status; } set { Set(ref status, value); } }
        public string RefreshText { get { return refreshText; } set { Set(ref refreshText, value); } }
        public GridLength SegProg { get { return segProg; } set { Set(ref segProg, value); } }
        public GridLength SegKernel { get { return segKernel; } set { Set(ref segKernel, value); } }
        public GridLength SegComp { get { return segComp; } set { Set(ref segComp, value); } }
        public GridLength SegOther { get { return segOther; } set { Set(ref segOther, value); } }
        public GridLength SegAvail { get { return segAvail; } set { Set(ref segAvail, value); } }
        public string FilterAllText { get { return filterAllText; } set { Set(ref filterAllText, value); } }
        public string FilterAppsText { get { return filterAppsText; } set { Set(ref filterAppsText, value); } }
        public string FilterBgText { get { return filterBgText; } set { Set(ref filterBgText, value); } }
        public string FilterSysText { get { return filterSysText; } set { Set(ref filterSysText, value); } }

        public bool AutoRefresh { get { return autoRefresh; } set { Set(ref autoRefresh, value); } }
        public bool FilterAll { get { return fAll; } set { if (Set(ref fAll, value) && value) ApplyView(); } }
        public bool FilterApps { get { return fApps; } set { if (Set(ref fApps, value) && value) ApplyView(); } }
        public bool FilterBg { get { return fBg; } set { if (Set(ref fBg, value) && value) ApplyView(); } }
        public bool FilterSys { get { return fSys; } set { if (Set(ref fSys, value) && value) ApplyView(); } }
        public string SearchText
        {
            get { return search; }
            set { if (Set(ref search, value ?? "")) { Raise("SearchEmpty"); ApplyView(); } }
        }
        public bool SearchEmpty { get { return string.IsNullOrEmpty(search); } }

        public bool DialogVisible { get { return dialogVisible; } set { Set(ref dialogVisible, value); } }
        public bool DialogShowSecondary { get { return dialogShowSecondary; } set { Set(ref dialogShowSecondary, value); } }
        public bool DialogDanger { get { return dialogDanger; } set { Set(ref dialogDanger, value); } }
        public string DialogTitle { get { return dialogTitle; } set { Set(ref dialogTitle, value); } }
        public string DialogText { get { return dialogText; } set { Set(ref dialogText, value); } }
        public string DialogPrimary { get { return dialogPrimary; } set { Set(ref dialogPrimary, value); } }
        public string DialogSecondary { get { return dialogSecondary; } set { Set(ref dialogSecondary, value); } }

        public MainVM(Window w)
        {
            window = w;
            Groups = new ObservableCollection<GroupVM>();
            Diagnosis = new ObservableCollection<DiagVM>();
            Tiles = new ObservableCollection<TileVM>();
            IsAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            RefreshCommand = new Relay(_ => Refresh());
            TrimAllCommand = new Relay(_ => TrimAll());
            ElevateCommand = new Relay(_ => Elevate());
            ClearSearchCommand = new Relay(_ => SearchText = "");
            DialogPrimaryCommand = new Relay(_ => CloseDialog(true));
            DialogSecondaryCommand = new Relay(_ => CloseDialog(false));
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (s, e) => { if (AutoRefresh && !DialogVisible) Refresh(); };
            timer.Start();
            w.Loaded += (s, e) => Refresh();
        }

        // ───────────── 刷新 ─────────────

        public async void Refresh()
        {
            if (busy) return;
            busy = true;
            try
            {
                var result = await Task.Run(() =>
                {
                    var snap = collector.Collect();
                    var groups = Grouper.Build(snap, selfPid);
                    foreach (var g in groups) if (g.IconPath != null) LoadIcon(g.IconPath);
                    return Tuple.Create(snap, groups);
                });
                if (!window.Dispatcher.CheckAccess()) { window.Dispatcher.Invoke(() => Apply(result.Item1, result.Item2)); } else Apply(result.Item1, result.Item2);
                RefreshText = result.Item1.Time.ToString("HH:mm:ss") + " 更新";
            }
            catch (Exception ex)
            {
                Status = "刷新出错：" + ex.Message;
                App.Log(ex);
            }
            finally { busy = false; }
        }

        void LoadIcon(string path)
        {
            if (icons.ContainsKey(path)) return;
            icons[path] = IconLoader.Load(path);
        }

        void Apply(Snapshot s, List<GroupData> groups)
        {
            lastSnap = s;
            long total = Math.Max(1, s.TotalPhys);
            long used = s.TotalPhys - s.AvailPhys;
            var memcomp = groups.FirstOrDefault(g => g.Key == "k:memcomp");
            long comp = memcomp != null ? memcomp.Private : 0;
            long prog = groups.Where(g => g.Key != "k:memcomp").Sum(g => g.Private);
            long kernel = s.KernelNonpaged;
            if (prog + comp + kernel > used) prog = Math.Max(0, used - comp - kernel);
            long other = Math.Max(0, used - prog - comp - kernel);

            UsedText = Fmt.Size(used);
            TotalText = "/ " + Fmt.Size(s.TotalPhys);
            UsedPct = "已用 " + Fmt.Pct((double)used / total);
            ProgText = Fmt.Size(prog);
            KernelText = Fmt.Size(kernel);
            CompText = Fmt.Size(comp);
            OtherText = Fmt.Size(other);
            AvailText = Fmt.Size(s.AvailPhys);
            SegProg = new GridLength(prog, GridUnitType.Star);
            SegKernel = new GridLength(kernel, GridUnitType.Star);
            SegComp = new GridLength(comp, GridUnitType.Star);
            SegOther = new GridLength(other, GridUnitType.Star);
            SegAvail = new GridLength(Math.Max(0, s.AvailPhys), GridUnitType.Star);

            double commitRatio = s.CommitLimit > 0 ? (double)s.CommitTotal / s.CommitLimit : 0;
            CommitText = "虚拟内存用量 " + Fmt.Size(s.CommitTotal) + " / " + Fmt.Size(s.CommitLimit) + "（" + Fmt.Pct(commitRatio) + "）";
            CommitWarn = commitRatio >= 0.85;
            CommitWarnText = "虚拟内存快用完了（" + Fmt.Pct(commitRatio) + "）：再打开大软件或加载 AI 模型，可能会提示“内存不足”或直接崩溃。关掉不用的大程序，或者把虚拟内存调大。";

            int procCount = s.Procs.Count;
            CountText = groups.Count + " 个程序 · " + procCount + " 个进程";
            FilterAllText = "全部 " + groups.Count;
            FilterAppsText = "打开的软件 " + groups.Count(g => g.Cat == Cat.App);
            FilterBgText = "后台程序 " + groups.Count(g => g.Cat == Cat.Background);
            FilterSysText = "Windows 系统 " + groups.Count(g => g.Cat == Cat.System);

            long maxPriv = Math.Max(1, groups.Max(g => g.Private));
            var seen = new HashSet<string>();
            foreach (var g in groups)
            {
                seen.Add(g.Key);
                GroupVM vm;
                if (!master.TryGetValue(g.Key, out vm))
                {
                    vm = new GroupVM { Key = g.Key };
                    var captured = vm;
                    vm.CloseCommand = new Relay(_ => CloseGroup(captured));
                    vm.TrimCommand = new Relay(_ => TrimGroup(captured));
                    vm.OnExpand = x => SyncChildren(x);
                    master[g.Key] = vm;
                }
                UpdateGroup(vm, g, total, maxPriv);
            }
            foreach (var k in master.Keys.Where(k => !seen.Contains(k)).ToList()) master.Remove(k);
            ApplyView();
            BuildDiagnosis(s, groups, used, comp);
            BuildTiles(s, groups, total, comp, kernel, other);
        }

        void UpdateGroup(GroupVM vm, GroupData g, long total, long maxPriv)
        {
            vm.Data = g;
            vm.Name = g.Name;
            vm.Desc = g.Desc;
            vm.DescTip = g.Desc + (g.Main != null && g.Main.Path != null ? "\n位置：" + g.Main.Path : "");
            vm.MemText = Fmt.Size(g.Private);
            vm.PctText = "占总内存 " + ((double)g.Private / total * 100).ToString(g.Private * 100.0 / total >= 1 ? "0" : "0.0") + "%";
            vm.CountText = g.Procs.Count + " 个进程";
            vm.BarPx = Math.Max(2, 150.0 * g.Private / maxPriv);
            vm.CanClose = g.Safety != Safety.Critical && g.Cat != Cat.System;
            vm.IsCritical = !vm.CanClose;
            vm.LockText = g.Safety == Safety.Critical ? "系统必需" : "只能单个结束";
            vm.LockTip = g.Safety == Safety.Critical ? g.Note : "这是一组系统组件，不能整组关闭。展开后可以单独结束其中某个进程。";
            vm.CloseLabel = g.HasWindow ? "关闭" : "强制结束";
            string tagKey = g.Cat == Cat.App ? "App" : g.Cat == Cat.Background ? "Bg" : "Sys";
            vm.Tag = g.Cat == Cat.App ? "打开的软件" : g.Cat == Cat.Background ? "后台" : "系统";
            vm.TagBg = (Brush)Application.Current.Resources["Tag" + tagKey + "Bg"];
            vm.TagFg = (Brush)Application.Current.Resources["Tag" + tagKey + "Fg"];
            ImageSource ic = null;
            if (g.IconPath != null) icons.TryGetValue(g.IconPath, out ic);
            vm.Icon = ic;
            vm.Letter = string.IsNullOrEmpty(g.Name) ? "?" : g.Name.Substring(0, 1).ToUpperInvariant();
            if (vm.LetterBg == null) vm.LetterBg = Theme.LetterBrush(g.Key);
            long diff = Math.Abs(g.Private - vm.SortKey);
            if (vm.SortKey < 0 || diff > Math.Max(32L << 20, vm.SortKey / 20)) vm.SortKey = g.Private;
            if (vm.IsExpanded) SyncChildren(vm);
        }

        void SyncChildren(GroupVM vm)
        {
            if (vm.Data == null) return;
            var desired = new List<ProcVM>();
            var seen = new HashSet<string>();
            foreach (var d in vm.Data.Procs)
            {
                string key = d.P.Pid + ":" + d.P.CreateTime;
                seen.Add(key);
                ProcVM pvm;
                if (!vm.ChildMap.TryGetValue(key, out pvm))
                {
                    pvm = new ProcVM { Key = key };
                    var cap = pvm;
                    var gcap = vm;
                    pvm.KillCommand = new Relay(_ => KillOne(gcap, cap));
                    pvm.OpenFolderCommand = new Relay(_ => OpenFolder(cap));
                    pvm.CopyCommand = new Relay(_ => CopyInfo(cap));
                    vm.ChildMap[key] = pvm;
                }
                pvm.Update(d);
                desired.Add(pvm);
            }
            foreach (var k in vm.ChildMap.Keys.Where(k => !seen.Contains(k)).ToList()) vm.ChildMap.Remove(k);
            SyncList(vm.Children, desired);
        }

        void ApplyView()
        {
            string q = (search ?? "").Trim();
            IEnumerable<GroupVM> list = master.Values;
            if (fApps) list = list.Where(g => g.Data.Cat == Cat.App);
            else if (fBg) list = list.Where(g => g.Data.Cat == Cat.Background);
            else if (fSys) list = list.Where(g => g.Data.Cat == Cat.System);
            if (q.Length > 0) list = list.Where(g => Matches(g.Data, q));
            var desired = list.OrderByDescending(g => g.SortKey).ThenBy(g => g.Name, StringComparer.CurrentCulture).ToList();
            SyncList(Groups, desired);
        }

        static bool Matches(GroupData g, string q)
        {
            var c = StringComparison.OrdinalIgnoreCase;
            if ((g.Name ?? "").IndexOf(q, c) >= 0 || (g.Desc ?? "").IndexOf(q, c) >= 0) return true;
            foreach (var p in g.Procs)
            {
                if (p.P.Exe.IndexOf(q, c) >= 0 || p.P.Pid.ToString() == q || (p.Role ?? "").IndexOf(q, c) >= 0) return true;
                if (p.P.CommandLine != null && q.Length >= 3 && p.P.CommandLine.IndexOf(q, c) >= 0) return true;
            }
            return false;
        }

        static void SyncList<T>(ObservableCollection<T> target, IList<T> desired) where T : class
        {
            var set = new HashSet<T>(desired);
            for (int i = target.Count - 1; i >= 0; i--) if (!set.Contains(target[i])) target.RemoveAt(i);
            for (int i = 0; i < desired.Count; i++)
            {
                if (i < target.Count && ReferenceEquals(target[i], desired[i])) continue;
                int idx = target.IndexOf(desired[i]);
                if (idx >= 0) target.Move(idx, i); else target.Insert(i, desired[i]);
            }
        }

        /// <summary>内存地图：占得多的软件各一块，其余合成“其他程序”，再加上系统、共用文件和可用。</summary>
        void BuildTiles(Snapshot s, List<GroupData> groups, long total, long comp, long kernel, long other)
        {
            var res = Application.Current.Resources;
            Func<string, Brush> b = k => (Brush)res[k];
            var list = new List<TileVM>();
            var progs = groups.Where(g => g.Key != "k:memcomp").OrderByDescending(g => g.Private).ToList();
            var top = progs.Take(12).Where(g => g.Private >= total / 200).ToList();
            foreach (var g in top)
            {
                GroupVM vm;
                master.TryGetValue(g.Key, out vm);
                var cap = vm;
                list.Add(new TileVM
                {
                    Name = g.Name, MemText = Fmt.Size(g.Private), Weight = g.Private,
                    Fill = b(g.Cat == Cat.App ? "TileAppBrush" : g.Cat == Cat.Background ? "TileBgBrush" : "TileSysBrush"), Fg = b("TileTextBrush"),
                    Tooltip = g.Name + "：" + Fmt.Size(g.Private) + "（" + g.Procs.Count + " 个进程）\n" + g.Desc + "\n点一下在下面的列表里找到它",
                    Clickable = cap != null, Command = new Relay(_ => { if (cap != null) FocusGroup(cap); }),
                });
            }
            var rest = progs.Skip(top.Count).ToList();
            long restSum = rest.Sum(g => g.Private);
            if (restSum > 0)
                list.Add(new TileVM { Name = "其他 " + rest.Count + " 个程序", MemText = Fmt.Size(restSum), Weight = restSum, Fill = b("TileOtherBrush"), Fg = b("TileTextBrush"), Tooltip = "其余程序加起来占的内存" });
            if (comp > 0) list.Add(new TileVM { Name = "压缩内存", MemText = Fmt.Size(comp), Weight = comp, Fill = b("TileSysBrush"), Fg = b("TileTextBrush"), Tooltip = "内存紧张时，系统把暂时不用的数据压缩后放在这里" });
            if (kernel > 0) list.Add(new TileVM { Name = "系统和驱动", MemText = Fmt.Size(kernel), Weight = kernel, Fill = b("TileSysBrush"), Fg = b("TileTextBrush"), Tooltip = "Windows 系统本身和硬件驱动占的内存" });
            if (other > 0) list.Add(new TileVM { Name = "共用文件和临时数据", MemText = Fmt.Size(other), Weight = other, Fill = b("TileOtherBrush"), Fg = b("TileTextBrush"), Tooltip = "多个程序共用的文件（程序本身、打开的大文件、AI 模型等），以及系统临时存着的数据" });

            bool same = Tiles.Count == list.Count;
            for (int i = 0; same && i < list.Count; i++)
            {
                var a = Tiles[i]; var c = list[i];
                same = a.Name == c.Name && ReferenceEquals(a.Fill, c.Fill) && Math.Abs(a.Weight - c.Weight) <= Math.Max(16L << 20, a.Weight * 0.03);
            }
            if (!same)
            {
                Tiles.Clear();
                foreach (var t in list) Tiles.Add(t);
            }
            TopText = progs.Count > 0 ? progs[0].Name + " · " + Fmt.Size(progs[0].Private) : "";
        }

        void FocusGroup(GroupVM vm)
        {
            FilterAll = true;
            SearchText = vm.Name;
            vm.IsExpanded = true;
        }

        void BuildDiagnosis(Snapshot s, List<GroupData> groups, long used, long comp)
        {
            var items = new List<DiagVM>();
            double usedRatio = (double)used / Math.Max(1, s.TotalPhys);
            var top = groups.Where(g => g.Key != "k:memcomp" && g.Key != "k:self")
                .OrderByDescending(g => g.Private).Take(3)
                .Where(g => g.Private >= Math.Max(300L << 20, (long)(used * 0.03))).ToList();

            if (top.Count > 0 && top[0].Private >= used * 0.3)
                Headline = "内存主要被「" + top[0].Name + "」用掉了：" + Fmt.Size(top[0].Private) + "，占已用内存的 " + Fmt.Pct((double)top[0].Private / Math.Max(1, used)) + "。";
            else if (usedRatio < 0.6)
                Headline = "内存还比较充足（用了 " + Fmt.Pct(usedRatio) + "），占得最多的是下面几个。";
            else
                Headline = "没有哪一个程序特别突出，占得最多的是下面几个。";

            var dotBrush = (Brush)Application.Current.Resources["SegProgBrush"];
            foreach (var g in top)
            {
                var vm = master[g.Key];
                items.Add(new DiagVM
                {
                    Lead = g.Name,
                    Text = "　" + Fmt.Size(g.Private) + "（" + g.Procs.Count + " 个进程）。" + (g.Tip ?? ""),
                    HasAction = g.Safety != Safety.Critical && g.Cat != Cat.System,
                    ActionText = g.HasWindow ? "关闭它" : "强制结束",
                    ActionCommand = new Relay(_ => CloseGroup(vm)),
                    Dot = dotBrush,
                });
            }
            if (comp >= 1536L << 20)
                items.Add(new DiagVM { Lead = "内存压缩", Text = "　" + Fmt.Size(comp) + "。系统正在压缩暂时不用的数据来腾地方，说明内存偏紧。关掉大程序后会自动变小。", Dot = (Brush)Application.Current.Resources["SegCompBrush"] });
            if (s.KernelNonpaged >= 2L << 30)
                items.Add(new DiagVM { Lead = "系统驱动", Text = "　占了 " + Fmt.Size(s.KernelNonpaged) + "，明显偏高，可能是某个驱动一直占着内存不放。重启电脑能恢复；如果经常这样，多半是网卡、杀毒软件或外接设备的驱动有问题。", Dot = (Brush)Application.Current.Resources["SegKernelBrush"] });

            Diagnosis.Clear();
            foreach (var d in items) Diagnosis.Add(d);
        }

        // ───────────── 操作 ─────────────

        Task<bool> Ask(string title, string text, string primary, string secondary, bool danger = true)
        {
            DialogDanger = danger;
            if (dialogTcs != null) dialogTcs.TrySetResult(false);
            dialogTcs = new TaskCompletionSource<bool>();
            DialogTitle = title;
            DialogText = text;
            DialogPrimary = primary;
            DialogSecondary = secondary;
            DialogShowSecondary = secondary != null;
            DialogVisible = true;
            return dialogTcs.Task;
        }

        void CloseDialog(bool result)
        {
            DialogVisible = false;
            var t = dialogTcs;
            dialogTcs = null;
            if (t != null) t.TrySetResult(result);
        }

        static readonly int SelfSession = Process.GetCurrentProcess().SessionId;

        /// <summary>自检用：一个属于指定登录会话的普通进程，会不会被算进整组关闭的对象。</summary>
        internal static int TargetsForTest(int session)
        {
            var pd = new ProcData { P = new ProcInfo { Pid = 999999, SessionId = session, Exe = "x.exe", ExeKey = "x" } };
            return TargetsOf(new[] { pd }, -1).Count;
        }
        /// <summary>整组关闭的对象：不含本工具、系统必需的进程，也不含其他登录用户的进程。</summary>
        static List<Target> TargetsOf(IEnumerable<ProcData> procs, int selfPid)
        {
            return procs.Where(x => x.P.Pid != selfPid && !x.Critical && (x.P.SessionId == SelfSession || x.P.SessionId == 0))
                .Select(x => new Target { Pid = x.P.Pid, ParentPid = x.P.ParentPid, CreateTime = x.P.CreateTime }).ToList();
        }

        static string ExeList(IEnumerable<ProcData> procs)
        {
            var names = procs.Select(x => x.P.Exe).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return string.Join("、", names.Take(6)) + (names.Count > 6 ? " 等 " + names.Count + " 种" : "");
        }

        async void CloseGroup(GroupVM vm)
        {
            var g = vm.Data;
            if (g == null || g.Safety == Safety.Critical || g.Cat == Cat.System) return;
            var all = TargetsOf(g.Procs, selfPid);
            if (all.Count == 0) return;
            // 只对确认还是原来那个进程的发出操作（进程号可能已被别的程序重新使用）
            var targets = await Task.Run(() => all.Where(Actions.IsAlive).ToList());
            if (targets.Count == 0) { Status = "「" + g.Name + "」已经退出了。"; Refresh(); return; }
            var pids = new HashSet<int>(targets.Select(t => t.Pid));
            // 包括在别的虚拟桌面上的窗口：有窗口就先正常关闭，让软件有机会提示保存
            int windows = await Task.Run(() => Native.CountCloseableWindows(pids));
            bool hasWin = windows > 0;
            string text = hasWin
                ? "会像点窗口右上角的 × 一样正常关闭；有没保存的内容时，软件会提示你保存。"
                : "它没有窗口，会直接强制结束它的 " + targets.Count + " 个进程，没保存的内容会丢失。";
            text += "\n\n涉及的程序：" + ExeList(g.Procs.Where(x => pids.Contains(x.P.Pid)));
            if (g.Private >= (50L << 20)) text += "\n预计能腾出约 " + Fmt.Size(g.Private) + "。";
            if (g.Note != null) text += "\n\n" + g.Note;
            if (!await Ask((hasWin ? "关闭" : "强制结束") + "「" + g.Name + "」？", text, hasWin ? "关闭" : "强制结束", "取消")) return;
            // 确认框停留期间进程可能已经退出、进程号被别的程序用了：动手前再核对一次
            targets = await Task.Run(() => targets.Where(Actions.IsAlive).ToList());
            if (targets.Count == 0) { Status = "「" + g.Name + "」已经退出了。"; Refresh(); return; }
            pids = new HashSet<int>(targets.Select(t => t.Pid));

            long before = Actions.AvailablePhys();
            string name = g.Name;
            if (hasWin)
            {
                Status = "正在关闭「" + name + "」…";
                await Task.Run(() => Native.PostCloseToWindows(pids));
                List<Target> remaining = targets;
                for (int i = 0; i < 16; i++)
                {
                    await Task.Delay(500);
                    remaining = await Task.Run(() => targets.Where(Actions.IsAlive).ToList());
                    if (remaining.Count == 0) break;
                }
                if (remaining.Count > 0)
                {
                    bool force = await Ask("「" + name + "」还没有完全退出",
                        "还有 " + remaining.Count + " 个进程在运行。很多软件点 × 只是缩到了任务栏右下角，并没有退出；也可能正在等你确认要不要保存。\n\n要强制结束吗？没保存的内容会丢失。",
                        "强制结束", "先不用");
                    if (!force) { Status = "已经请「" + name + "」关闭，它还在运行。"; Refresh(); return; }
                    if (!await KillTargets(remaining, name)) { Refresh(); return; }
                }
            }
            else
            {
                if (!await KillTargets(targets, name)) { Refresh(); return; }
            }
            await Task.Delay(800);
            long delta = Actions.AvailablePhys() - before;
            Status = "已关闭「" + name + "」" + (delta > (16L << 20) ? "，可用内存多了 " + Fmt.Size(delta) + "。" : "。");
            Refresh();
        }

        /// <summary>返回 false 表示有进程没能结束（权限不够或核对不了）。</summary>
        async Task<bool> KillTargets(List<Target> targets, string name)
        {
            Status = "正在结束「" + name + "」…";
            var r = await Task.Run(() => Actions.KillMany(targets, selfPid));
            if (r[KillResult.Denied] > 0)
            {
                if (!IsAdmin)
                {
                    if (await Ask("需要管理员权限", "「" + name + "」有 " + r[KillResult.Denied] + " 个进程需要管理员权限才能结束。以管理员身份重新打开本工具后再试一次（Windows 会弹出确认框）。", "以管理员身份重新打开", "知道了", false))
                        Elevate();
                }
                else
                {
                    await Ask("有进程结束不了", "「" + name + "」有 " + r[KillResult.Denied] + " 个进程受系统保护，结束不了。", "知道了", null, false);
                }
                Status = "「" + name + "」有 " + r[KillResult.Denied] + " 个进程没能结束。";
                return false;
            }
            if (r[KillResult.Failed] > 0)
            {
                Status = "「" + name + "」有 " + r[KillResult.Failed] + " 个进程没能结束。";
                return false;
            }
            return true;
        }

        async void KillOne(GroupVM g, ProcVM p)
        {
            var d = p.Data;
            if (d == null || d.Critical) return;
            string text = d.Role + "\n属于「" + g.Name + "」。\n\n结束后这部分功能会停止，没保存的内容会丢失。";
            if (g.Data != null && g.Data.Note != null) text += "\n\n" + g.Data.Note;
            if (!await Ask("结束 " + d.P.Exe + "（进程号 " + d.P.Pid + "）？", text, "结束", "取消")) return;
            var t = new List<Target> { new Target { Pid = d.P.Pid, ParentPid = d.P.ParentPid, CreateTime = d.P.CreateTime } };
            long before = Actions.AvailablePhys();
            if (await KillTargets(t, d.P.Exe))
            {
                await Task.Delay(500);
                long delta = Actions.AvailablePhys() - before;
                Status = "已结束 " + d.P.Exe + "（进程号 " + d.P.Pid + "）" + (delta > (16L << 20) ? "，可用内存多了 " + Fmt.Size(delta) + "。" : "。");
            }
            Refresh();
        }

        /// <summary>暂时释放这些进程的内存，返回（成功个数，让出的内存字节数）。</summary>
        static Tuple<int, long> TrimTargets(List<Target> targets)
        {
            var before = Collector.QuickPrivate();
            int ok = targets.Count(Actions.Trim);
            System.Threading.Thread.Sleep(300);
            var after = Collector.QuickPrivate();
            long freed = 0;
            foreach (var t in targets)
            {
                string k = t.Pid + ":" + t.CreateTime;
                long b, a;
                if (before.TryGetValue(k, out b) && after.TryGetValue(k, out a)) freed += b - a;
            }
            return Tuple.Create(ok, Math.Max(0, freed));
        }

        const string TrimExplain = "程序暂时不用的内存会先让出来（需要时写到硬盘上），数字会马上下降。但程序再用到时要重新读回来，可能会卡一下，占用也会慢慢回来。想真正腾出内存，还是得关掉不用的软件。";

        async void TrimGroup(GroupVM vm)
        {
            var g = vm.Data;
            if (g == null) return;
            if (g.Private >= (2L << 30) &&
                !await Ask("暂时释放「" + g.Name + "」的内存？", "它现在占了 " + Fmt.Size(g.Private) + "。" + TrimExplain, "暂时释放", "取消", false)) return;
            var targets = g.Procs.Where(x => x.P.Pid > 4 && x.P.ExeKey != "memory compression")
                .Select(x => new Target { Pid = x.P.Pid, ParentPid = x.P.ParentPid, CreateTime = x.P.CreateTime }).ToList();
            Status = "正在暂时释放「" + g.Name + "」的内存…";
            var r = await Task.Run(() => TrimTargets(targets));
            if (r.Item1 == 0)
                Status = "「" + g.Name + "」的内存释放不了" + (IsAdmin ? "（受系统保护）。" : "，可能需要以管理员身份打开本工具。");
            else
                Status = "「" + g.Name + "」暂时让出了 " + Fmt.Size(r.Item2) + " 不用的内存。再用到时会慢慢占回一部分；想真正腾出来，要关掉它。";
            Refresh();
        }

        async void TrimAll()
        {
            if (lastSnap == null) return;
            if (!await Ask("暂时释放所有程序的内存？", TrimExplain, "暂时释放", "取消", false)) return;
            var targets = lastSnap.Procs.Where(p => p.Pid > 4 && p.ExeKey != "memory compression" && p.ExeKey != "secure system" && p.ExeKey != "registry")
                .Select(p => new Target { Pid = p.Pid, ParentPid = p.ParentPid, CreateTime = p.CreateTime }).ToList();
            Status = "正在暂时释放所有程序的内存…";
            var r = await Task.Run(() => TrimTargets(targets));
            Status = "已完成：" + r.Item1 + " 个程序一共暂时让出了 " + Fmt.Size(r.Item2) + " 不用的内存。再用到时会慢慢占回去。";
            Refresh();
        }
        void OpenFolder(ProcVM p)
        {
            var path = p.Data != null ? p.Data.P.Path : null;
            if (path == null) return;
            try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch (Exception ex) { Status = "打不开文件夹：" + ex.Message; }
        }

        void CopyInfo(ProcVM p)
        {
            try { Clipboard.SetText(p.Tooltip ?? ""); Status = "已复制 " + p.Info + " 的信息。"; } catch { }
        }

        void Elevate()
        {
            try
            {
                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName) { UseShellExecute = true, Verb = "runas" };
                Process.Start(psi);
                Application.Current.Shutdown();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                Status = "已取消以管理员身份打开。";
            }
        }
    }

    static class IconLoader
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint count, uint flags);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);

        public static ImageSource Load(string path)
        {
            try
            {
                var handles = new IntPtr[1];
                var ids = new uint[1];
                uint n = PrivateExtractIcons(path, 0, 48, 48, handles, ids, 1, 0);
                if (n == 0 || n == 0xFFFFFFFF || handles[0] == IntPtr.Zero)
                {
                    using (var ic = System.Drawing.Icon.ExtractAssociatedIcon(path))
                    {
                        if (ic == null) return null;
                        var b = Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        b.Freeze();
                        return b;
                    }
                }
                try
                {
                    var bs = Imaging.CreateBitmapSourceFromHIcon(handles[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    bs.Freeze();
                    return bs;
                }
                finally { DestroyIcon(handles[0]); }
            }
            catch { return null; }
        }
    }
}
