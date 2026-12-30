# Builds the creamy paper installer artwork from the app logo and paper tile:
#   installer\wizard-side.png   606x1158 (202x386 @3x)  cream paper panel with cat + wordmark
#   installer\wizard-small.png  174x174  (58x58 @3x)    rounded cream tile with cat
#   installer\wizard-back.png   1192x864 (596x432 @2x)  tiled cream paper page background
param(
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$catPath = Join-Path $root "assets\cat_logo.png"
$paperPath = Join-Path $root "assets\paper_tile.png"
if (-not (Test-Path $catPath)) { throw "Missing $catPath - run tools\make-assets.ps1 first." }
if (-not (Test-Path $paperPath)) { throw "Missing $paperPath" }

if (-not $Version) {
    $csproj = Get-Content (Join-Path $root "Quclip.csproj") -Raw
    if ($csproj -match '<Version>([^<]+)</Version>') { $Version = $Matches[1] }
    else { $Version = "1.4.0" }
}

$outDir = Join-Path $root "installer"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$cat = [System.Drawing.Image]::FromFile($catPath)
$paper = [System.Drawing.Image]::FromFile($paperPath)
$attr = New-Object System.Drawing.Imaging.ImageAttributes
$attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)

function Set-Hq($g) {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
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

function Fill-Paper($g, [float]$w, [float]$h, [float]$tileW, [float]$tileH) {
    for ($ty = 0.0; $ty -lt $h; $ty += $tileH) {
        for ($tx = 0.0; $tx -lt $w; $tx += $tileW) {
            $dest = New-Object System.Drawing.Rectangle([int]$tx, [int]$ty, [int]$tileW, [int]$tileH)
            $g.DrawImage($paper, $dest, 0, 0, $paper.Width, $paper.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
        }
    }
}

function Draw-Cat($g, [float]$cx, [float]$cy, [float]$size) {
    $dest = New-Object System.Drawing.Rectangle([int][Math]::Round($cx - $size / 2), [int][Math]::Round($cy - $size / 2), [int][Math]::Round($size), [int][Math]::Round($size))
    $g.DrawImage($cat, $dest, 0, 0, $cat.Width, $cat.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
}

function Draw-Text($g, [string]$text, [string]$family, [float]$px, [bool]$bold, [string]$hex, [int]$alpha, [float]$y, [float]$w) {
    $style = if ($bold) { [System.Drawing.FontStyle]::Bold } else { [System.Drawing.FontStyle]::Regular }
    $font = New-Object System.Drawing.Font($family, $px, $style, [System.Drawing.GraphicsUnit]::Pixel)
    $c = [System.Drawing.ColorTranslator]::FromHtml($hex)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb($alpha, $c.R, $c.G, $c.B))
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Near
    $rect = New-Object System.Drawing.RectangleF(0, $y, $w, 200)
    $g.DrawString($text, $font, $brush, $rect, $sf)
    $brush.Dispose(); $font.Dispose(); $sf.Dispose()
}

# ---------------------------------------------------------------- side panel (DIP 202 x 386)
$W = 202; $H = 386; $S = 3
$side = New-Object System.Drawing.Bitmap(($W * $S), ($H * $S), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($side)
Set-Hq $g
$g.ScaleTransform($S, $S)

Fill-Paper $g $W $H 190 190
$tint = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(26, 198, 189, 172))
$g.FillRectangle($tint, 0, 0, $W, $H)
$tint.Dispose()

# subtle right edge line that separates the paper panel from the page
$edge = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(150, 139, 132, 119), 1.0)
$g.DrawLine($edge, ($W - 0.5), 0, ($W - 0.5), $H)
$edge.Dispose()

# rounded app tile with the cat
$tilePath = Get-RoundedPath 29 44 144 144 32
$tileBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.RectangleF(29, 44, 144, 144)),
    [System.Drawing.ColorTranslator]::FromHtml("#FCF8F0"),
    [System.Drawing.ColorTranslator]::FromHtml("#EAE0CD"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
$g.FillPath($tileBrush, $tilePath)
$tileBrush.Dispose()
$tilePen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#A69E90"), 1.2)
$g.DrawPath($tilePen, $tilePath)
$tilePen.Dispose(); $tilePath.Dispose()
Draw-Cat $g 101 115 114

Draw-Text $g "quclip" "Georgia" 35 $true "#2F2C27" 255 202 $W
Draw-Text $g "screen recorder" "Segoe UI" 10.5 $false "#7A746A" 255 247 $W

$pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(150, 156, 148, 133), 1.0)
$pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawLine($pen, 76, 274, 126, 274)
$pen.Dispose()

Draw-Text $g "Full screen + audio" "Segoe UI" 9.6 $false "#4E4941" 255 284 $W
Draw-Text $g "Last 2 / 5 min clips" "Segoe UI" 9.6 $false "#4E4941" 255 300 $W
Draw-Text $g "720p / 1080p  |  30 / 60 fps" "Segoe UI" 8.4 $false "#7A746A" 255 317 $W

Draw-Text $g ("v" + $Version) "Segoe UI" 8.4 $false "#8B8477" 255 356 $W
$g.Dispose()
$sidePath = Join-Path $outDir "wizard-side.png"
$side.Save($sidePath, [System.Drawing.Imaging.ImageFormat]::Png)
$side.Dispose()
Write-Output "side: $sidePath"

# ---------------------------------------------------------------- small image (DIP 58 x 58 -> 174 x 174)
$sw = 58; $S2 = 3
$small = New-Object System.Drawing.Bitmap(($sw * $S2), ($sw * $S2), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($small)
Set-Hq $g
$g.ScaleTransform($S2, $S2)
$g.Clear([System.Drawing.Color]::Transparent)

$m = 3.0; $tile = $sw - 2 * $m; $rad = 12.5
$path = Get-RoundedPath $m $m $tile $tile $rad
$tileBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.RectangleF($m, $m, $tile, $tile)),
    [System.Drawing.ColorTranslator]::FromHtml("#FCF8F0"),
    [System.Drawing.ColorTranslator]::FromHtml("#E8DECA"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
$g.FillPath($tileBrush, $path)
$tileBrush.Dispose()
$tilePen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#8B8477"), 1.4)
$g.DrawPath($tilePen, $path)
$tilePen.Dispose()
Draw-Cat $g ($sw / 2.0) ($sw / 2.0) 40.5
$path.Dispose()

$g.Dispose()
$smallPath = Join-Path $outDir "wizard-small.png"
$small.Save($smallPath, [System.Drawing.Imaging.ImageFormat]::Png)
$small.Dispose()
Write-Output "small: $smallPath"

# ---------------------------------------------------------------- page background (1192 x 864 @ 2x)
$bw = 1192; $bh = 864
$back = New-Object System.Drawing.Bitmap($bw, $bh, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($back)
Set-Hq $g
$g.Clear([System.Drawing.ColorTranslator]::FromHtml("#F3EDDF"))
Fill-Paper $g $bw $bh 512 512
$g.Dispose()
$backPath = Join-Path $outDir "wizard-back.png"
$back.Save($backPath, [System.Drawing.Imaging.ImageFormat]::Png)
$back.Dispose()
Write-Output "back: $backPath"

$attr.Dispose()
$paper.Dispose()
$cat.Dispose()
