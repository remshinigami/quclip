# Builds the creamy GitHub/README artwork:
#   docs\banner.png          1280x400 transparent rounded hero banner for the README
#   docs\social-preview.png  1280x640 social preview / share card
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$cat = [System.Drawing.Image]::FromFile((Join-Path $root "assets\cat_logo.png"))
$paper = [System.Drawing.Image]::FromFile((Join-Path $root "assets\paper_tile.png"))
$outDir = Join-Path $root "docs"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$attr = New-Object System.Drawing.Imaging.ImageAttributes
$attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)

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

function Fill-TiledPaper($g, [float]$x, [float]$y, [float]$w, [float]$h, [int]$tile) {
    $state = $g.Save()
    $g.SetClip((New-Object System.Drawing.RectangleF($x, $y, $w, $h)))
    for ($ty = [int]$y; $ty -lt ($y + $h); $ty += $tile) {
        for ($tx = [int]$x; $tx -lt ($x + $w); $tx += $tile) {
            $dest = New-Object System.Drawing.Rectangle($tx, $ty, $tile, $tile)
            $g.DrawImage($paper, $dest, 0, 0, $paper.Width, $paper.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
        }
    }
    $g.Restore($state)
}

function Draw-CatTile($g, [float]$x, [float]$y, [float]$size) {
    $radius = $size * 0.23
    $path = Get-RoundedPath $x $y $size $size $radius
    $rect = New-Object System.Drawing.RectangleF($x, $y, $size, $size)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.ColorTranslator]::FromHtml("#FCF8F0"),
        [System.Drawing.ColorTranslator]::FromHtml("#E8DECA"),
        [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $g.FillPath($brush, $path)
    $brush.Dispose()
    $bw = [float][Math]::Max(2.0, $size * 0.018)
    $pen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#8B8477"), $bw)
    $g.DrawPath($pen, $path)
    $pen.Dispose()
    $path.Dispose()
    $catSize = [int][Math]::Round($size * 0.76)
    $cx = [int][Math]::Round($x + ($size - $catSize) / 2.0)
    $cy = [int][Math]::Round($y + ($size - $catSize) / 2.0)
    $dest = New-Object System.Drawing.Rectangle($cx, $cy, $catSize, $catSize)
    $g.DrawImage($cat, $dest, 0, 0, $cat.Width, $cat.Height, [System.Drawing.GraphicsUnit]::Pixel, $attr)
}

function Draw-Text($g, [string]$text, [string]$family, [float]$px, [bool]$bold, [string]$hex, [float]$x, [float]$y, [float]$w, [string]$align) {
    $style = if ($bold) { [System.Drawing.FontStyle]::Bold } else { [System.Drawing.FontStyle]::Regular }
    $font = New-Object System.Drawing.Font($family, $px, $style, [System.Drawing.GraphicsUnit]::Pixel)
    $brush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml($hex))
    $sf = New-Object System.Drawing.StringFormat
    if ($align -eq "center") { $sf.Alignment = [System.Drawing.StringAlignment]::Center }
    elseif ($align -eq "far") { $sf.Alignment = [System.Drawing.StringAlignment]::Far }
    else { $sf.Alignment = [System.Drawing.StringAlignment]::Near }
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Near
    $rect = New-Object System.Drawing.RectangleF($x, $y, $w, 400)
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
$cardBrush = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml("#F3EDDF"))
$g.FillPath($cardBrush, $card)
$cardBrush.Dispose()
$cardState = $g.Save()
$g.SetClip($card)
Fill-TiledPaper $g $margin $margin ($bw - 2 * $margin) ($bh - 2 * $margin) 256
$g.Restore($cardState)
$cardPen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#A39B8D"), 2.0)
$g.DrawPath($cardPen, $card)
$cardPen.Dispose(); $card.Dispose()

Draw-CatTile $g 108 100 200
Draw-Text $g "quclip" "Georgia" 112 $true "#2F2C27" 346 44 850 "near"
Draw-Text $g "A tiny, creamy screen recorder for Windows 10 & 11." "Segoe UI" 25 $false "#4E4941" 352 190 880 "near"
Draw-Text $g "Full screen + audio   |   last 2 / 5 min clips   |   720p / 1080p   |   30 / 60 fps" "Segoe UI" 17.5 $false "#7A746A" 352 248 880 "near"
Draw-Text $g "github.com/remshinigami/quclip" "Segoe UI" 14.5 $false "#8B8477" 352 318 860 "near"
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
$g.Clear([System.Drawing.ColorTranslator]::FromHtml("#F3EDDF"))
Fill-TiledPaper $g 0 0 $sw $sh 256
$framePen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml("#B7AE9D"), 2.0)
$g.DrawRectangle($framePen, 12, 12, ($sw - 25), ($sh - 25))
$framePen.Dispose()

Draw-CatTile $g 530 62 220
Draw-Text $g "quclip" "Georgia" 112 $true "#2F2C27" 0 286 $sw "center"
Draw-Text $g "A tiny, creamy screen recorder for Windows 10 & 11." "Segoe UI" 26 $false "#4E4941" 0 414 $sw "center"
Draw-Text $g "Full screen + audio  |  last 2 / 5 min clips  |  720p / 1080p  |  30 / 60 fps" "Segoe UI" 18 $false "#7A746A" 0 470 $sw "center"
Draw-Text $g "github.com/remshinigami/quclip" "Segoe UI" 15 $false "#8B8477" 0 548 $sw "center"
$g.Dispose()
$socialPath = Join-Path $outDir "social-preview.png"
$social.Save($socialPath, [System.Drawing.Imaging.ImageFormat]::Png)
$social.Dispose()
Write-Output "social: $socialPath"

$attr.Dispose(); $cat.Dispose(); $paper.Dispose()
