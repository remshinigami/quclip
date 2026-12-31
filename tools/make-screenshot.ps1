# Composes docs\screenshot.png (2x2 grid of UI states) from a --render directory.
# Usage:
#   dist\quclip\quclip.exe --render C:\temp\quclip-preview
#   powershell -ExecutionPolicy Bypass -File tools\make-screenshot.ps1 -RenderDir C:\temp\quclip-preview
param(
    [Parameter(Mandatory = $true)][string]$RenderDir,
    [string]$Out = ""
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot "asset-glow.ps1")

$root = Split-Path -Parent $PSScriptRoot
if (-not $Out) { $Out = Join-Path $root "docs\screenshot.png" }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Out) | Out-Null

$names = @("idle.png", "settings.png", "recording.png", "clipname.png")
$files = @()
foreach ($n in $names) {
    $p = Join-Path $RenderDir $n
    if (-not (Test-Path $p)) { throw "Missing render: $p" }
    $files += $p
}

$first = [System.Drawing.Image]::FromFile($files[0])
$winW = $first.Width; $winH = $first.Height
$first.Dispose()

$margin = 56; $gap = 40
$W = $margin * 2 + $winW * 2 + $gap
$H = $margin * 2 + $winH * 2 + $gap

$bmp = New-Object System.Drawing.Bitmap($W, $H, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality

$rect = New-Object System.Drawing.RectangleF(0, 0, $W, $H)
$bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $rect,
    [System.Drawing.ColorTranslator]::FromHtml("#220A0F"),
    [System.Drawing.ColorTranslator]::FromHtml("#060304"),
    [System.Drawing.Drawing2D.LinearGradientMode]::ForwardDiagonal)
$g.FillRectangle($bg, $rect)
$bg.Dispose()

# subtle Tailwind-style dot grid
$dot = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(38, 239, 68, 68))
for ($yy = 20; $yy -lt $H; $yy += 28) {
    for ($xx = 20; $xx -lt $W; $xx += 28) {
        $g.FillEllipse($dot, ($xx - 0.7), ($yy - 0.7), 1.4, 1.4)
    }
}
$dot.Dispose()
$g.Dispose()

Add-SmoothGlow $bmp 120 40 420 320 "#EF4444" 56
Add-SmoothGlow $bmp ($W - 90) ($H - 60) 380 320 "#BE123C" 34
Add-SmoothGlow $bmp ($W / 2) $H 460 240 "#991B1B" 38

$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality

$xs = @($margin, ($margin + $winW + $gap))
$ys = @($margin, ($margin + $winH + $gap))
for ($i = 0; $i -lt 4; $i++) {
    $col = $i % 2
    $row = [int][Math]::Floor($i / 2)
    $img = [System.Drawing.Image]::FromFile($files[$i])
    $g.DrawImage($img, $xs[$col], $ys[$row], $img.Width, $img.Height)
    $img.Dispose()
}
$g.Dispose()

$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Output "screenshot: $Out (${W}x${H})"
