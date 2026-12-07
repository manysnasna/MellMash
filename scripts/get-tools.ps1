$ErrorActionPreference = "Stop"
$root  = Split-Path $PSScriptRoot -Parent
$tools = Join-Path $root "tools"
New-Item -ItemType Directory -Force $tools | Out-Null

$required = [ordered]@{
    "ffmpeg.exe"      = "https://github.com/BtbN/FFmpeg-Builds/releases (win64 gpl zip)"
    "ffprobe.exe"     = "https://github.com/BtbN/FFmpeg-Builds/releases (win64 gpl zip)"
    "rubberband.exe"  = "https://breakfastquay.com/rubberband/"
    "aubio.exe"       = "https://aubio.org/download"
    "whisper-cli.exe" = "https://github.com/ggml-org/whisper.cpp/releases"
}

$missing = @()
foreach ($name in $required.Keys) {
    if (Test-Path (Join-Path $tools $name)) {
        Write-Host "[OK]      $name" -ForegroundColor Green
    } else {
        Write-Host "[MISSING] $name -> $($required[$name])" -ForegroundColor Yellow
        $missing += $name
    }
}

if ($missing.Count -gt 0) {
    Write-Host "`nСкачай недостающее и положи exe в tools/." -ForegroundColor Cyan
    exit 1
}
Write-Host "`nВсе тулзы на месте." -ForegroundColor Green