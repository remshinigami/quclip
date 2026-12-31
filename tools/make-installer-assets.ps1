# Builds the blood-red installer artwork from the bare, transparent eye logo:
#   installer\wizard-side.png   606x1158 (202x386 @3x)  dark blood side panel with big bare eye + Poppins wordmark
#   installer\wizard-small.png  174x174  (58x58 @3x)    bare eye, no tile
#   installer\wizard-back.png   1192x864 (596x432 @2x)  dark page background with red glow + dot grid
param(
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot "asset-glow.ps1")

$root = Split-Path -Parent $PSScriptRoot
$eyePath = Join-Path $root "assets\eye_logo.png"
if (-not (Test-Path $eyePath)) { throw "Missing $eyePath - run tools\make-assets.ps1 first." }

if (-not $Version) {
    $csproj = Get-Content (Join-Path $root "Quclip.csproj") -Raw
    if ($csproj -match '<Version>([^<]+)</Version>') { $Version = $Matches[1] }
    else { $Version = "1.6.0" }
}

$outDir = Join-Path $root "installer"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$eye = [System.Drawing.Image]::FromFile($eyePath)
$attr = New-Object System.Drawing.Imaging.ImageAttributes
$attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)

# Bundled Poppins weights (SIL OFL) loaded privately; never falls back to Segoe UI.
$fontDir = Join-Path $root "assets\fonts"
$pfc = New-Object System.Drawing.Text.PrivateFontCollection
foreach ($fn in @("Poppins-Medium.ttf", "Poppins-SemiBold.ttf", "Poppins-ExtraBold.ttf", "Poppins-Black.ttf")) {
    $fp = Join-Path $fontDir $fn
    if (-not (Test-Path $fp)) { throw "Missing font: $fp" }
    $pfc.AddFontFile($fp)
}
$fontFamilies = @{}
foreach ($fam in $pfc.Families) { $fontFamilies[$fam.Name] = $fam }

