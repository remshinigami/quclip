# Builds the app assets from the blood-eye source image:
#   assets\eye_logo.png  -> square 512x512 crop used as the logo source
#   assets\eye_tile.png  -> rounded blood-black tile with orange/red rim, used in the UI
#   quclip.ico           -> multi-size rounded bloody-eye tile icon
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

function Get-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

$attr = New-Object System.Drawing.Imaging.ImageAttributes
$attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)

# --- 1. square blood-eye logo (center-cropped 1024x1024 -> 512x512)
$cropSide = [Math]::Min($srcBmp.Width, $srcBmp.Height)
$cropX = [int](($srcBmp.Width - $cropSide) / 2)
$cropY = [int](($srcBmp.Height - $cropSide) / 2)
$logoSize = 512
$logo = New-Object System.Drawing.Bitmap($logoSize, $logoSize, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($logo)
Set-HqGraphics $g
$g.Clear([System.Drawing.Color]::Black)
$g.DrawImage($srcBmp, (New-Object System.Drawing.Rectangle(0, 0, $logoSize, $logoSize)),
    $cropX, $cropY, $cropSide, $cropSide, [System.Drawing.GraphicsUnit]::Pixel, $attr)
$g.Dispose()
$logoPath = Join-Path $assets "eye_logo.png"
$logo.Save($logoPath, [System.Drawing.Imaging.ImageFormat]::Png)
Write-Output "logo: $logoPath ($cropSide crop from $($srcBmp.Width)x$($srcBmp.Height))"

# --- 2. rounded blood tile with orange/red rim, 512x512 transparent outside
$tileSize = 512
$margin = [float]8
$tileLen = $tileSize - 2 * $margin
$tileRadius = [float]112
$tile = New-Object System.Drawing.Bitmap($tileSize, $tileSize, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($tile)
Set-HqGraphics $g
$g.Clear([System.Drawing.Color]::Transparent)
$tilePath = Get-RoundedPath $margin $margin $tileLen $tileLen $tileRadius
$clipState = $g.Save()
$g.SetClip($tilePath)
$bgRect = New-Object System.Drawing.RectangleF($margin, $margin, $tileLen, $tileLen)
$bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $bgRect,
    [System.Drawing.ColorTranslator]::FromHtml("#1A0A0B"),
    [System.Drawing.ColorTranslator]::FromHtml("#030202"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
$g.FillRectangle($bgBrush, $bgRect)
$bgBrush.Dispose()
$g.DrawImage($logo, (New-Object System.Drawing.Rectangle([int]$margin, [int]$margin, [int]$tileLen, [int]$tileLen)),
    0, 0, $logo.Width, $logo.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
$g.Restore($clipState)

$rimRect = New-Object System.Drawing.RectangleF($margin, $margin, $tileLen, $tileLen)
$rimBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $rimRect,
    [System.Drawing.ColorTranslator]::FromHtml("#FDBA74"),
    [System.Drawing.ColorTranslator]::FromHtml("#DC2626"),
    [System.Drawing.Drawing2D.LinearGradientMode]::ForwardDiagonal)
$rimPen = New-Object System.Drawing.Pen($rimBrush, [float]12)
$g.DrawPath($rimPen, $tilePath)
$rimPen.Dispose()
$rimBrush.Dispose()

$innerPath = Get-RoundedPath ($margin + 10) ($margin + 10) ($tileLen - 20) ($tileLen - 20) ($tileRadius - 9)
$innerPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(80, 254, 202, 202), [float]3)
$g.DrawPath($innerPen, $innerPath)
$innerPen.Dispose()
$innerPath.Dispose()
$tilePath.Dispose()
$g.Dispose()

$tilePathOut = Join-Path $assets "eye_tile.png"
$tile.Save($tilePathOut, [System.Drawing.Imaging.ImageFormat]::Png)
Write-Output "tile: $tilePathOut"

# --- 3. application icon: multi-size .ico from the rounded tile
$iconSizes = 16, 24, 32, 48, 64, 128, 256
$frames = @()
foreach ($s in $iconSizes) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    Set-HqGraphics $g
    $g.Clear([System.Drawing.Color]::Transparent)
    $dest = New-Object System.Drawing.Rectangle(0, 0, $s, $s)
    $g.DrawImage($tile, $dest, 0, 0, $tile.Width, $tile.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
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
$tile.Dispose()
$logo.Dispose()
$attr.Dispose()
$srcBmp.Dispose()
Write-Output "icon: $outIcon ($($frames.Count) frames)"
