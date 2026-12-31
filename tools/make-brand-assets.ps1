# Builds the red-only GitHub/README artwork with the bare eye + Poppins typography:
#   docs\banner.png          1280x400 transparent rounded hero banner for the README
#   docs\social-preview.png  1280x640 social preview / share card
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot "asset-glow.ps1")

$root = Split-Path -Parent $PSScriptRoot
$eye = [System.Drawing.Image]::FromFile((Join-Path $root "assets\eye_logo.png"))
$outDir = Join-Path $root "docs"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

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

function Fill-DotGrid($g, [float]$x, [float]$y, [float]$w, [float]$h, [float]$step) {
    $dot = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(38, 239, 68, 68))
    for ($yy = $y + 12; $yy -lt ($y + $h); $yy += $step) {
        for ($xx = $x + 12; $xx -lt ($x + $w); $xx += $step) {
            $g.FillEllipse($dot, ($xx - 0.7), ($yy - 0.7), 1.4, 1.4)
        }
    }
    $dot.Dispose()
}

function Draw-Eye($g, [float]$x, [float]$y, [float]$size) {
    $dest = New-Object System.Drawing.Rectangle([int][Math]::Round($x), [int][Math]::Round($y), [int][Math]::Round($size), [int][Math]::Round($size))
    $g.DrawImage($eye, $dest, 0, 0, $eye.Width, $eye.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
}

function Draw-Text($g, [string]$text, [string]$family, [float]$px, [string]$hex, [float]$x, [float]$y, [float]$w, [string]$align) {
    $font = New-Poppins $family $px
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($hex))
    $sf = [System.Drawing.StringFormat]::GenericTypographic.Clone()
    if ($align -eq "center") { $sf.Alignment = [System.Drawing.StringAlignment]::Center }
    elseif ($align -eq "far") { $sf.Alignment = [System.Drawing.StringAlignment]::Far }
    else { $sf.Alignment = [System.Drawing.StringAlignment]::Near }
    $rect = New-Object System.Drawing.RectangleF($x, $y, $w, 300)
    $g.DrawString($text, $font, $brush, $rect, $sf)
    $brush.Dispose(); $font.Dispose(); $sf.Dispose()
}

function Draw-TwoToneTitle($g, [float]$xOrCenter, [float]$y, [float]$px, [string]$align) {
    $font = New-Poppins "Poppins Black" $px
    $sf = [System.Drawing.StringFormat]::GenericTypographic.Clone()
    if ($align -eq "center") { $sf.Alignment = [System.Drawing.StringAlignment]::Center }
    $measureSf = [System.Drawing.StringFormat]::GenericTypographic.Clone()
    $wQu = $g.MeasureString("qu", $font, 5000, $measureSf).Width
    $wClip = $g.MeasureString("clip", $font, 5000, $measureSf).Width
    $start = if ($align -eq "center") { $xOrCenter - ($wQu + $wClip) / 2.0 } else { $xOrCenter }
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#FAFAFA"))
    $rect = New-Object System.Drawing.RectangleF(($start + $wQu), $y, ($wClip + 12), ($px * 1.25))
    $clipBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.ColorTranslator]::FromHtml("#FF4E5C"),
        [System.Drawing.ColorTranslator]::FromHtml("#991B1B"),
        [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors = [System.Drawing.Color[]]@(
        [System.Drawing.ColorTranslator]::FromHtml("#FF4E5C"),
        [System.Drawing.ColorTranslator]::FromHtml("#E52633"),
        [System.Drawing.ColorTranslator]::FromHtml("#991B1B"))
    $blend.Positions = [single[]]@(0.0, 0.45, 1.0)
    $clipBrush.InterpolationColors = $blend
    $g.DrawString("qu", $font, $white, (New-Object System.Drawing.PointF($start, $y)), $sf)
    $g.DrawString("clip", $font, $clipBrush, (New-Object System.Drawing.PointF(($start + $wQu), $y)), $sf)
    $white.Dispose(); $clipBrush.Dispose(); $font.Dispose(); $sf.Dispose(); $measureSf.Dispose()
}

function Measure-PillWidth($g, [string]$text, [float]$fontPx) {
    $font = New-Poppins "Poppins SemiBold" $fontPx
    $sf = [System.Drawing.StringFormat]::GenericTypographic.Clone()
    $tw = $g.MeasureString($text, $font, 3000, $sf).Width
    $font.Dispose(); $sf.Dispose()
    return [float][Math]::Round($tw + 32)
}

