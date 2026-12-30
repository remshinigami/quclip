# Builds quclip and assembles the ready-to-run folder in dist\quclip.
param(
    [string]$FfmpegPath = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root "dist\quclip"

# Prefer the user-local SDK (it may not be on PATH); fall back to whatever `dotnet` is on PATH.
$local = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (Test-Path $local) { $dotnetExe = $local }
else {
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnet -and (& $dotnet.Source --list-sdks)) { $dotnetExe = $dotnet.Source }
    else { throw "dotnet SDK non trovato. Installa .NET 8 SDK oppure aggiungilo al PATH." }
}

Write-Host "Building quclip..." -ForegroundColor Cyan
& $dotnetExe publish (Join-Path $root "Quclip.csproj") -c Release -o $dist --nologo
if ($LASTEXITCODE -ne 0) { throw "Build fallita." }

$target = Join-Path $dist "ffmpeg.exe"
if ($FfmpegPath -and (Test-Path $FfmpegPath)) {
    Copy-Item $FfmpegPath $target -Force
    Write-Host "ffmpeg copiato da $FfmpegPath" -ForegroundColor Cyan
}
elseif (Test-Path $target) {
    Write-Host "ffmpeg.exe gia presente in dist\quclip" -ForegroundColor Cyan
}
else {
    Write-Warning "ffmpeg.exe mancante in $dist : copialo li (o rilancia con -FfmpegPath <percorso>)."
}

Write-Host "Fatto: $dist" -ForegroundColor Green
