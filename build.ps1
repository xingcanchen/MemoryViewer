# 编译内存占用查看器：用 Visual Studio 自带的 C# 编译器，目标 .NET Framework 4.8（Windows 自带，不用另装运行库）
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$out = Join-Path $root 'MemoryViewer.exe'

$csc = Get-ChildItem 'C:\Program Files\Microsoft Visual Studio', 'C:\Program Files (x86)\Microsoft Visual Studio' -Recurse -Filter csc.exe -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '\\Roslyn\\csc\.exe$' } | Select-Object -First 1 -ExpandProperty FullName
if (-not $csc) { throw '找不到 Roslyn C# 编译器（需要 Visual Studio 或 Build Tools）' }

$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$ref = "C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if (-not (Test-Path $ref)) { $ref = $fw }
$wpf = if (Test-Path "$ref\PresentationFramework.dll") { $ref } else { "$fw\WPF" }

$icon = Join-Path $src 'app.ico'
if (-not (Test-Path $icon)) { & (Join-Path $root 'make-icon.ps1') -Out $icon }

$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/langversion:latest', '/utf8output', '/codepage:65001',
    "/out:$out",
    "/win32manifest:$(Join-Path $src 'app.manifest')",
    "/win32icon:$icon",

    '/nostdlib+', '/noconfig',
    "/reference:$ref\mscorlib.dll",
    "/reference:$ref\System.dll",
    "/reference:$ref\System.Core.dll",
    "/reference:$ref\System.Xaml.dll",
    "/reference:$ref\System.Drawing.dll",
    "/reference:$wpf\WindowsBase.dll",
    "/reference:$wpf\PresentationCore.dll",
    "/reference:$wpf\PresentationFramework.dll"
) + (Get-ChildItem $src -Filter *.xaml | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }) + (Get-ChildItem $src -Filter *.cs | ForEach-Object FullName)

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败（$LASTEXITCODE）" }
Write-Host "已生成 $out"
