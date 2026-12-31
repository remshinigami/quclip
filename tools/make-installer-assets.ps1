# Builds the blood-red / orange / black installer artwork from the eye tile:
#   installer\wizard-side.png   606x1158 (202x386 @3x)  dark blood side panel with big eye + wordmark
#   installer\wizard-small.png  174x174  (58x58 @3x)    rounded eye tile
#   installer\wizard-back.png   1192x864 (596x432 @2x)  dark page background with red glow + dot grid
param(
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot "asset-glow.ps1")

$root = Split-Path -Parent $PSScriptRoot
$tilePath = Join-Path $root "assets\eye_tile.png"
if (-not (Test-Path $tilePath)) { throw "Missing $tilePath - run tools\make-assets.ps1 first." }

if (-not $Version) {
    $csproj = Get-Content (Join-Path $root "Quclip.csproj") -Raw
    if ($csproj -match '<Version>([^<]+)</Version>') { $Version = $Matches[1] }
    else { $Version = "1.5.0" }
}

$outDir = Join-Path $root "installer"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$tile = [System.Drawing.Image]::FromFile($tilePath)
$attr = New-Object System.Drawing.Imaging.ImageAttributes
$attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)

function Set-Hq($g) {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
}

function Draw-Tile($g, [float]$x, [float]$y, [float]$size) {
    $dest = New-Object System.Drawing.Rectangle([int][Math]::Round($x), [int][Math]::Round($y), [int][Math]::Round($size), [int][Math]::Round($size))
    $g.DrawImage($tile, $dest, 0, 0, $tile.Width, $tile.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
}

function Draw-TextAt($g, [string]$text, [string]$family, [float]$px, [bool]$bold, [string]$hex, [float]$x, [float]$y, [float]$w, [string]$align) {
    $style = if ($bold) { [System.Drawing.FontStyle]::Bold } else { [System.Drawing.FontStyle]::Regular }
    $font = New-Object System.Drawing.Font($family, $px, $style, [System.Drawing.GraphicsUnit]::Pixel)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($hex))
    $sf = New-Object System.Drawing.StringFormat
    if ($align -eq "center") { $sf.Alignment = [System.Drawing.StringAlignment]::Center }
    elseif ($align -eq "far") { $sf.Alignment = [System.Drawing.StringAlignment]::Far }
    else { $sf.Alignment = [System.Drawing.StringAlignment]::Near }
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Near
    $rect = New-Object System.Drawing.RectangleF($x, $y, $w, 120)
    $g.DrawString($text, $font, $brush, $rect, $sf)
    $brush.Dispose(); $font.Dispose(); $sf.Dispose()
}

