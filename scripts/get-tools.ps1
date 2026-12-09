param(
    [switch]$DownloadFfmpeg
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$tools = Join-Path $root "tools"
New-Item -ItemType Directory -Force $tools | Out-Null

function Download-Ffmpeg {
    $target = Join-Path $tools "ffmpeg.exe"
    if (Test-Path $target) { return }

    # BtbN's static GPL build: one exe, no DLLs. License: GPL-3.0.
    $url = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip"
    $zip = Join-Path ([IO.Path]::GetTempPath()) "mellmash-ffmpeg.zip"
    $dir = Join-Path ([IO.Path]::GetTempPath()) "mellmash-ffmpeg"

    Write-Host "Downloading FFmpeg (~150 MB)..." -ForegroundColor Cyan
    Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing

    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    Expand-Archive -Path $zip -DestinationPath $dir -Force

    $exe = Get-ChildItem $dir -Recurse -Filter ffmpeg.exe | Select-Object -First 1
    if (-not $exe) { throw "ffmpeg.exe not found in archive" }
    Copy-Item $exe.FullName $target -Force

    $license = Get-ChildItem $dir -Recurse -File | Where-Object { $_.Name -match '^LICENSE|COPYING' } | Select-Object -First 1
    if ($license) { Copy-Item $license.FullName (Join-Path $tools "FFMPEG-LICENSE.txt") -Force }

    Remove-Item $zip -Force -ErrorAction SilentlyContinue
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "FFmpeg saved to $target" -ForegroundColor Green
}

function Find-Exe([string]$name) {
    $local = Join-Path $tools $name
    if (Test-Path $local) { return $local }
    $cmd = Get-Command ([IO.Path]::GetFileNameWithoutExtension($name)) -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    return $null
}

$required = [ordered]@{
    "ffmpeg.exe"  = "winget install Gyan.FFmpeg  (or https://github.com/BtbN/FFmpeg-Builds/releases)"
    "ffprobe.exe" = "winget install Gyan.FFmpeg  (or https://github.com/BtbN/FFmpeg-Builds/releases)"
}

$optional = [ordered]@{
    "rubberband.exe"  = "https://breakfastquay.com/rubberband/  (better stretch/pitch/formant)"
    "aubio.exe"       = "https://aubio.org/download  (optional reference onset/tempo)"
    "whisper-cli.exe" = "https://github.com/ggml-org/whisper.cpp/releases  (word detection, phase 6)"
}

$missing = @()
if ($DownloadFfmpeg) { Download-Ffmpeg }

foreach ($name in $required.Keys) {
    $found = Find-Exe $name
    if ($found) {
        Write-Host "[OK]      $name -> $found" -ForegroundColor Green
    } else {
        Write-Host "[MISSING] $name -> $($required[$name])" -ForegroundColor Yellow
        $missing += $name
    }
}

foreach ($name in $optional.Keys) {
    $found = Find-Exe $name
    if ($found) {
        Write-Host "[OK]      $name -> $found" -ForegroundColor Green
    } else {
        Write-Host "[OPTIONAL] $name -> $($optional[$name])" -ForegroundColor DarkYellow
    }
}

if ($missing.Count -gt 0) {
    Write-Host ""
    Write-Host "Install FFmpeg first. The app also works if ffmpeg.exe is in PATH." -ForegroundColor Cyan
    Write-Host "Put optional exe files into: $tools" -ForegroundColor Cyan
    exit 1
}

Write-Host ""
Write-Host "Required tools are ready. Optional tools unlock better quality." -ForegroundColor Green
