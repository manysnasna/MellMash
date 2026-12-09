param(
    [string]$Version = "dev",
    [string]$Runtime = "win-x64",
    [switch]$SkipInstaller,
    [switch]$SkipFfmpeg
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$publishDir = Join-Path $root "artifacts/publish/$Runtime"
$artifacts = Join-Path $root "artifacts"
$zip = Join-Path $artifacts "MellMash-$Runtime-v$Version.zip"

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
New-Item -ItemType Directory -Force $publishDir | Out-Null
New-Item -ItemType Directory -Force $artifacts | Out-Null

Write-Host "Publishing $Runtime v$Version..." -ForegroundColor Cyan

dotnet publish (Join-Path $root "src/MellMash.App/MellMash.App.csproj") `
    -c Release `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:Version=$Version `
    -p:DebugType=None `
    -o $publishDir

Copy-Item (Join-Path $root "README.md") $publishDir
Copy-Item (Join-Path $root "LICENSE") $publishDir
$docsOut = Join-Path $publishDir "docs"
New-Item -ItemType Directory -Force $docsOut | Out-Null
Copy-Item (Join-Path $root "docs/PACK_FORMAT.md") $docsOut
Copy-Item (Join-Path $root "docs/THIRD_PARTY.md") $docsOut

$tools = Join-Path $root "tools"
if (-not $SkipFfmpeg -and -not (Test-Path (Join-Path $tools "ffmpeg.exe"))) {
    & (Join-Path $PSScriptRoot "get-tools.ps1") -DownloadFfmpeg
}

if (Test-Path $tools) {
    Copy-Item $tools (Join-Path $publishDir "tools") -Recurse -Force
} else {
    New-Item -ItemType Directory -Force (Join-Path $publishDir "tools") | Out-Null
    Write-Host "tools/ is empty: users must install FFmpeg separately." -ForegroundColor Yellow
}

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zip -CompressionLevel Optimal

Write-Host ""
Write-Host "Portable zip: $zip" -ForegroundColor Green
Write-Host "Size: $([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB"

if ($SkipInstaller) {
    Write-Host "Installer skipped (-SkipInstaller)." -ForegroundColor Yellow
    return
}

$isccCandidates = @(
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    $iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
}

if (-not $iscc) {
    Write-Host "Inno Setup 6 not found: skipping installer." -ForegroundColor Yellow
    Write-Host "Install it with: winget install JRSoftware.InnoSetup" -ForegroundColor Yellow
    return
}

Write-Host ""
Write-Host "Building installer with $iscc ..." -ForegroundColor Cyan

& $iscc "/DMyAppVersion=$Version" (Join-Path $root "installer/MellMash.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with exit code $LASTEXITCODE" }

$setup = Join-Path $root "artifacts/installer/MellMash-Setup-v$Version.exe"
if (Test-Path $setup) {
    Write-Host ""
    Write-Host "Installer: $setup" -ForegroundColor Green
    Write-Host "Size: $([math]::Round((Get-Item $setup).Length / 1MB, 1)) MB"
}
