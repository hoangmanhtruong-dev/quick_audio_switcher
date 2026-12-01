<#
.SYNOPSIS
  Packages Quick Audio Switcher Elgato Stream Deck Plugin.

.DESCRIPTION
  Packages integrations\streamdeck\com.mtdstudio.quickaudioswitcher.sdPlugin
  into artifacts\com.mtdstudio.quickaudioswitcher.streamDeckPlugin (zip archive).
  Validates manifest.json, entry points, and asset files before packaging.

.EXAMPLE
  .\build\package_streamdeck.ps1
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$root         = Split-Path -Parent $PSScriptRoot
$pluginDir    = Join-Path $root "integrations\streamdeck\com.mtdstudio.quickaudioswitcher.sdPlugin"
$manifestPath = Join-Path $pluginDir "manifest.json"
$artifacts    = Join-Path $root "artifacts"
$outputFile   = Join-Path $artifacts "com.mtdstudio.quickaudioswitcher.streamDeckPlugin"
$tempZipPath  = Join-Path $artifacts "streamdeck_package_temp.zip"
$stagingDir   = Join-Path $artifacts "streamdeck_staging"

Write-Host "============================================================" -ForegroundColor Cyan
Write-Host " Packaging Quick Audio Switcher Stream Deck Plugin" -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Cyan

# 1. Validate plugin directory and manifest
if (-not (Test-Path $pluginDir)) {
    throw "Plugin source directory not found: $pluginDir"
}

if (-not (Test-Path $manifestPath)) {
    throw "manifest.json not found in plugin directory: $manifestPath"
}

Write-Host "--> Validating manifest.json..." -ForegroundColor Gray
$manifestRaw = Get-Content $manifestPath -Raw -Encoding UTF8
$manifest = $manifestRaw | ConvertFrom-Json

if ($manifest.Author -ne "MTD Studio") {
    throw "Invalid manifest Author: expected 'MTD Studio', got '$($manifest.Author)'"
}
if ($manifest.CodePath -ne "index.html") {
    throw "Invalid manifest CodePath: expected 'index.html', got '$($manifest.CodePath)'"
}
if ($manifest.Actions.Count -lt 5) {
    throw "Manifest must define at least 5 actions, found $($manifest.Actions.Count)"
}

Write-Host "    Found $($manifest.Actions.Count) actions in manifest (Version: $($manifest.Version))." -ForegroundColor Green

# 2. Validate essential files
$essentialFiles = @("index.html", "app.js", "manifest.json")
foreach ($f in $essentialFiles) {
    $full = Join-Path $pluginDir $f
    if (-not (Test-Path $full)) {
        throw "Missing essential plugin file: $full"
    }
}
Write-Host "    Essential plugin scripts and manifest verified." -ForegroundColor Green

# 3. Ensure target artifacts folder exists
if (-not (Test-Path $artifacts)) {
    New-Item -ItemType Directory -Force $artifacts | Out-Null
}

if (Test-Path $outputFile) {
    Remove-Item $outputFile -Force
}
if (Test-Path $tempZipPath) {
    Remove-Item $tempZipPath -Force
}
if (Test-Path $stagingDir) {
    Remove-Item $stagingDir -Recurse -Force
}

# 4. Prepare clean staging structure: <stagingDir>\com.mtdstudio.quickaudioswitcher.sdPlugin
Write-Host "--> Preparing staging directory..." -ForegroundColor Gray
$stagingPlugin = Join-Path $stagingDir "com.mtdstudio.quickaudioswitcher.sdPlugin"
New-Item -ItemType Directory -Force $stagingPlugin | Out-Null

Copy-Item -Path (Join-Path $pluginDir "*") -Destination $stagingPlugin -Recurse -Force

# 5. Compress to .streamDeckPlugin archive (ZIP container with root folder com.mtdstudio.quickaudioswitcher.sdPlugin)
Write-Host "--> Creating archive: $outputFile..." -ForegroundColor Gray

# Use System.IO.Compression for deterministic zip creation
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $stagingDir,
    $tempZipPath,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false
)

Move-Item -Path $tempZipPath -Destination $outputFile -Force

# 6. Clean up staging
Remove-Item $stagingDir -Recurse -Force

# 7. Verification
if (-not (Test-Path $outputFile)) {
    throw "Package generation failed: $outputFile not found"
}

$fileInfo = Get-Item $outputFile
Write-Host "============================================================" -ForegroundColor Green
Write-Host " Stream Deck Plugin Package Successfully Created!" -ForegroundColor Green
Write-Host " Artifact: $($fileInfo.FullName)" -ForegroundColor White
Write-Host " Size:     $([math]::Round($fileInfo.Length / 1024, 2)) KB" -ForegroundColor White
Write-Host "============================================================" -ForegroundColor Green
