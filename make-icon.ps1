# Vẽ app.ico: hai mũi tiến lên màu vàng trên ô tối. Chạy lại khi muốn đổi thiết kế.
param([string]$Preview)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function Draw([int]$n) {
    $bmp = New-Object System.Drawing.Bitmap $n, $n
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $u = $n / 32.0
    $d = [single](14 * $u); $m = [single]($n - $d)
    $tile = New-Object System.Drawing.Drawing2D.GraphicsPath
    $tile.AddArc(0, 0, $d, $d, 180, 90); $tile.AddArc($m, 0, $d, $d, 270, 90)
    $tile.AddArc($m, $m, $d, $d, 0, 90); $tile.AddArc(0, $m, $d, $d, 90, 90); $tile.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 28, 28, 32))), $tile)
    foreach ($c in @(@(16, '#E8C27A'), @(25, '#8A7248'))) {
        $pen = New-Object System.Drawing.Pen ([System.Drawing.ColorTranslator]::FromHtml($c[1])), ([single](4 * $u))
        $y = $c[0]
        $pts = [System.Drawing.PointF[]]@(
            (New-Object System.Drawing.PointF ([single](8 * $u)), ([single]($y * $u))),
            (New-Object System.Drawing.PointF ([single](16 * $u)), ([single](($y - 8) * $u))),
            (New-Object System.Drawing.PointF ([single](24 * $u)), ([single]($y * $u))))
        $g.DrawLines($pen, $pts)
    }
    $g.Dispose(); $bmp
}

$sizes = 16, 20, 24, 32, 48, 64, 256
$images = foreach ($n in $sizes) {
    $ms = New-Object System.IO.MemoryStream
    (Draw $n).Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    , $ms.ToArray()
}
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $b = [byte]($sizes[$i] % 256)
    $w.Write($b); $w.Write($b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write([byte[]]$img) }
[System.IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'app.ico'), $out.ToArray())
if ($Preview) { (Draw 256).Save($Preview, [System.Drawing.Imaging.ImageFormat]::Png) }