function New-Poppins([string]$name, [float]$px) {
    if (-not $fontFamilies.ContainsKey($name)) { throw "Poppins family not found: $name (have: $($fontFamilies.Keys -join ', '))" }
    return New-Object System.Drawing.Font($fontFamilies[$name], $px, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
}

function Set-Hq($g) {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
}

function Draw-Eye($g, [float]$x, [float]$y, [float]$size) {
    $dest = New-Object System.Drawing.Rectangle([int][Math]::Round($x), [int][Math]::Round($y), [int][Math]::Round($size), [int][Math]::Round($size))
    $g.DrawImage($eye, $dest, 0, 0, $eye.Width, $eye.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
}

function Draw-TextAt($g, [string]$text, [string]$family, [float]$px, [string]$hex, [float]$x, [float]$y, [float]$w, [string]$align) {
    $font = New-Poppins $family $px
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($hex))
    $sf = [System.Drawing.StringFormat]::GenericTypographic.Clone()
    if ($align -eq "center") { $sf.Alignment = [System.Drawing.StringAlignment]::Center }
    elseif ($align -eq "far") { $sf.Alignment = [System.Drawing.StringAlignment]::Far }
    else { $sf.Alignment = [System.Drawing.StringAlignment]::Near }
    $rect = New-Object System.Drawing.RectangleF($x, $y, $w, 120)
    $g.DrawString($text, $font, $brush, $rect, $sf)
    $brush.Dispose(); $font.Dispose(); $sf.Dispose()
}

function Draw-Wordmark($g, [float]$centerX, [float]$y, [float]$px, [string]$align) {
    $font = New-Poppins "Poppins Black" $px
    $sf = [System.Drawing.StringFormat]::GenericTypographic.Clone()
    if ($align -eq "center") { $sf.Alignment = [System.Drawing.StringAlignment]::Center }
    $measureSf = [System.Drawing.StringFormat]::GenericTypographic.Clone()
    $wQu = $g.MeasureString("qu", $font, 5000, $measureSf).Width
    $wClip = $g.MeasureString("clip", $font, 5000, $measureSf).Width
    $start = if ($align -eq "center") { $centerX - ($wQu + $wClip) / 2.0 } else { $centerX }
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#FAFAFA"))
    $rect = New-Object System.Drawing.RectangleF(($start + $wQu), $y, ($wClip + 8), ($px * 1.25))
    $clipBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.ColorTranslator]::FromHtml("#FF4E5C"),
        [System.Drawing.ColorTranslator]::FromHtml("#A3161F"),
        [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors = [System.Drawing.Color[]]@(
        [System.Drawing.ColorTranslator]::FromHtml("#FF4E5C"),
        [System.Drawing.ColorTranslator]::FromHtml("#E52633"),
        [System.Drawing.ColorTranslator]::FromHtml("#A3161F"))
    $blend.Positions = [single[]]@(0.0, 0.5, 1.0)
    $clipBrush.InterpolationColors = $blend
    $g.DrawString("qu", $font, $white, (New-Object System.Drawing.PointF($start, $y)), $sf)
    $g.DrawString("clip", $font, $clipBrush, (New-Object System.Drawing.PointF(($start + $wQu), $y)), $sf)
    $white.Dispose(); $clipBrush.Dispose(); $font.Dispose(); $sf.Dispose(); $measureSf.Dispose()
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
    [System.Drawing.ColorTranslator]::FromHtml("#200A0E"),
    [System.Drawing.ColorTranslator]::FromHtml("#080304"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
$g.FillRectangle($bgBrush, $bgRect)
$bgBrush.Dispose()
$g.Dispose()

# smooth, dithered red glows (pixel coordinates; side is rendered at 3x)
Add-SmoothGlow $side 303 354 320 320 "#EF4444" 74
Add-SmoothGlow $side 460 1010 380 290 "#BE123C" 32
Add-SmoothGlow $side 90 120 270 210 "#DC2626" 38

$g = [System.Drawing.Graphics]::FromImage($side)
Set-Hq $g
$g.ScaleTransform($S, $S)

# top accent strip (red gradient)
$topRect = New-Object System.Drawing.RectangleF(0, 0, $W, 3)
$topBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $topRect,
    [System.Drawing.ColorTranslator]::FromHtml("#FF4E5C"),
    [System.Drawing.ColorTranslator]::FromHtml("#7F1D1D"),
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

# big bare eye (no square tile behind it)
Draw-Eye $g (($W - 164) / 2.0) 30 164

# two-tone wordmark "qu" white + "clip" red gradient
Draw-Wordmark $g ($W / 2.0) 200 37 "center"

Draw-TextAt $g "SCREEN RECORDER" "Poppins SemiBold" 8.4 "#F87171" 0 257 $W "center"

$divPen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#7F1D1D"), 1.0)
$divPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$divPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$g.DrawLine($divPen, 68, 281, 130, 281)
$divPen.Dispose()
$dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#EF4444"))
$g.FillEllipse($dotBrush, 99.5, 279.5, 3, 3)
$dotBrush.Dispose()

Draw-TextAt $g "Full screen + audio" "Poppins SemiBold" 8.3 "#E4E4E7" 0 293 $W "center"
Draw-TextAt $g "Last 2 / 5 min clips" "Poppins SemiBold" 8.3 "#E4E4E7" 0 309 $W "center"
Draw-TextAt $g "720p / 1080p  |  30 / 60 fps" "Poppins Medium" 8.0 "#A1A1AA" 0 325 $W "center"
Draw-TextAt $g ("v" + $Version + "  /  blood red edition") "Poppins Medium" 7.7 "#71717A" 0 358 $W "center"

$edgePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(220, 127, 29, 29), 0.8)
$g.DrawLine($edgePen, ($W - 0.4), 0, ($W - 0.4), $H)
$edgePen.Dispose()

$g.Dispose()
$sidePath = Join-Path $outDir "wizard-side.png"
$side.Save($sidePath, [System.Drawing.Imaging.ImageFormat]::Png)
$side.Dispose()
Write-Output "side: $sidePath"

# ---------------------------------------------------------------- small image (DIP 58 x 58 -> 174 x 174): bare eye only
$sw = 58; $S2 = 3
$small = New-Object System.Drawing.Bitmap(($sw * $S2), ($sw * $S2), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($small)
Set-Hq $g
$g.ScaleTransform($S2, $S2)
$g.Clear([System.Drawing.Color]::Transparent)
Draw-Eye $g 2 2 54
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
    [System.Drawing.ColorTranslator]::FromHtml("#12070A"),
    [System.Drawing.ColorTranslator]::FromHtml("#060304"),
    [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
$g.FillRectangle($bBrush, $bRect)
$bBrush.Dispose()
$g.Dispose()

# smooth, dithered red glows (pixel coordinates; page background is rendered at 2x)
Add-SmoothGlow $back 1120 40 560 440 "#DC2626" 44
Add-SmoothGlow $back 120 860 480 320 "#BE123C" 24
Add-SmoothGlow $back 320 0 380 220 "#991B1B" 22

$g = [System.Drawing.Graphics]::FromImage($back)
Set-Hq $g
$g.ScaleTransform(2, 2)

# Tailwind-style subtle dot grid
$dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(64, 153, 27, 27))
for ($yy = 12; $yy -lt 432; $yy += 24) {
    for ($xx = 12; $xx -lt 596; $xx += 24) {
        $g.FillEllipse($dotBrush, ($xx - 0.6), ($yy - 0.6), 1.2, 1.2)
    }
}
$dotBrush.Dispose()

# faint red vignette line at the top
$topLine = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(95, 190, 18, 60), 1.0)
$g.DrawLine($topLine, 0, 0.5, 596, 0.5)
$topLine.Dispose()

$g.Dispose()
$backPath = Join-Path $outDir "wizard-back.png"
$back.Save($backPath, [System.Drawing.Imaging.ImageFormat]::Png)
$back.Dispose()
Write-Output "back: $backPath"

$pfc.Dispose()
$attr.Dispose()
$eye.Dispose()
