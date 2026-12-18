using System;
using System.Collections.Generic;

namespace MemoryViewer
{
    enum Cat { App, Background, System }
    enum Safety { Normal, Caution, Critical }
    enum Kind { Normal, Host, Terminal, Shell, Helper, WebView }

    sealed class GroupInfo
    {
        public string Id, Name, Desc, Tip, Note;
        public Cat? Cat;       // 为空表示按有没有窗口来判断
        public Safety Safety;
    }

    /// <summary>常见进程的中文说明。找不到的进程再退回到文件自带的描述。</summary>
    static class Knowledge
    {
        public static readonly Dictionary<string, GroupInfo> Groups = new Dictionary<string, GroupInfo>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, string> ExeGroup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, string> ExeRole = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, Kind> Kinds = new Dictionary<string, Kind>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, string> Friendly = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, string> Services = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static readonly HashSet<string> CriticalExe = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public const string TipSystem = "系统必需的部分，一般不用管。";
        public const string TipBackground = "后台程序。用不到的话可以关掉，或者在它的设置里关掉开机自动启动。";
        public const string TipApp = "不用的时候可以关掉。";
        public const string TipBrowser = "每个打开的网页都单独占内存。关掉不用的标签页最有效；在多数浏览器里按 Shift+Esc 能看到具体是哪个网页占得多。";
        public const string TipWebApp = "这类软件的每个窗口、小程序和插件都单独占内存。不用时可以彻底退出（右键点任务栏右下角的小图标 → 退出）。";
        public const string TipAI = "生成时会把 AI 模型放进内存，所以占得特别多。不生成的时候关掉它，内存会马上回来。";
        public const string TipDev = "软件本身、每个插件和代码分析工具都各占内存。关掉不用的窗口和项目能省不少。";
        public const string TipVM = "虚拟机、WSL 或 Docker 占的内存。不用时关掉它们就能腾出来。";

        static GroupInfo G(string id, string name, Cat? cat, Safety safety, string desc, string tip = null, string note = null)
        {
            var g = new GroupInfo { Id = id, Name = name, Cat = cat, Safety = safety, Desc = desc, Tip = tip, Note = note };
            Groups[id] = g;
            return g;
        }

        static void E(string id, string exes, string role = null)
        {
            foreach (var e in exes.Split('|'))
            {
                ExeGroup[e] = id;
                if (role != null) ExeRole[e] = role;
            }
        }

        static void R(string exes, string role)
        {
            foreach (var e in exes.Split('|')) ExeRole[e] = role;
        }

        static void K(Kind k, string exes)
        {
            foreach (var e in exes.Split('|')) Kinds[e] = k;
        }

        static void F(string exes, string name)
        {
            foreach (var e in exes.Split('|')) Friendly[e] = name;
        }

