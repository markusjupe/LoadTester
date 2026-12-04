# Generates the Load Tester logo (PNG) and a multi-size Windows icon (ICO).
# Run: pwsh ./tools/make-logo.ps1   (writes into ../Assets)
param([string]$OutDir = (Join-Path $PSScriptRoot '..\Assets'))
Add-Type -AssemblyName System.Drawing
$OutDir = (New-Item -ItemType Directory -Force -Path $OutDir).FullName

function Get-RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-LogoBitmap([int]$size) {
    # Design on a 512 grid and scale: rounded dark tile, 240-degree gauge with a blue-to-aqua value arc, needle and hub.
    $k = $size / 512.0
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $bgPath = Get-RoundRect 0 0 $size $size ([single](112 * $k))
    $bgBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new(0, 0), [System.Drawing.PointF]::new(0, $size),
        [System.Drawing.Color]::FromArgb(255, 34, 34, 32), [System.Drawing.Color]::FromArgb(255, 13, 13, 13))
    $g.FillPath($bgBrush, $bgPath)

    $cx = 256 * $k; $cy = 296 * $k; $r = 168 * $k; $thick = 50 * $k
    $rect = [System.Drawing.RectangleF]::new($cx - $r, $cy - $r, 2 * $r, 2 * $r)

    # Track (the full 240-degree scale)
    $track = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(255, 44, 44, 42), [single]$thick)
    $track.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $track.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($track, $rect, 150, 240)

    # Value arc, 72% of the scale, blue (#3987e5) to aqua (#199e70) from the dataviz palette
    $grad = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new(56 * $k, 0), [System.Drawing.PointF]::new(456 * $k, 0),
        [System.Drawing.Color]::FromArgb(255, 57, 135, 229), [System.Drawing.Color]::FromArgb(255, 25, 158, 112))
    $val = [System.Drawing.Pen]::new($grad, [single]$thick)
    $val.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $val.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($val, $rect, 150, [single](240 * 0.72))

    # Needle pointing at the value
    $angle = (150 + 240 * 0.72) * [math]::PI / 180
    $tipR = 0.74 * $r
    $tip = [System.Drawing.PointF]::new([single]($cx + $tipR * [math]::Cos($angle)), [single]($cy + $tipR * [math]::Sin($angle)))
    $needle = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(255, 240, 239, 236), [single](22 * $k))
    $needle.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $needle.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($needle, [single]$cx, [single]$cy, $tip.X, $tip.Y)

    # Hub
    $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 240, 239, 236))
    $dark = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 26, 26, 25))
    $g.FillEllipse($white, [single]($cx - 34 * $k), [single]($cy - 34 * $k), [single](68 * $k), [single](68 * $k))
    $g.FillEllipse($dark, [single]($cx - 13 * $k), [single]($cy - 13 * $k), [single](26 * $k), [single](26 * $k))

    $g.Dispose()
    return $bmp
}

# Large PNG for previews and the README
$hero = New-LogoBitmap 512
$hero.Save((Join-Path $OutDir 'logo.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$hero.Dispose()

# Multi-size ICO: each entry is a PNG (supported by Windows Vista and later)
$images = foreach ($s in 16, 24, 32, 48, 64, 128, 256) {
    $b = New-LogoBitmap $s
    $ms = [System.IO.MemoryStream]::new()
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $b.Dispose()
    [pscustomobject]@{ Size = $s; Bytes = $ms.ToArray() }
}

$fs = [System.IO.File]::Create((Join-Path $OutDir 'app.ico'))
$bw = [System.IO.BinaryWriter]::new($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($i in $images) {
    $dim = if ($i.Size -ge 256) { 0 } else { $i.Size }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$i.Bytes.Length); $bw.Write([uint32]$offset)
    $offset += $i.Bytes.Length
}
foreach ($i in $images) { $bw.Write([byte[]]$i.Bytes) }
$bw.Close(); $fs.Close()

"Wrote " + (Join-Path $OutDir 'logo.png') + " and " + (Join-Path $OutDir 'app.ico')
