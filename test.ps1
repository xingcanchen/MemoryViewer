# 自检：编译后跑一遍，失败的项会列出来
$out = Join-Path $env:TEMP 'MemoryViewer-selftest.txt'
$p = Start-Process (Join-Path $PSScriptRoot 'MemoryViewer.exe') -ArgumentList '--selftest', $out -PassThru -Wait
Get-Content $out -Encoding UTF8
exit $p.ExitCode
