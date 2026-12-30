# Builds the installer artwork (Inno Setup wizard images) from the cat logo:
#   installer\wizard-side.png   606x1158 (202x386 @3x)  dark clay panel with cat + wordmark
#   installer\wizard-small.png  174x174  (58x58 @3x)    rounded blue clay tile with cat
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$catPath = Join-Path $root "assets\cat_logo.png"
if (-not (Test-Path $catPath)) { throw "Missing $catPath - run tools\make-assets.ps1 first." }
$outDir = Join-Path $root "installer"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$cat = [System.Drawing.Image]::FromFile($catPath)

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

function Fill-Radial($g, [float]$cx, [float]$cy, [float]$w, [float]$h, [string]$hex, [int]$aCenter, [int]$aEdge) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddEllipse($cx - $w / 2, $cy - $h / 2, $w, $h)
    $brush = New-Object System.Drawing.Drawing2D.PathGradientBrush($path)
    $brush.CenterPoint = New-Object System.Drawing.PointF($cx, $cy)
    $c = [System.Drawing.ColorTranslator]::FromHtml($hex)
    $brush.CenterColor = [System.Drawing.Color]::FromArgb($aCenter, $c.R, $c.G, $c.B)
    $brush.SurroundColors = [System.Drawing.Color[]]@([System.Drawing.Color]::FromArgb($aEdge, $c.R, $c.G, $c.B))
    $g.FillPath($brush, $path)
    $brush.Dispose()
    $path.Dispose()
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

$bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.RectangleF(0, 0, $W, $H)),
    [System.Drawing.ColorTranslator]::FromHtml("#2F3F57"),
    [System.Drawing.ColorTranslator]::FromHtml("#141C28"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
$g.FillRectangle($bg, 0, 0, $W, $H)
$bg.Dispose()

Fill-Radial $g 101 150 300 260 "#F0F6FC" 44 0
Fill-Radial $g 101 400 300 250 "#3B8EF5" 70 0

# cat with milky halo
Fill-Radial $g 101 112 148 148 "#F0F6FC" 78 0
$catSize = 128.0
$dest = New-Object System.Drawing.Rectangle([int](101 - $catSize / 2), [int](112 - $catSize / 2), [int]$catSize, [int]$catSize)
$attr = New-Object System.Drawing.Imaging.ImageAttributes
$attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
$g.DrawImage($cat, $dest, 0, 0, $cat.Width, $cat.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
$attr.Dispose()

Draw-Text $g "quclip" "Segoe UI" 31 $true "#F0F6FC" 255 186 $W
Draw-Text $g "Clip recorder" "Segoe UI" 10.5 $false "#A7B8CE" 255 228 $W

# divider
$pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(64, 240, 246, 252), 1.4)
$pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawLine($pen, 71, 255, 131, 255)
$pen.Dispose()

Draw-Text $g "Full screen + audio" "Segoe UI" 10 $false "#B4C4D9" 255 268 $W
Draw-Text $g "720p / 1080p  |  30 / 60 fps" "Segoe UI" 8.6 $false "#8093AD" 255 287 $W

Draw-Text $g "v1.1.0" "Segoe UI" 8 $false "#64778F" 255 354 $W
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

$m = 3.0; $tile = $sw - 2 * $m; $rad = 15.0
$path = Get-RoundedPath $m $m $tile $tile $rad
$tileBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.RectangleF($m, $m, $tile, $tile)),
    [System.Drawing.ColorTranslator]::FromHtml("#88CCFF"),
    [System.Drawing.ColorTranslator]::FromHtml("#388BFD"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
$g.FillPath($tileBrush, $path)
$tileBrush.Dispose()

$catSize = 44.0
$pos = [int](($sw - $catSize) / 2)
$dest = [System.Drawing.Rectangle]::new($pos, ($pos - 1), [int]$catSize, [int]$catSize)
$attr = New-Object System.Drawing.Imaging.ImageAttributes
$attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
$g.DrawImage($cat, $dest, 0, 0, $cat.Width, $cat.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
$attr.Dispose()

$gloss = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(96, 255, 255, 255), 1.2)
$inset = 4.1
$glossPath = Get-RoundedPath $inset $inset ($sw - 2 * $inset) ($sw - 2 * $inset) ($rad - 1.1)
$g.DrawPath($gloss, $glossPath)
$gloss.Dispose(); $glossPath.Dispose(); $path.Dispose()

$g.Dispose()
$smallPath = Join-Path $outDir "wizard-small.png"
$small.Save($smallPath, [System.Drawing.Imaging.ImageFormat]::Png)
$small.Dispose()
$cat.Dispose()
Write-Output "small: $smallPath"