        static Knowledge()
        {
            // ───────── Windows 本身 ─────────
            G("syscore", "Windows 系统核心", Cat.System, Safety.Critical,
                "让 Windows 正常运转的核心程序，负责开机、登录、密码验证和硬件驱动等。",
                TipSystem, "这是系统核心进程，结束会导致死机或蓝屏，所以不能结束。");
            E("syscore", "system", "系统内核：驱动程序和硬件管理");
            E("syscore", "registry", "注册表：保存系统和软件的设置");
            E("syscore", "smss", "会话管理：负责开机和登录会话");
            E("syscore", "csrss", "管理控制台窗口和程序线程");
            E("syscore", "wininit", "开机时启动系统服务");
            E("syscore", "winlogon", "登录、锁屏和 Ctrl+Alt+Del");
            E("syscore", "services", "服务管理器：启动和管理所有后台服务");
            E("syscore", "lsass", "验证登录密码、管理登录凭据");
            E("syscore", "lsaiso", "在受保护区域里保存登录凭据");
            E("syscore", "secure system", "基于虚拟化的安全保护");
            E("syscore", "fontdrvhost", "字体驱动：负责显示字体");
            E("syscore", "wudfhost", "设备驱动（传感器、指纹、USB 设备等）");
            E("syscore", "sihost", "管理开始菜单、通知中心等界面的状态");
            E("syscore", "userinit", "登录后启动桌面");
            E("syscore", "sgrmbroker", "检查系统核心文件是否被篡改");

            G("memcomp", "内存压缩", Cat.System, Safety.Critical,
                "Windows 把暂时不用的内存压缩后放在这里，比写到硬盘快。数字越大说明内存越紧张，关掉大程序后会自动变小。",
                "内存紧张时系统会把暂时不用的数据压缩存放。关掉占用大的程序后，它会自动变小。",
                "这是系统自己管理的压缩内存，不能结束。");
            E("memcomp", "memory compression", "压缩存放的内存");

            G("svchost", "Windows 后台服务", Cat.System, Safety.Critical,
                "网络、更新、声音、蓝牙、打印等系统服务都运行在这些叫 svchost 的进程里。展开能看到每个进程具体管哪些功能。",
                TipSystem, "svchost 里运行着系统服务，直接结束可能让网络、声音或整个系统出问题，所以不能结束。");
            E("svchost", "svchost");

            G("dwm", "桌面窗口管理器", Cat.System, Safety.Critical,
                "负责把所有窗口画到屏幕上（透明效果、动画、多显示器）。屏幕分辨率越高、开的窗口越多，它占得越多。",
                TipSystem, "结束它屏幕会闪黑并重新绘制，不能结束。");
            E("dwm", "dwm", "把所有窗口画到屏幕上");

            G("explorer", "文件资源管理器（任务栏和桌面）", Cat.System, Safety.Caution,
                "任务栏、桌面图标和文件夹窗口都由它提供。",
                TipSystem, "结束后任务栏和桌面会消失，一般几秒后会自动恢复。");
            E("explorer", "explorer", "任务栏、桌面和文件夹窗口");

            G("winui", "Windows 界面组件", Cat.System, Safety.Caution,
                "开始菜单、搜索、输入法、通知、小组件等 Windows 自带的界面。",
                TipSystem, "结束后对应的界面会暂时用不了，通常会自动重新启动。");
            E("winui", "searchhost", "任务栏上的搜索");
            E("winui", "startmenuexperiencehost", "开始菜单");
            E("winui", "shellexperiencehost", "通知中心、日历、音量等弹出界面");
            E("winui", "textinputhost", "触摸键盘、表情面板和输入法候选窗");
            E("winui", "ctfmon", "输入法服务");
            E("winui", "chsime", "微软拼音输入法");
            E("winui", "runtimebroker", "检查应用有没有权限用摄像头、位置等");
            E("winui", "applicationframehost", "设置、计算器等商店应用的窗口外框");
            E("winui", "shellhost", "快速设置面板等系统界面");
            E("winui", "widgetboard|widgets|widgetservice", "小组件面板（天气、新闻）");
            E("winui", "microsoftstartfeedprovider", "小组件里的新闻资讯");
            E("winui", "appactions", "右键菜单里的 AI 快捷操作");
            E("winui", "crossdeviceresume", "在手机和电脑之间接着做没做完的事");
            E("winui", "lockapp", "锁屏界面");
            E("winui", "phoneexperiencehost", "手机连接");
            E("winui", "useroobebroker", "首次登录设置");
            E("winui", "gamebar|gamebarftserver|gamebarpresencewriter", "Xbox 游戏工具栏");
            E("winui", "taskhostw", "运行计划任务和系统小任务");
            E("winui", "backgroundtaskhost", "运行应用的后台小任务");
            E("winui", "dllhost", "替其他程序运行辅助组件（比如生成缩略图）");
            E("winui", "wmiprvse", "让软件查询系统信息（硬件、进程等）");
            E("winui", "unsecapp", "把系统信息回传给查询它的程序");
            E("winui", "searchindexer|searchprotocolhost|searchfilterhost", "给文件建立索引，让搜索更快");
            E("winui", "spoolsv", "打印服务");
            E("winui", "audiodg", "声音引擎：处理所有声音和音效");
            E("winui", "dashost", "蓝牙和无线外设配对");
            E("winui", "wlanext", "无线网络（Wi-Fi）驱动配套");
            E("winui", "aggregatorhost", "汇总系统事件，用于诊断");
            E("winui", "sppsvc", "Windows 激活");
            E("winui", "compattelrunner", "收集兼容性数据并上传给微软");
            E("winui", "mousocoreworker|usocoreworker", "Windows 更新检查");
            E("winui", "tiworker|trustedinstaller", "安装 Windows 更新");
            E("winui", "msiexec", "正在安装或卸载软件");
            E("winui", "consent", "管理员权限确认窗口");
            E("winui", "securityhealthhost", "安全中心界面");
            E("winui", "wsappx", "商店应用安装服务");
            E("winui", "ngciso", "Windows Hello 指纹、人脸识别");
            E("winui", "dwmcore", "窗口绘制");
            E("winui", "rundll32", "运行系统小组件");
            E("winui", "werfault|wermgr", "程序崩溃后的错误报告");
            E("winui", "smartscreen", "检查下载的文件和网站是否安全");
            E("winui", "fodhelper", "可选功能管理");
            E("winui", "settingsynchost", "同步设置");
            E("winui", "systemsettingsbroker", "设置应用的辅助进程");
            E("winui", "windowspackagemanagerserver", "winget 软件安装服务");

            G("defender", "Windows 安全中心（杀毒）", Cat.System, Safety.Critical,
                "微软自带的杀毒和防护：实时扫描文件、检查下载内容和网络攻击。",
                "杀毒软件扫描时会占用较多内存，扫描完会回落。",
                "杀毒程序受系统保护，不能结束。");
            E("defender", "msmpeng", "杀毒引擎：实时扫描文件");
            E("defender", "nissrv", "网络防护：拦截网络攻击");
            E("defender", "mpdefendercoreservice", "防护核心服务");
            E("defender", "securityhealthservice", "安全中心服务");
            E("defender", "securityhealthsystray", "任务栏右下角的安全中心图标");
            E("defender", "defenderaiplatformhost|defendersessionhelper|mpcopyaccelerator|sensendr|mssense", "Defender 辅助进程");
            E("defender", "mpcmdrun", "杀毒命令行扫描");

            G("winother", "其他 Windows 系统组件", Cat.System, Safety.Caution,
                "Windows 自带的各种小组件和驱动配套程序。",
                TipSystem, "这是系统组件，结束后相关功能可能失效，一般会自动重新启动。");

            G("settings", "Windows 设置", null, Safety.Normal, "Windows 的“设置”窗口。", TipApp);
            E("settings", "systemsettings", "设置窗口");
            G("taskmgr", "任务管理器", null, Safety.Normal, "Windows 自带的任务管理器。", TipApp);
            E("taskmgr", "taskmgr", "任务管理器");
            G("self", "内存占用查看器（本工具）", null, Safety.Critical, "就是你正在看的这个工具。", TipApp, "这是本工具自己，直接关窗口就行。");
            E("self", "memoryviewer", "本工具");

            G("webview2", "Edge WebView2（内嵌网页组件）", Cat.Background, Safety.Caution,
                "很多软件用它在窗口里显示网页内容。正常情况下会算到使用它的软件名下。",
                TipBackground, "结束后，用它显示界面的软件会变成空白或出错。");

            // ───────── 浏览器 ─────────
            G("chrome", "Google Chrome 浏览器", null, Safety.Normal, "谷歌浏览器。每个网页、扩展程序都是单独的进程。", TipBrowser);
            E("chrome", "chrome");
            G("edge", "Microsoft Edge 浏览器", null, Safety.Normal, "微软 Edge 浏览器。每个网页、扩展程序都是单独的进程；关掉窗口后它也可能留在后台，好让下次打开更快。", TipBrowser);
            E("edge", "msedge");
            G("firefox", "Firefox 浏览器", null, Safety.Normal, "火狐浏览器。", TipBrowser);
            E("firefox", "firefox");
            G("browser360", "360 浏览器", null, Safety.Normal, "360 安全/极速浏览器。", TipBrowser);
            E("browser360", "360se|360chrome|360chromex");
            G("qqbrowser", "QQ 浏览器", null, Safety.Normal, "腾讯 QQ 浏览器。", TipBrowser);
            E("qqbrowser", "qqbrowser");
            G("sogoubrowser", "搜狗浏览器", null, Safety.Normal, "搜狗浏览器。", TipBrowser);
            E("sogoubrowser", "sogouexplorer");
            G("brave", "Brave 浏览器", null, Safety.Normal, "Brave 浏览器。", TipBrowser);
            E("brave", "brave");
            G("opera", "Opera 浏览器", null, Safety.Normal, "Opera 浏览器。", TipBrowser);
            E("opera", "opera|opera_gx");
            G("vivaldi", "Vivaldi 浏览器", null, Safety.Normal, "Vivaldi 浏览器。", TipBrowser);
            E("vivaldi", "vivaldi");
            G("arc", "Arc 浏览器", null, Safety.Normal, "Arc 浏览器。", TipBrowser);
            E("arc", "arc");

            // ───────── 聊天和办公 ─────────
            G("feishu", "飞书", null, Safety.Normal, "飞书办公软件：聊天、文档、会议、日历。", TipWebApp);
            E("feishu", "feishu|lark|feishu_helper|larkshell");
            G("wechat", "微信", null, Safety.Normal, "微信聊天。WeChatAppEx 是微信内置的小程序和网页浏览器，打开过的小程序、公众号文章都算在这里。", TipWebApp);
            E("wechat", "weixin|wechat|wechatappex|wechatutility|wechatbrowser|wechatplayer|wechatocr|wechatweb|xwechat|wxocr|wxplayer|wechatext");
            G("qq", "QQ", null, Safety.Normal, "腾讯 QQ 聊天。", TipWebApp);
            E("qq", "qq|qqnt|qqprotect|qqexternal|qqscrcap|tim|txplatform");
            G("wxwork", "企业微信", null, Safety.Normal, "企业微信。", TipWebApp);
            E("wxwork", "wxwork|wxworkweb|wxworkapp|wecomapp");
            G("dingtalk", "钉钉", null, Safety.Normal, "钉钉办公软件。", TipWebApp);
            E("dingtalk", "dingtalk|dingtalkhelper|dingtalklite|dingtalkupdater");
            G("teams", "Microsoft Teams", null, Safety.Normal, "微软 Teams 会议和聊天。", TipWebApp);
            E("teams", "teams|ms-teams|msteams");
            G("slack", "Slack", null, Safety.Normal, "Slack 团队聊天。", TipWebApp);
            E("slack", "slack");
            G("discord", "Discord", null, Safety.Normal, "Discord 语音和聊天。", TipWebApp);
            E("discord", "discord");
            G("telegram", "Telegram", null, Safety.Normal, "Telegram 聊天。", TipApp);
            E("telegram", "telegram");
            G("zoom", "Zoom 会议", null, Safety.Normal, "Zoom 视频会议。", TipApp);
            E("zoom", "zoom");
            G("tencentmeeting", "腾讯会议", null, Safety.Normal, "腾讯会议。", TipWebApp);
            E("tencentmeeting", "wemeetapp|wemeet");
            G("wps", "WPS Office", null, Safety.Normal, "WPS 文字、表格、演示。关闭前记得保存文档。", TipApp);
            E("wps", "wps|et|wpp|wpspdf|wpscloudsvr|wpscenter|wpsoffice|ksolaunch|wpscrashreport|wpsupdate|wpsnotify|promecefpluginhost");
            G("office", "Microsoft Office", null, Safety.Normal, "Word、Excel、PowerPoint 等。关闭前记得保存文档。", TipApp);
            E("office", "winword|excel|powerpnt|outlook|onenote|msaccess|mspub|visio|olk");
            G("officesvc", "Office 后台服务", Cat.Background, Safety.Caution, "Office 的自动更新和安装服务。", TipBackground);
            E("officesvc", "officeclicktorun|officec2rclient|msosync");
            G("onedrive", "OneDrive 云盘", null, Safety.Normal, "微软 OneDrive 文件同步。", TipBackground);
            E("onedrive", "onedrive|filecoauth");
            G("baidunetdisk", "百度网盘", null, Safety.Normal, "百度网盘。下载、上传时占用会变大。", TipWebApp);
            E("baidunetdisk", "baidunetdisk|baidunetdiskhost|baidunetdiskrender|baidunetdiskguard|yundetectservice");
            G("notion", "Notion", null, Safety.Normal, "Notion 笔记。", TipWebApp);
            E("notion", "notion");
            G("obsidian", "Obsidian", null, Safety.Normal, "Obsidian 笔记。", TipWebApp);
            E("obsidian", "obsidian");
            G("thunder", "迅雷", null, Safety.Normal, "迅雷下载。", TipApp);
            E("thunder", "thunder|xlliveud|thunderplatform|dl_peer_id");

            // ───────── AI 工具 ─────────
            G("claude", "Claude", null, Safety.Normal,
                "Claude 桌面版。除了聊天窗口，还包括 Claude Code 会话，以及它启动的外接工具（MCP）和命令。",
                "每个 Claude Code 会话都会启动自己的一套外接工具，会话开得越多占得越多。关掉不用的会话能省一些。");
            E("claude", "claude|cowork-svc");
            G("chatgpt", "ChatGPT / Codex", null, Safety.Normal, "OpenAI 的 ChatGPT 和 Codex 桌面版，以及它启动的工具。", TipWebApp);
            E("chatgpt", "chatgpt|codex|codex-code-mode-host|codex-computer-use-swift|codex-windows-sandbox-service|node_repl");
            G("antigravity", "Antigravity", null, Safety.Normal, "Google 的 AI 编程工具（Gemini 在这里运行）。language_server 是它分析代码用的后台服务。", TipDev);
            E("antigravity", "antigravity");
            G("ollama", "Ollama 本地大模型", null, Safety.Normal, "在自己电脑上运行 AI 模型，模型会整个放进内存或显卡内存里。", TipAI);
            E("ollama", "ollama|ollama app|ollama_llama_server|llama-server");
            G("lmstudio", "LM Studio", null, Safety.Normal, "本机运行大语言模型的工具。", TipAI);
            E("lmstudio", "lm studio");

            // ───────── 开发工具 ─────────
            G("vscode", "Visual Studio Code", null, Safety.Normal, "代码编辑器。每个窗口、插件、语言服务都是单独的进程。", TipDev);
            E("vscode", "code");
            G("cursor", "Cursor", null, Safety.Normal, "AI 代码编辑器。", TipDev);
            E("cursor", "cursor");
            G("windsurf", "Windsurf", null, Safety.Normal, "AI 代码编辑器。", TipDev);
            E("windsurf", "windsurf");
            G("trae", "Trae", null, Safety.Normal, "AI 代码编辑器。", TipDev);
            E("trae", "trae|trae cn");
            G("vs", "Visual Studio", null, Safety.Normal, "微软 Visual Studio 开发环境。", TipDev);
            E("vs", "devenv|servicehub.host.netfx.x86|servicehub.host.dotnet.x64|servicehub.roslyncodeanalysisservice|servicehub.identityhost|servicehub.settingshost|servicehub.threadedwaitdialog|servicehub.vsdetouredhost|perfwatson2|vbcscompiler|msbuild");
            G("jetbrains", "JetBrains 开发工具", null, Safety.Normal, "IntelliJ IDEA、PyCharm 等开发工具，本身就比较吃内存。", TipDev);
            E("jetbrains", "idea64|pycharm64|webstorm64|rider64|clion64|goland64|datagrip64|phpstorm64|rubymine64|studio64|fsnotifier");
            G("terminal", "Windows 终端", null, Safety.Normal, "Windows Terminal 命令行窗口。里面运行的程序会单独列出。", TipApp);
            E("terminal", "windowsterminal|openconsole");
            G("docker", "Docker Desktop", null, Safety.Normal, "Docker 容器。容器真正占的内存在“虚拟机 / WSL”那一项里。", TipVM);
            E("docker", "docker desktop|com.docker.backend|com.docker.build|com.docker.dev-envs|dockerd|docker");
            G("vm", "虚拟机 / WSL / Docker 的内存", Cat.Background, Safety.Caution, "Linux 子系统（WSL）、Docker 或 Hyper-V 虚拟机里所有程序占的内存都算在这里。", TipVM,
                "结束后虚拟机会被强制关机，里面没保存的东西会丢失。");
            E("vm", "vmmem|vmmemwsl|vmwp|vmcompute|wslservice|wslhost|wslrelay");
            G("vmware", "VMware 虚拟机", null, Safety.Normal, "VMware 虚拟机和它的后台服务。正在运行的虚拟机会占用很多内存。", TipVM);
            E("vmware", "vmware|vmware-vmx|vmware-authd|vmware-usbarbitrator64|vmware-tray|vmnat|vmnetdhcp");
            G("git", "Git", Cat.Background, Safety.Normal, "代码版本管理工具。", TipApp);

            // ───────── 设计、3D、视频 ─────────
            G("blender", "Blender", null, Safety.Normal, "三维建模和渲染软件。场景和贴图越大占得越多。关闭前记得保存。", TipApp);
            E("blender", "blender|blender-launcher");
            G("godot", "Godot 游戏引擎", null, Safety.Normal, "Godot 游戏引擎编辑器。关闭前记得保存。", TipApp);
            E("godot", "godot|godot_v4|godot_console|godot.windows.editor.x86_64|godot_v4.4-stable_win64|godot_v4.5-stable_win64");
            G("unreal", "虚幻引擎", null, Safety.Normal, "Unreal Engine 编辑器，本身就很吃内存。关闭前记得保存。", TipApp);
            E("unreal", "unrealeditor|ue4editor|unrealeditor-cmd|shadercompileworker|epicwebhelper|unrealcefsubprocess|crashreportclient");
            G("unity", "Unity", null, Safety.Normal, "Unity 游戏引擎编辑器。", TipApp);
            E("unity", "unity|unity hub|unitycrashhandler64|unity.licensing.client");
            G("adobe", "Adobe 软件", null, Safety.Normal, "Photoshop、Premiere、After Effects 等。关闭前记得保存。", TipApp);
            E("adobe", "photoshop|illustrator|afterfx|adobe premiere pro|premiere pro|indesign|lightroom|creative cloud|adobe desktop service|adobeipcbroker|ccxprocess|cclibrary|coresync|node_adobe");
            G("jianying", "剪映", null, Safety.Normal, "剪映专业版视频剪辑。", TipApp);
            E("jianying", "jianyingpro|jianying|capcut|vecreator");
            G("obs", "OBS 录屏直播", null, Safety.Normal, "OBS 录屏和直播。", TipApp);
            E("obs", "obs64|obs32|obs-browser-page");
            G("davinci", "达芬奇调色", null, Safety.Normal, "DaVinci Resolve 视频剪辑调色。", TipApp);
            E("davinci", "resolve");
            G("figma", "Figma", null, Safety.Normal, "Figma 设计工具。", TipWebApp);
            E("figma", "figma|figma_agent");

            // ───────── 游戏和娱乐 ─────────
            G("steam", "Steam", null, Safety.Normal, "Steam 游戏平台。steamwebhelper 是它的内置网页界面。", TipWebApp);
            E("steam", "steam|steamwebhelper|steamservice|gameoverlayui|gameoverlayui64");
            G("wallpaper", "Wallpaper Engine 动态壁纸", Cat.Background, Safety.Normal,
                "动态壁纸软件。", "动态壁纸会一直占内存和显卡。换成静态壁纸，或设置成全屏时暂停，能省资源。");
            E("wallpaper", "wallpaper64|wallpaper32|wallpaperservice32|webwallpaper32");
            G("epic", "Epic 游戏启动器", null, Safety.Normal, "Epic Games 启动器。", TipWebApp);
            E("epic", "epicgameslauncher|epiconlineservices|epiconlineserviceshost|epiconlineservicesuserhelper");
            G("mihoyo", "米哈游启动器", null, Safety.Normal, "米哈游的游戏启动器和它的后台程序。", TipBackground);
            E("mihoyo", "hyp|hyphelper|hypworker|hysafemode|mhyprot");
            const string TipGame = "游戏运行时占几个 GB 内存是正常的。不玩的时候退出游戏，内存就回来了。";
            G("genshin", "原神", null, Safety.Normal, "米哈游的游戏《原神》。ZFGameBrowser 是游戏里的内置网页（公告、活动页）。", TipGame, "结束游戏前最好先在游戏里退出，避免进度没保存。");
            E("genshin", "yuanshen|genshinimpact");
            G("starrail", "崩坏：星穹铁道", null, Safety.Normal, "米哈游的游戏《崩坏：星穹铁道》。", TipGame, "结束游戏前最好先在游戏里退出，避免进度没保存。");
            E("starrail", "starrail");
            G("zzz", "绝区零", null, Safety.Normal, "米哈游的游戏《绝区零》。ZFGameBrowser 是游戏里的内置网页（公告、活动页）。", TipGame, "结束游戏前最好先在游戏里退出，避免进度没保存。");
            E("zzz", "zenlesszonezero");
            G("honkai3", "崩坏3", null, Safety.Normal, "米哈游的游戏《崩坏3》。", TipGame, "结束游戏前最好先在游戏里退出，避免进度没保存。");
            E("honkai3", "bh3");
            R("zfgamebrowser", "游戏内置网页（公告、活动页）");
            G("yysls", "燕云十六声", null, Safety.Normal, "网易的游戏《燕云十六声》。", TipGame, "结束游戏前最好先在游戏里退出，避免进度没保存。");
            E("yysls", "yysls");
            G("wutheringwaves", "鸣潮", null, Safety.Normal, "库洛的游戏《鸣潮》。", TipGame, "结束游戏前最好先在游戏里退出，避免进度没保存。");
            E("wutheringwaves", "wuthering waves|client-win64-shipping-wuthering");
            G("gameinput", "Microsoft GameInput", Cat.Background, Safety.Caution, "微软的游戏手柄和输入设备服务。", TipBackground);
            E("gameinput", "gameinputredistservice|gameinputsvc");
            G("ace", "ACE 反作弊（腾讯游戏）", Cat.Background, Safety.Caution, "腾讯游戏的反作弊程序，玩过腾讯游戏后可能一直留在后台。", TipBackground);
            E("ace", "ace-tray|sguard64|sguardsvc64|ace-guard|acesvc");
            G("wegame", "WeGame", null, Safety.Normal, "腾讯 WeGame 游戏平台。", TipWebApp);
            E("wegame", "wegame|wegamesvc|tgp_daemon");
            G("music", "音乐软件", null, Safety.Normal, "音乐播放软件。", TipApp);
            E("music", "cloudmusic|qqmusic|kugou|kwmusic|spotify|applemusic");
            G("video", "视频软件", null, Safety.Normal, "视频播放软件。", TipApp);
            E("video", "potplayermini64|potplayer|bilibili|douyin|iqiyi|qyclient|tencentvideo|qqlive|youku|vlc|mpc-hc64");

            // ───────── 电脑厂商、驱动和硬件程序 ─────────
            G("nvidia", "NVIDIA 显卡程序", Cat.Background, Safety.Caution,
                "显卡驱动的配套程序：NVIDIA App、游戏内覆盖层（录屏、帧数显示）和驱动服务。",
                "不用游戏内录屏和帧数显示的话，可以在 NVIDIA App 设置里关掉“游戏内覆盖”，能省几百 MB。",
                "结束后显卡设置面板、录屏等功能会暂时失效，一般会自动重启。");
            E("nvidia", "nvidia overlay|nvcontainer|nvdisplay.container|nvsphelper64|nvidia app|nvidia share|nvidia web helper|nvbroadcast|nvcplui|nvtelemetrycontainer|nvidia broadcast|nvoawrappercache|nvnodejslauncher|nvidia app sessionagent", null);
            R("nvidia overlay", "游戏内覆盖层（录屏、帧数显示）");
            R("nvcontainer", "NVIDIA 后台服务容器");
            R("nvdisplay.container", "显卡驱动控制服务");
            R("nvsphelper64", "录屏和截图辅助");
            G("amd", "AMD 显卡程序", Cat.Background, Safety.Caution, "AMD 显卡驱动的配套程序。", TipBackground);
            E("amd", "radeonsoftware|amdrsserv|amdow|atieclxx|atiesrxx|amdfendrsr|cncmd");
            G("intel", "Intel 驱动服务", Cat.Background, Safety.Caution, "Intel 芯片、网卡、显卡驱动的配套后台服务。", TipBackground,
                "这是驱动配套服务，结束后相关硬件功能可能失效。");
            E("intel", "intel_pie_service|intelnetworkhelperservice|jhi_service|ipf_helper|ipf_uf|ipfsvc|rstmwservice|igfxem|igfxcuiservice|igfxhk|igfxtray|intelcphdcpsvc|intelcphecisvc|lms|onecontainer|intelaudioservice|igcc|igcctray|esrv|esrv_svc");
            G("realtek", "Realtek 声卡驱动", Cat.Background, Safety.Caution, "声卡驱动的配套程序（音效设置等）。", TipBackground,
                "结束后音效设置可能失效。");
            E("realtek", "rtkaudservice64|rtkauduservice64|rthdvcpl|rtkngui64|realtekaudiocontrol");
            G("killer", "Killer 网络管理", Cat.Background, Safety.Caution, "Killer 网卡的配套软件：网络加速、流量统计。不需要可以卸载 Killer Control Center。", TipBackground,
                "结束后网络加速功能会失效，网络本身一般不受影响。");
            E("killer", "killer|killernetworkservice|killeranalyticsservice|killerproviderdatahelperservice|killersmartconnect");
            G("dell", "戴尔电脑助手", Cat.Background, Safety.Caution,
                "戴尔预装的电脑检测、驱动更新和使用数据收集服务（SupportAssist / TechHub）。",
                "不需要的话可以在“设置 → 应用”里卸载 Dell SupportAssist，能省几百 MB。");
            E("dell", "supportassistagent|supportassist|serviceshell|dellsupportassistremediation|delldataVault|dellclientmanagementservice|dell.techhub");
            G("logitech", "罗技 G HUB（鼠标键盘驱动）", Cat.Background, Safety.Normal, "罗技鼠标、键盘、耳机的设置软件。", TipBackground);
            E("logitech", "lghub|lghub_agent|lghub_updater|lghub_system_tray|logi_crashpad_handler|logi_lamparray_service|logi_lamparray_service.amd64|logioptionsplus_agent|logioptionsplus");
            G("razer", "雷蛇驱动", Cat.Background, Safety.Normal, "雷蛇外设设置软件。", TipBackground);
            E("razer", "razer synapse 3|razercentralservice|rzsdkservice|gamemanagerservice");
            G("msiab", "MSI Afterburner", Cat.Background, Safety.Normal, "显卡超频和帧数显示工具（含 RivaTuner）。", TipBackground);
            E("msiab", "msiafterburner|rtss|rtsshooksloader64|encoderserver|encoderserver64");
            G("cisco", "Cisco 安全客户端（VPN）", Cat.Background, Safety.Caution, "Cisco VPN 客户端，用来连公司或学校网络。", TipBackground,
                "结束后 VPN 连接会断开。");
            E("cisco", "vpnagent|vpnui|csc_ui|aciseagent|acumbrellaagent");
            G("security360", "360 安全卫士", Cat.Background, Safety.Caution, "360 安全卫士和杀毒。", TipBackground);
            E("security360", "360tray|360sd|zhudongfangyu|360safe|360rp|softmgrlite|360leakfixer");
            G("qqpc", "腾讯电脑管家", Cat.Background, Safety.Caution, "腾讯电脑管家。", TipBackground);
            E("qqpc", "qqpcrtp|qqpctray|qqpcmgr|qqpcrealtimespeedup|qmdl");
            G("huorong", "火绒安全", Cat.Background, Safety.Caution, "火绒安全软件。", TipBackground);
            E("huorong", "hipstray|hipsdaemon|usysdiag|wsctrlsvc");
            G("sogouime", "搜狗输入法", Cat.Background, Safety.Normal, "搜狗输入法的后台程序。", TipBackground);
            E("sogouime", "sogoucloud|sogouimebroker|sgtool|sogouimetray|sgdownload");
            G("everything", "Everything 文件搜索", Cat.Background, Safety.Normal, "Everything 文件搜索工具。", TipBackground);
            E("everything", "everything");
            G("snipaste", "截图工具", Cat.Background, Safety.Normal, "截图贴图工具。", TipBackground);
            E("snipaste", "snipaste|pixpin|sharex");

            // ───────── 进程种类 ─────────
            K(Kind.Host, "system|smss|csrss|wininit|winlogon|services|svchost|explorer|userinit|sihost|runtimebroker|taskhostw|dllhost|wmiprvse|lsass|backgroundtaskhost|taskeng");
            K(Kind.Terminal, "windowsterminal|openconsole|conemu64|conemu|mintty|alacritty|wezterm-gui|tabby|hyper|mobaxterm|warp|xshell");
            K(Kind.Shell, "cmd|powershell|pwsh|bash|sh|zsh|fish|nu|wsl|git-bash");
            K(Kind.Helper, "python|pythonw|py|pyw|node|nodejs|deno|bun|java|javaw|ruby|php|perl|uv|uvx|npx|npm|pnpm|yarn|conhost|ffmpeg|ffprobe|git|git-remote-https|ssh|ssh-agent|crashpad_handler|cefsharp.browsersubprocess|qtwebengineprocess|electron|timeout|choice|tasklist|findstr|curl|wget|rg|ripgrep|esbuild|tsx|cargo|rustc|go|dotnet|msedgedriver|chromedriver");
            K(Kind.WebView, "msedgewebview2");

            F("python|pythonw|py|pyw", "Python 程序");
            F("node|nodejs", "Node.js 程序");
            F("deno", "Deno 程序");
            F("bun", "Bun 程序");
            F("java|javaw", "Java 程序");
            F("uv|uvx", "uv（Python 工具启动器）");
            F("cmd", "命令提示符（cmd）");
            F("powershell", "PowerShell 命令行");
            F("pwsh", "PowerShell 7 命令行");
            F("bash|sh", "Bash 命令行");
            F("conhost", "命令行窗口外壳");
            F("ffmpeg|ffprobe", "FFmpeg 视频处理");
            F("git", "Git");
            F("ssh", "SSH 远程连接");
            F("dotnet", ".NET 程序");

            R("conhost", "命令行窗口外壳");
            R("crashpad_handler", "崩溃时收集错误报告");
            R("ffmpeg", "视频转码、合成");
            R("git", "Git 版本管理命令");

            foreach (var e in "system|registry|smss|csrss|wininit|winlogon|services|lsass|lsaiso|secure system|memory compression|svchost|dwm|fontdrvhost|sihost|memoryviewer|msmpeng|nissrv|securityhealthservice|mpdefendercoreservice|wudfhost|sgrmbroker|idle".Split('|'))
                CriticalExe.Add(e);

            // ───────── 常见系统服务的中文说明 ─────────
            string[] svc =
            {
                "Audiosrv", "声音", "AudioEndpointBuilder", "音频设备管理", "BFE", "防火墙过滤", "BITS", "后台下载（更新用）",
                "BrokerInfrastructure", "后台任务调度", "BthAvctpSvc", "蓝牙音频", "bthserv", "蓝牙", "BTAGService", "蓝牙音频网关",
                "CDPSvc", "跨设备连接", "CDPUserSvc", "跨设备连接", "CryptSvc", "证书和加密", "DcomLaunch", "系统组件启动",
                "Dhcp", "自动获取 IP 地址", "DiagTrack", "诊断数据上传（遥测）", "DispBrokerDesktopSvc", "显示设置",
                "Dnscache", "域名解析缓存", "DPS", "问题诊断", "DusmSvc", "流量统计", "EventLog", "事件日志",
                "EventSystem", "系统事件通知", "FontCache", "字体缓存", "gpsvc", "组策略", "iphlpsvc", "IPv6 转换",
                "LanmanServer", "共享文件夹（被别人访问）", "LanmanWorkstation", "访问局域网共享", "LSM", "本地会话管理",
                "mpssvc", "Windows 防火墙", "NcbService", "网络连接代理", "netprofm", "网络列表", "NlaSvc", "网络位置识别",
                "nsi", "网络接口", "PcaSvc", "程序兼容性助手", "PlugPlay", "设备识别（即插即用）", "Power", "电源管理",
                "ProfSvc", "用户配置", "RpcEptMapper", "RPC 端点映射", "RpcSs", "远程过程调用（核心）", "SamSs", "账户安全管理",
                "Schedule", "计划任务", "SENS", "系统事件通知", "ShellHWDetection", "自动播放", "Spooler", "打印",
                "SSDPSRV", "局域网设备发现", "SysMain", "预读加速（把常用程序提前放进内存）", "Themes", "主题",
                "TrkWks", "快捷方式跟踪", "UserManager", "用户管理", "UsoSvc", "Windows 更新调度", "WinHttpAutoProxySvc", "代理自动配置",
                "Winmgmt", "系统信息查询（WMI）", "WlanSvc", "无线网络", "wscsvc", "安全中心", "WSearch", "搜索索引",
                "wuauserv", "Windows 更新", "WpnService", "推送通知", "WpnUserService", "推送通知", "TokenBroker", "账户登录令牌",
                "StateRepository", "应用状态存储", "TextInputManagementService", "文字输入", "camsvc", "摄像头和麦克风权限",
                "StorSvc", "存储设置", "TimeBrokerSvc", "后台任务计时", "CoreMessagingRegistrar", "系统消息",
                "DeviceAssociationService", "设备配对", "InstallService", "应用商店安装", "ClipSVC", "商店应用授权",
                "AppXSvc", "应用安装部署", "DoSvc", "更新分发（传递优化）", "edgeupdate", "Edge 更新", "WdiServiceHost", "诊断",
                "WdiSystemHost", "诊断", "Wcmsvc", "网络连接管理", "WinDefend", "Defender 杀毒", "Appinfo", "管理员权限提升",
                "BDESVC", "BitLocker 加密", "DeviceInstall", "设备安装", "DsmSvc", "设备设置", "KeyIso", "密钥隔离",
                "lfsvc", "定位", "LicenseManager", "授权管理", "NgcSvc", "Windows Hello", "NgcCtnrSvc", "Windows Hello",
                "OneSyncSvc", "账户同步（邮件、日历）", "PimIndexMaintenanceSvc", "联系人索引", "UnistoreSvc", "用户数据存储",
                "UserDataSvc", "用户数据访问", "cbdhsvc", "剪贴板历史", "webthreatdefsvc", "网络威胁防护", "webthreatdefusersvc", "网络威胁防护",
                "WaaSMedicSvc", "更新修复", "hidserv", "键盘鼠标特殊按键", "TabletInputService", "触摸键盘和手写",
                "stisvc", "扫描仪和相机", "vmcompute", "Hyper-V 容器", "vmms", "Hyper-V 虚拟机管理", "LxssManager", "Linux 子系统（WSL）",
                "WbioSrvc", "指纹和人脸识别", "BcastDVRUserService", "游戏录制", "NPSMSvc", "正在播放的媒体", "Netman", "网络连接",
                "RmSvc", "无线开关", "icssvc", "移动热点", "SharedAccess", "网络共享", "W32Time", "时间同步", "tzautoupdate", "自动时区",
                "fdPHost", "网络发现", "FDResPub", "网络发现", "EFS", "文件加密", "VaultSvc", "凭据管理", "DisplayEnhancementService", "亮度调节",
                "SensorService", "传感器", "SensrSvc", "传感器监控", "SensorDataService", "传感器数据", "QWAVE", "网络音视频质量",
                "CscService", "脱机文件", "Wecsvc", "事件收集", "seclogon", "以其他用户身份运行", "WarpJITSvc", "图形加速编译",
                "UdkUserSvc", "系统界面", "AarSvc", "语音助手", "WpcMonSvc", "家长控制", "MDCoreSvc", "Defender 核心",
                "DevicesFlowUserSvc", "设备连接", "PrintWorkflowUserSvc", "打印", "ConsentUxUserSvc", "设备授权",
                "CredentialEnrollmentManagerUserSvc", "凭据登记", "BluetoothUserService", "蓝牙", "MessagingService", "短信",
                "lmhosts", "局域网名称解析", "Dnscache", "域名解析缓存", "WiaRpc", "扫描仪", "PolicyAgent", "IP 安全策略",
                "KtmRm", "事务管理", "Wcncsvc", "无线设置", "DeviceAssociationBrokerSvc", "设备配对", "WMPNetworkSvc", "媒体共享",
                "TrustedInstaller", "安装 Windows 更新", "GraphicsPerfSvc", "图形性能监视", "NVDisplay.ContainerLocalSystem", "NVIDIA 显卡驱动服务", "WSearch", "搜索索引", "XblAuthManager", "Xbox 账户登录", "XboxGipSvc", "Xbox 外设", "GameInputSvc", "游戏输入设备", "Steam Client Service", "Steam 客户端服务", "jhi_service", "Intel 动态应用加载", "Intel(R) TPM Provisioning Service", "Intel 可信模块", "WMIRegistrationService", "Intel 管理引擎 WMI 注册", "cplspcon", "Intel 内容保护", "RtkAudioUniversalService", "Realtek 音频", "LGHUBUpdaterService", "罗技 G HUB 更新", "VMAuthdService", "VMware 授权", "VMnetDHCP", "VMware 虚拟网络", "VMUSBArbService", "VMware USB", "vpnagent", "Cisco VPN", "ClickToRunSvc", "Office 更新", "edgeupdatem", "Edge 更新", "GoogleUpdaterService", "Chrome 更新", "MozillaMaintenance", "Firefox 更新", "msiserver", "软件安装", "AppReadiness", "应用准备", "SgrmBroker", "系统完整性检查",
                "SecurityHealthService", "安全中心", "WinRM", "远程管理", "TermService", "远程桌面", "UmRdpService", "远程桌面",
                "SessionEnv", "远程桌面配置", "embeddedmode", "嵌入模式", "InventorySvc", "软件清单", "whesvc", "系统健康",
                "AppIDSvc", "应用身份验证", "Wlansvc", "无线网络", "PenService", "触控笔", "WSAIFabricSvc", "系统 AI 组件",
                "CaptureService", "截屏服务", "cloudidsvc", "云身份", "NcdAutoSetup", "网络设备自动设置", "SstpSvc", "VPN 协议",
                "RasMan", "拨号和 VPN", "IKEEXT", "VPN 密钥交换", "TapiSrv", "电话服务", "workfolderssvc", "工作文件夹",
            };
            for (int i = 0; i + 1 < svc.Length; i += 2) Services[svc[i]] = svc[i + 1];
        }