function Draw-Pill($g, [float]$x, [float]$y, [float]$h, [float]$w, [string]$text, [bool]$accent, [float]$fontPx) {
    $path = Get-RoundedPath $x $y $w $h ($h / 2.0)
    if ($accent) {
        # raised 3D red pill: dark base + top-lit red face + subtle top gloss
        $basePath = Get-RoundedPath $x ($y + 2.5) $w $h ($h / 2.0)
        $baseBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#4A0A10"))
        $g.FillPath($baseBrush, $basePath)
        $baseBrush.Dispose(); $basePath.Dispose()
        $rect = New-Object System.Drawing.RectangleF($x, $y, $w, $h)
        $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            $rect,
            [System.Drawing.ColorTranslator]::FromHtml("#FF4E5C"),
            [System.Drawing.ColorTranslator]::FromHtml("#991B1B"),
            [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
        $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
        $blend.Colors = [System.Drawing.Color[]]@(
            [System.Drawing.ColorTranslator]::FromHtml("#FF4E5C"),
            [System.Drawing.ColorTranslator]::FromHtml("#E52633"),
            [System.Drawing.ColorTranslator]::FromHtml("#991B1B"))
        $blend.Positions = [single[]]@(0.0, 0.4, 1.0)
        $brush.InterpolationColors = $blend
        $g.FillPath($brush, $path)
        $brush.Dispose()
        $glossRect = New-Object System.Drawing.RectangleF(($x + 1), ($y + 1), ($w - 2), ($h * 0.50))
        $glossBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            $glossRect,
            [System.Drawing.Color]::FromArgb(46, 255, 255, 255),
            [System.Drawing.Color]::FromArgb(0, 255, 255, 255),
            [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
        $g.FillPath($glossBrush, $path)
        $glossBrush.Dispose(); $glossRect = $null
        $pen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#FF8591"), 1.3)
        $g.DrawPath($pen, $path)
        $pen.Dispose()
        $textColor = "#FAFAFA"
    } else {
        $basePath = Get-RoundedPath $x ($y + 2.5) $w $h ($h / 2.0)
        $baseBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#0B0305"))
        $g.FillPath($baseBrush, $basePath)
        $baseBrush.Dispose(); $basePath.Dispose()
        $rect = New-Object System.Drawing.RectangleF($x, $y, $w, $h)
        $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            $rect,
            [System.Drawing.ColorTranslator]::FromHtml("#341419"),
            [System.Drawing.ColorTranslator]::FromHtml("#19080B"),
            [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
        $g.FillPath($brush, $path)
        $brush.Dispose()
        $pen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#7F1D1D"), 1.3)
        $g.DrawPath($pen, $path)
        $pen.Dispose()
        $textColor = "#E4E4E7"
    }
    $path.Dispose()
    $font = New-Poppins "Poppins SemiBold" $fontPx
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($textColor))
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $sf.FormatFlags = [System.Drawing.StringFormatFlags]::NoWrap
    $rect = New-Object System.Drawing.RectangleF($x, ($y - 1.2), $w, $h)
    $g.DrawString($text, $font, $brush, $rect, $sf)
    $brush.Dispose(); $font.Dispose(); $sf.Dispose()
}

# ---------------------------------------------------------------- README banner (transparent rounded card)
$bw = 1280; $bh = 400; $margin = 8
$banner = New-Object System.Drawing.Bitmap($bw, $bh, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($banner)
Set-Hq $g
$g.Clear([System.Drawing.Color]::Transparent)

$card = Get-RoundedPath $margin $margin ($bw - 2 * $margin) ($bh - 2 * $margin) 34
$cardState = $g.Save()
$g.SetClip($card)
$cardRect = New-Object System.Drawing.RectangleF($margin, $margin, ($bw - 2 * $margin), ($bh - 2 * $margin))
$cardBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $cardRect,
    [System.Drawing.ColorTranslator]::FromHtml("#220A0F"),
    [System.Drawing.ColorTranslator]::FromHtml("#060304"),
    [System.Drawing.Drawing2D.LinearGradientMode]::ForwardDiagonal)
$g.FillRectangle($cardBrush, $cardRect)
$cardBrush.Dispose()
Fill-DotGrid $g $margin $margin ($bw - 2 * $margin) ($bh - 2 * $margin) 32
$g.Restore($cardState)
$g.Dispose()

# smooth dithered red glows; transparent pixels outside the card are left untouched
Add-SmoothGlow $banner 150 90 300 230 "#EF4444" 58
Add-SmoothGlow $banner 1130 340 280 260 "#BE123C" 42
Add-SmoothGlow $banner 650 400 380 200 "#991B1B" 44
Add-SmoothGlow $banner 204 200 190 190 "#EF4444" 58

$g = [System.Drawing.Graphics]::FromImage($banner)
Set-Hq $g
$cardPen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#7F1D1D"), 2.5)
$g.DrawPath($cardPen, $card)
$cardPen.Dispose()
$card.Dispose()

# huge bare eye (no tile) + bold Poppins title
Draw-Eye $g 72 66 268
Draw-TwoToneTitle $g 386 34 106 "near"
Draw-Text $g "A red-hot screen recorder for Windows 10 & 11." "Poppins SemiBold" 21 "#D4D4D8" 388 194 840 "near"

$pills = @("Full screen + audio", "Last 2 / 5 min clips", "720p / 1080p", "30 / 60 fps")
$px = 388.0; $py = 256.0; $ph = 36.0; $gap = 10.0
for ($i = 0; $i -lt $pills.Count; $i++) {
    $pw = Measure-PillWidth $g $pills[$i] 12.5
    Draw-Pill $g $px $py $ph $pw $pills[$i] ($i -eq 0) 12.5
    $px += $pw + $gap
}
Draw-Text $g "github.com/remshinigami/quclip" "Poppins Medium" 13.5 "#8B8B93" 388 332 700 "near"
$g.Dispose()
$bannerPath = Join-Path $outDir "banner.png"
$banner.Save($bannerPath, [System.Drawing.Imaging.ImageFormat]::Png)
$banner.Dispose()
Write-Output "banner: $bannerPath"

# ---------------------------------------------------------------- social preview (1280 x 640)
$sw = 1280; $sh = 640
$social = New-Object System.Drawing.Bitmap($sw, $sh, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($social)
Set-Hq $g
$fullRect = New-Object System.Drawing.RectangleF(0, 0, $sw, $sh)
$bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $fullRect,
    [System.Drawing.ColorTranslator]::FromHtml("#220A0F"),
    [System.Drawing.ColorTranslator]::FromHtml("#060304"),
    [System.Drawing.Drawing2D.LinearGradientMode]::ForwardDiagonal)
$g.FillRectangle($bgBrush, $fullRect)
$bgBrush.Dispose()
Fill-DotGrid $g 0 0 $sw $sh 32
$g.Dispose()

Add-SmoothGlow $social 640 80 480 300 "#DC2626" 50
Add-SmoothGlow $social 1180 590 360 300 "#BE123C" 34
Add-SmoothGlow $social 80 610 300 260 "#991B1B" 44
Add-SmoothGlow $social 640 150 180 180 "#EF4444" 58

$g = [System.Drawing.Graphics]::FromImage($social)
Set-Hq $g
$frame = Get-RoundedPath 14 14 ($sw - 28) ($sh - 28) 20
$framePen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#7F1D1D"), 2.0)
$g.DrawPath($framePen, $frame)
$framePen.Dispose(); $frame.Dispose()

Draw-Eye $g 527 34 226
Draw-TwoToneTitle $g 640 268 94 "center"
Draw-Text $g "A red-hot screen recorder for Windows 10 & 11." "Poppins SemiBold" 20.5 "#D4D4D8" 0 404 $sw "center"

$pills = @("Full screen + audio", "Last 2 / 5 min clips", "720p / 1080p", "30 / 60 fps")
$widths = @()
foreach ($p in $pills) { $widths += Measure-PillWidth $g $p 12 }
$total = ($widths | Measure-Object -Sum).Sum + 10 * ($pills.Count - 1)
$px = ($sw - $total) / 2.0; $py = 466.0; $ph = 36.0
for ($i = 0; $i -lt $pills.Count; $i++) {
    Draw-Pill $g $px $py $ph $widths[$i] $pills[$i] ($i -eq 0) 12
    $px += $widths[$i] + 10
}
Draw-Text $g "github.com/remshinigami/quclip" "Poppins Medium" 13.5 "#8B8B93" 0 556 $sw "center"
$g.Dispose()
$socialPath = Join-Path $outDir "social-preview.png"
$social.Save($socialPath, [System.Drawing.Imaging.ImageFormat]::Png)
$social.Dispose()
Write-Output "social: $socialPath"

$pfc.Dispose()
$attr.Dispose(); $eye.Dispose()
