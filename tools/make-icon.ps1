Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$outDir = Join-Path $root '..\assets'
if (!(Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }

function New-RoundedPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()

foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $rect = New-Object System.Drawing.RectangleF(0, 0, $s, $s)
    $radius = [single]($s * 0.22)
    $bg = New-RoundedPath 0 0 $s $s $radius
    $c1 = [System.Drawing.Color]::FromArgb(255, 91, 141, 239)
    $c2 = [System.Drawing.Color]::FromArgb(255, 124, 105, 240)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, $c1, $c2, 45)
    $g.FillPath($grad, $bg)

    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $lineBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 138, 154, 190))

    $bw = [single]($s * 0.60)
    $bh = [single]($s * 0.56)
    $bx = [single](($s - $bw) / 2)
    $by = [single]($s * 0.28)
    $board = New-RoundedPath $bx $by $bw $bh ([single]($s * 0.08))
    $g.FillPath($white, $board)

    $tw = [single]($s * 0.32)
    $th = [single]($s * 0.14)
    $tx = [single](($s - $tw) / 2)
    $ty = [single]($s * 0.19)
    $tab = New-RoundedPath $tx $ty $tw $th ([single]($s * 0.06))
    $g.FillPath($white, $tab)

    $iw = [single]($s * 0.18)
    $ih = [single]($s * 0.06)
    $ix = [single](($s - $iw) / 2)
    $iy = [single]($s * 0.23)
    $inner = New-RoundedPath $ix $iy $iw $ih ([single]($s * 0.03))
    $g.FillPath($lineBrush, $inner)

    $lw = [single]($s * 0.34)
    $lh = [single]([Math]::Max(1, $s * 0.055))
    $lx = [single](($s - $lw) / 2)
    foreach ($ly in @(($s * 0.43), ($s * 0.55), ($s * 0.67))) {
        $line = New-RoundedPath $lx ([single]$ly) $lw $lh ([single]($lh / 2))
        $g.FillPath($lineBrush, $line)
        $line.Dispose()
    }

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += , $ms.ToArray()

    $ms.Dispose()
    $grad.Dispose()
    $bg.Dispose()
    $board.Dispose()
    $tab.Dispose()
    $inner.Dispose()
    $white.Dispose()
    $lineBrush.Dispose()
    $g.Dispose()
    $bmp.Dispose()
}

$icoPath = Join-Path $outDir 'app.ico'
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$frames.Count)

$offset = 6 + (16 * $frames.Count)
for ($i = 0; $i -lt $frames.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]0)
    $bw.Write([Byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$frames[$i].Length)
    $bw.Write([UInt32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $bw.Write($f) }
$bw.Flush()
$bw.Close()
$fs.Close()

Write-Host "Icon written to $icoPath"