        public static GroupInfo Group(string id)
        {
            GroupInfo g;
            return id != null && Groups.TryGetValue(id, out g) ? g : null;
        }

        public static string GroupIdForExe(string exeKey)
        {
            string id;
            if (ExeGroup.TryGetValue(exeKey, out id)) return id;
            if (exeKey.StartsWith("dell.", StringComparison.OrdinalIgnoreCase)) return "dell";
            if (exeKey.StartsWith("killer", StringComparison.OrdinalIgnoreCase)) return "killer";
            if (exeKey.StartsWith("lghub", StringComparison.OrdinalIgnoreCase) || exeKey.StartsWith("logi_", StringComparison.OrdinalIgnoreCase)) return "logitech";
            if (exeKey.StartsWith("nvidia", StringComparison.OrdinalIgnoreCase)) return "nvidia";
            if (exeKey.StartsWith("servicehub.", StringComparison.OrdinalIgnoreCase)) return "vs";
            return null;
        }

        public static Kind KindOf(string exeKey)
        {
            Kind k;
            return Kinds.TryGetValue(exeKey, out k) ? k : Kind.Normal;
        }

        public static string ServiceText(string name, string display)
        {
            string key = name;
            int us = key.LastIndexOf('_');
            if (us > 0) key = key.Substring(0, us); // 每个用户一份的服务名后面带 _xxxxx
            string cn;
            if (Services.TryGetValue(key, out cn)) return cn;
            return display;
        }
    }
}
