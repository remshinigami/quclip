# Builds dist\quclip-setup.exe with Inno Setup (https://jrsoftware.org/isinfo.php).
# Requires dist\quclip to be already built (tools\build.ps1).
param(
    [string]$Iscc = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if (-not $Iscc -and $env:INNO_SETUP_ISCC) { $Iscc = $env:INNO_SETUP_ISCC }
if (-not $Iscc) {
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { $Iscc = $cmd.Source }
}
if (-not $Iscc) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 7\ISCC.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 7\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 7\ISCC.exe"),
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe")
    )
    foreach ($c in $candidates) { if ($c -and (Test-Path $c)) { $Iscc = $c; break } }
}
if (-not $Iscc -or -not (Test-Path $Iscc)) {
    throw "ISCC.exe (Inno Setup 7) not found. Install it from https://jrsoftware.org/isdl.php or pass -Iscc <path>."
}

$required = @("quclip.exe", "quclip.exe.config", "NAudio.Core.dll", "NAudio.Wasapi.dll", "ffmpeg.exe")
foreach ($f in $required) {
    $p = Join-Path $root "dist\quclip\$f"
    if (-not (Test-Path $p)) { throw "Missing $p - run tools\build.ps1 first." }
}

$iss = Join-Path $root "installer\quclip.iss"
Write-Host "Building installer..." -ForegroundColor Cyan
& $Iscc $iss
if ($LASTEXITCODE -ne 0) { throw "Installer build failed." }

$out = Join-Path $root "dist\quclip-setup.exe"
if (-not (Test-Path $out)) { throw "Installer not produced: $out" }
$size = [Math]::Round((Get-Item $out).Length / 1MB, 1)
Write-Host "Done: $out ($size MB)" -ForegroundColor Green