# ---------------------------------------------------------------- side panel (DIP 202 x 386)
$W = 202; $H = 386; $S = 3
$side = New-Object System.Drawing.Bitmap(($W * $S), ($H * $S), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($side)
Set-Hq $g
$g.ScaleTransform($S, $S)

$bgRect = New-Object System.Drawing.RectangleF(0, 0, $W, $H)
$bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $bgRect,
    [System.Drawing.ColorTranslator]::FromHtml("#1C0C0E"),
    [System.Drawing.ColorTranslator]::FromHtml("#070405"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
$g.FillRectangle($bgBrush, $bgRect)
$bgBrush.Dispose()
$g.Dispose()

# smooth, dithered glows (pixel coordinates; side is rendered at 3x)
Add-SmoothGlow $side 303 354 312 312 "#EF4444" 72
Add-SmoothGlow $side 450 990 360 270 "#F97316" 28
Add-SmoothGlow $side 90 120 270 210 "#DC2626" 36

$g = [System.Drawing.Graphics]::FromImage($side)
Set-Hq $g
$g.ScaleTransform($S, $S)

# top accent strip (orange -> red)
$topRect = New-Object System.Drawing.RectangleF(0, 0, $W, 3)
$topBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $topRect,
    [System.Drawing.ColorTranslator]::FromHtml("#F97316"),
    [System.Drawing.ColorTranslator]::FromHtml("#991B1B"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Horizontal)
$g.FillRectangle($topBrush, $topRect)
$topBrush.Dispose()

# subtle diagonal blood lines in the lower half
$linePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(12, 239, 68, 68), 0.8)
for ($i = 0; $i -lt 12; $i++) {
    $yy = 250 + $i * 16
    $g.DrawLine($linePen, 0, $yy, $W, $yy - 38)
}
$linePen.Dispose()

# big eye tile
Draw-Tile $g (($W - 164) / 2.0) 36 164

# two-tone wordmark "qu" white + "clip" orange
$fontBig = New-Object System.Drawing.Font("Segoe UI", 38, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$sf = [System.Drawing.StringFormat]::GenericTypographic.Clone()
$wQu = $g.MeasureString("qu", $fontBig, 5000, $sf).Width
$wClip = $g.MeasureString("clip", $fontBig, 5000, $sf).Width
$startX = [float](($W - ($wQu + $wClip)) / 2.0)
$whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#FAFAFA"))
$orangeBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#F97316"))
$g.DrawString("qu", $fontBig, $whiteBrush, (New-Object System.Drawing.PointF($startX, 201)), $sf)
$g.DrawString("clip", $fontBig, $orangeBrush, (New-Object System.Drawing.PointF(($startX + $wQu), 201)), $sf)
$whiteBrush.Dispose(); $orangeBrush.Dispose(); $fontBig.Dispose(); $sf.Dispose()

Draw-TextAt $g "SCREEN RECORDER" "Segoe UI" 9.5 $true "#FB923C" 0 254 $W "center"

$divPen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#7F1D1D"), 1.0)
$divPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$divPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawLine($divPen, 70, 280, 132, 280)
$divPen.Dispose()
$dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#F97316"))
$g.FillEllipse($dotBrush, 99.5, 278.5, 3, 3)
$dotBrush.Dispose()

Draw-TextAt $g "Full screen + audio" "Segoe UI" 9.4 $false "#E4E4E7" 0 294 $W "center"
Draw-TextAt $g "Last 2 / 5 min clips" "Segoe UI" 9.4 $false "#E4E4E7" 0 310 $W "center"
Draw-TextAt $g "720p / 1080p  |  30 / 60 fps" "Segoe UI" 8.3 $false "#A1A1AA" 0 326 $W "center"
Draw-TextAt $g ("v" + $Version + "  /  blood edition") "Segoe UI" 8.0 $false "#71717A" 0 360 $W "center"

$edgePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(220, 127, 29, 29), 0.8)
$g.DrawLine($edgePen, ($W - 0.4), 0, ($W - 0.4), $H)
$edgePen.Dispose()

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
Draw-Tile $g 3 3 52
$g.Dispose()
$smallPath = Join-Path $outDir "wizard-small.png"
$small.Save($smallPath, [System.Drawing.Imaging.ImageFormat]::Png)
$small.Dispose()
Write-Output "small: $smallPath"

# ---------------------------------------------------------------- page background (1192 x 864 @ 2x, DIP 596 x 432)
$bw = 1192; $bh = 864
$back = New-Object System.Drawing.Bitmap($bw, $bh, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($back)
Set-Hq $g
$g.ScaleTransform(2, 2)
$bRect = New-Object System.Drawing.RectangleF(0, 0, 596, 432)
$bBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $bRect,
    [System.Drawing.ColorTranslator]::FromHtml("#0E0709"),
    [System.Drawing.ColorTranslator]::FromHtml("#060405"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
$g.FillRectangle($bBrush, $bRect)
$bBrush.Dispose()
$g.Dispose()

# smooth, dithered glows (pixel coordinates; page background is rendered at 2x)
Add-SmoothGlow $back 1120 40 560 440 "#DC2626" 42
Add-SmoothGlow $back 120 860 480 320 "#F97316" 20

$g = [System.Drawing.Graphics]::FromImage($back)
Set-Hq $g
$g.ScaleTransform(2, 2)

# Tailwind-style subtle dot grid
$dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(64, 127, 29, 29))
for ($yy = 12; $yy -lt 432; $yy += 24) {
    for ($xx = 12; $xx -lt 596; $xx += 24) {
        $g.FillEllipse($dotBrush, ($xx - 0.6), ($yy - 0.6), 1.2, 1.2)
    }
}
$dotBrush.Dispose()

# faint red vignette line at the top
$topLine = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(90, 185, 28, 28), 1.0)
$g.DrawLine($topLine, 0, 0.5, 596, 0.5)
$topLine.Dispose()

$g.Dispose()
$backPath = Join-Path $outDir "wizard-back.png"
$back.Save($backPath, [System.Drawing.Imaging.ImageFormat]::Png)
$back.Dispose()
Write-Output "back: $backPath"

$attr.Dispose()
$tile.Dispose()
