# 内存占用查看器

Windows 桌面小工具：看清每个程序是干什么的、占了多少内存，不需要的可以直接关掉。

## 能做什么

- **内存地图**：方块越大，占用越多；点方块能在下面的列表里找到它。
- **按软件分组**：同一个软件的多个进程合在一起算，点开能看到每个进程在做什么。
- **中文说明**：常见软件、游戏和 Windows 服务都写了用途。
- **筛选和搜索**：分成打开的软件、后台程序、Windows 系统三类，可以按名称、用途或进程号搜索。
- **暂时释放**：让程序交出暂时不用的内存，不会关掉它。程序再用到时会慢慢占回去，想真正腾出内存还是要关掉不用的软件。
- **关闭**：结束整个软件的进程。动手前会核对进程的启动时间，防止进程号被别的程序重新使用后误关。

显示启动命令时，会尽量遮住其中的密钥和密码。

## 下载

在 [Releases](https://github.com/xingcanchen/MemoryViewer/releases/latest) 页下载 zip，解压后双击 `MemoryViewer.exe`，不用安装。需要 64 位 Windows 10 或 11。

程序没有数字签名，第一次打开时 Windows 可能弹出安全提示。介意的话，可以按下面的方法自己编译。

## 编译和运行

需要 64 位 Windows，以及 Visual Studio 或 Build Tools 自带的 C# 编译器。程序用 .NET Framework 4.8，不依赖第三方库。

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
.\MemoryViewer.exe
```

编译后可以跑自检，失败的项会列出来：

```powershell
powershell -ExecutionPolicy Bypass -File test.ps1
```

## 启动参数

| 参数 | 作用 |
|---|---|
| `--style A` / `B` / `C` | 卡片列表 / 内存地图（默认）/ 紧凑清单 |
| `--light` / `--dark` | 指定浅色或深色，不写就跟随系统 |

部分系统进程需要管理员权限才能结束，可以在窗口右下角点“以管理员身份重新打开”。
