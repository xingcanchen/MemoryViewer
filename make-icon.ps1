# 画程序图标：蓝色圆角方块里四根高低不同的白色柱子（表示内存占用）
param([string]$Out = (Join-Path $PSScriptRoot 'src\app.ico'))
Add-Type -AssemblyName System.Drawing

function New-IconPng([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $r = [single]($s * 0.22)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $w = [single]($s - 1)
    $path.AddArc(0, 0, $r * 2, $r * 2, 180, 90)
    $path.AddArc($w - $r * 2, 0, $r * 2, $r * 2, 270, 90)
    $path.AddArc($w - $r * 2, $w - $r * 2, $r * 2, $r * 2, 0, 90)
    $path.AddArc(0, $w - $r * 2, $r * 2, $r * 2, 90, 90)
    $path.CloseFigure()
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $s, $s),
        ([System.Drawing.Color]::FromArgb(255, 56, 152, 236)), ([System.Drawing.Color]::FromArgb(255, 15, 92, 176))
    $g.FillPath($brush, $path)
    $heights = 0.30, 0.52, 0.40, 0.68
    $barW = $s * 0.13; $gap = $s * 0.065
    $x = ($s - (4 * $barW + 3 * $gap)) / 2
    $base = $s * 0.80
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(245, 255, 255, 255))
    foreach ($h in $heights) {
        $bh = $s * $h
        $rr = [Math]::Max(1, $barW * 0.35)
        $bp = New-Object System.Drawing.Drawing2D.GraphicsPath
        $top = $base - $bh
        $bp.AddArc($x, $top, $rr * 2, $rr * 2, 180, 90)
        $bp.AddArc($x + $barW - $rr * 2, $top, $rr * 2, $rr * 2, 270, 90)
        $bp.AddLine($x + $barW, $base, $x, $base)
        $bp.CloseFigure()
        $g.FillPath($white, $bp)
        $x += $barW + $gap
    }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($s in $sizes) { , (New-IconPng $s) }
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $d = $pngs[$i]
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$d.Length); $bw.Write([uint32]$offset)
    $offset += $d.Length
}
foreach ($d in $pngs) { $bw.Write($d) }
$bw.Close()
Write-Host "图标已生成 $Out"
