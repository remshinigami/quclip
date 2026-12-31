# Builds the eye-only app assets from the blood-eye source image:
#   assets\eye_logo.png  -> transparent 512x512 eye-only logo (no square/tile behind it)
#   quclip.ico           -> multi-size transparent eye-only icon
param(
    [string]$Source = ""
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
if (-not $Source) {
    $Source = Join-Path $root "assets\eye_original.png"
}
if (-not (Test-Path $Source)) { throw "Source image not found: $Source" }

$assets = Join-Path $root "assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null

$srcBmp = New-Object System.Drawing.Bitmap($Source)

function Set-HqGraphics($g) {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
}

$attr = New-Object System.Drawing.Imaging.ImageAttributes
$attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)

# --- 1. transparent eye-only logo, centered in a square with a little breathing room
# Eyeball center in the source is (766, 510); it is ~1032x1016 px in a 1536x1024 image.
$canvasSize = 1088
$eyeCx = 766.0
$eyeCy = 510.0
$center = $canvasSize / 2.0

$padded = New-Object System.Drawing.Bitmap($canvasSize, $canvasSize, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($padded)
Set-HqGraphics $g
$g.Clear([System.Drawing.Color]::Transparent)
$g.DrawImage($srcBmp, [int][Math]::Round($center - $eyeCx), [int][Math]::Round($center - $eyeCy), $srcBmp.Width, $srcBmp.Height)
$g.Dispose()

$logoSize = 512
$logo = New-Object System.Drawing.Bitmap($logoSize, $logoSize, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($logo)
Set-HqGraphics $g
$g.Clear([System.Drawing.Color]::Transparent)
$g.DrawImage($padded, (New-Object System.Drawing.Rectangle(0, 0, $logoSize, $logoSize)),
    0, 0, $canvasSize, $canvasSize, [System.Drawing.GraphicsUnit]::Pixel, $attr)
$g.Dispose()
$logoPath = Join-Path $assets "eye_logo.png"
$logo.Save($logoPath, [System.Drawing.Imaging.ImageFormat]::Png)
Write-Output "logo: $logoPath (transparent eye-only, $logoSize x $logoSize)"

# --- 2. application icon: multi-size .ico from the transparent eye logo
$iconSizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$frames = @()
foreach ($s in $iconSizes) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    Set-HqGraphics $g
    $g.Clear([System.Drawing.Color]::Transparent)
    $dest = New-Object System.Drawing.Rectangle(0, 0, $s, $s)
    $g.DrawImage($logo, $dest, 0, 0, $logo.Width, $logo.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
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
$logo.Dispose()
$padded.Dispose()
$attr.Dispose()
$srcBmp.Dispose()
Write-Output "icon: $outIcon ($($frames.Count) frames, transparent eye-only)"
