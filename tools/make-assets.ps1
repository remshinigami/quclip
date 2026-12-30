# Builds the app assets from the source cat image:
#   assets\cat_logo.png  -> transparent, square, 256x256, used inside the UI
#   quclip.ico           -> transparent multi-size application icon (cat only, no background)
param(
    [string]$Source = ""
)

Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
if (-not $Source) {
    $Source = Join-Path $root "assets\cat_original.png"
}
if (-not (Test-Path $Source)) { throw "Source image not found: $Source" }

$assets = Join-Path $root "assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null

$srcBmp = New-Object System.Drawing.Bitmap($Source)

# --- 1. alpha bounding box (step 2 for speed)
$minX = $srcBmp.Width; $minY = $srcBmp.Height; $maxX = -1; $maxY = -1
for ($y = 0; $y -lt $srcBmp.Height; $y += 2) {
    for ($x = 0; $x -lt $srcBmp.Width; $x += 2) {
        if ($srcBmp.GetPixel($x, $y).A -gt 12) {
            if ($x -lt $minX) { $minX = $x }
            if ($x -gt $maxX) { $maxX = $x }
            if ($y -lt $minY) { $minY = $y }
            if ($y -gt $maxY) { $maxY = $y }
        }
    }
}
if ($maxX -lt 0) { throw "Source image has no opaque pixels." }
$bw = $maxX - $minX + 1
$bh = $maxY - $minY + 1
$pad = [int]([Math]::Max($bw, $bh) * 0.03)
$side = [Math]::Max($bw, $bh) + 2 * $pad
$srcRect = New-Object System.Drawing.RectangleF(
    [float]($minX - $pad - ($side - $bw) / 2),
    [float]($minY - $pad - ($side - $bh) / 2),
    [float]$side, [float]$side)
Write-Output "cat bbox: x=$minX..$maxX y=$minY..$maxY  side=$side"

function Set-HqGraphics($g) {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
}

function Draw-CatScaled($g, [float]$x, [float]$y, [float]$w, [float]$h) {
    $attr = New-Object System.Drawing.Imaging.ImageAttributes
    $attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
    $dest = New-Object System.Drawing.Rectangle([int][Math]::Round($x), [int][Math]::Round($y), [int][Math]::Round($w), [int][Math]::Round($h))
    $g.DrawImage($srcBmp, $dest, $srcRect.X, $srcRect.Y, $srcRect.Width, $srcRect.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
}

# --- 2. transparent square logo 256x256
$logoSize = 256
$logo = New-Object System.Drawing.Bitmap($logoSize, $logoSize, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($logo)
Set-HqGraphics $g
$g.Clear([System.Drawing.Color]::Transparent)
Draw-CatScaled $g 0 0 $logoSize $logoSize
$g.Dispose()
$logoPath = Join-Path $assets "cat_logo.png"
$logo.Save($logoPath, [System.Drawing.Imaging.ImageFormat]::Png)
$logo.Dispose()
Write-Output "logo: $logoPath"

# --- 3. application icon: cat only on transparent background, no tile
$iconSizes = 16, 24, 32, 48, 64, 128, 256
$frames = @()
foreach ($s in $iconSizes) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    Set-HqGraphics $g
    $g.Clear([System.Drawing.Color]::Transparent)
    $fill = [float]($s * 0.96)
    $off = [float](($s - $fill) / 2)
    Draw-CatScaled $g $off $off $fill $fill
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += , @($s, $ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

$outIcon = Join-Path $root "quclip.ico"
$fs = [System.IO.File]::Create($outIcon)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $s = $f[0]
    $data = $f[1]
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($f in $frames) { $bw.Write([byte[]]$f[1]) }
$bw.Dispose()
$fs.Dispose()
$srcBmp.Dispose()
Write-Output "icon: $outIcon"
