# Generates app.ico: red rounded badge with white speech bubble and "!" mark
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$out = Join-Path (Split-Path -Parent $PSScriptRoot) 'app.ico'
$sizes = @(256, 64, 48, 32, 16)
$pngList = New-Object System.Collections.Generic.List[byte[]]

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $rect = New-Object System.Drawing.RectangleF(0, 0, $s, $s)
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect,
        [System.Drawing.Color]::FromArgb(255, 104, 112),
        [System.Drawing.Color]::FromArgb(255, 208, 40, 52), 90)
    $g.FillEllipse($br, 1, 1, $s - 2, $s - 2)

    # speech bubble
    $bx = $s * 0.19; $by = $s * 0.16; $bw = $s * 0.62; $bh = $s * 0.50
    $bubble = New-RoundRect $bx $by $bw $bh ($s * 0.12)
    $white = [System.Drawing.Brushes]::White
    $g.FillPath($white, $bubble)
    $tail = New-Object System.Drawing.PointF[] 3
    $tail[0] = New-Object System.Drawing.PointF(($s * 0.36), ($s * 0.64))
    $tail[1] = New-Object System.Drawing.PointF(($s * 0.32), ($s * 0.84))
    $tail[2] = New-Object System.Drawing.PointF(($s * 0.52), ($s * 0.66))
    $g.FillPolygon($white, $tail)

    # exclamation mark
    $red = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 222, 46, 58))
    $sx = $s * 0.445; $sw = $s * 0.11
    $stem = New-RoundRect $sx ($s * 0.26) $sw ($s * 0.21) ($sw * 0.5)
    $g.FillPath($red, $stem)
    $g.FillEllipse($red, $sx, $s * 0.50, $sw, $sw)

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngList.Add($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $len = $pngList[$i].Length
    if ($s -ge 256) { $bw.Write([byte]0) } else { $bw.Write([byte]$s) }
    if ($s -ge 256) { $bw.Write([byte]0) } else { $bw.Write([byte]$s) }
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$len)
    $bw.Write([uint32]$offset)
    $offset += $len
}
foreach ($png in $pngList) { $bw.Write($png) }
$bw.Flush()
[System.IO.File]::WriteAllBytes($out, $ms.ToArray())
$bw.Dispose(); $ms.Dispose()
Write-Output "icon written: $out ($((Get-Item $out).Length) bytes)"
