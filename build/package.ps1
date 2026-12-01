<#
.SYNOPSIS
  Builds a self-contained MSIX for Quick Audio Switcher.

.DESCRIPTION
  1. dotnet publish (Release, win-x64, self-contained, ReadyToRun, no PDBs)
  2. Copies Store assets + manifest into a clean layout, stamping the version from Directory.Build.props
  3. makepri -> resources.pri
  4. makeappx -> artifacts\QuickAudioSwitcher_<version>_x64.msix
  5. Optional signing (only needed for local sideload testing; the Store re-signs submissions)

  The source Package.appxmanifest is never modified.

.EXAMPLE
  .\build\package.ps1
  .\build\package.ps1 -CertThumbprint 82F34B334FE0D4EDD0E4604636245FCB4437DC88
#>
[CmdletBinding()]
param(
    [string]$CertThumbprint = "",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root      = Split-Path -Parent $PSScriptRoot
$appProj   = Join-Path $root "src\QuickAudioSwitcher\QuickAudioSwitcher.csproj"
$manifest  = Join-Path $root "src\QuickAudioSwitcher\Package.appxmanifest"
$assetsSrc = Join-Path $root "src\QuickAudioSwitcher\Assets"
$artifacts = Join-Path $root "artifacts"
$layout    = Join-Path $artifacts "layout"

# --- Version (single source of truth) ---
[xml]$props = Get-Content (Join-Path $root "Directory.Build.props") -Raw
$version = ($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1).Trim()
if ($version -match '^\d+\.\d+\.\d+$') {
    $packageVersion = "$version.0"
} elseif ($version -match '^\d+\.\d+\.\d+\.\d+$') {
    $packageVersion = $version
} else {
    throw "Version '$version' in Directory.Build.props must be X.Y.Z or X.Y.Z.W"
}
Write-Host "==> Quick Audio Switcher $packageVersion" -ForegroundColor Cyan

# --- Locate Windows SDK tools (Windows Kits first, then NuGet BuildTools) ---
function Find-SdkTool([string]$name) {
    $candidates = @()
    $kits = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
    if (Test-Path $kits) { $candidates += Get-ChildItem $kits -Recurse -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match '\\x64\\' } }
    $nuget = Join-Path $env:USERPROFILE ".nuget\packages\microsoft.windows.sdk.buildtools"
    if (Test-Path $nuget) { $candidates += Get-ChildItem $nuget -Recurse -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match '\\x64\\' } }
    $tool = $candidates | Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $tool) { throw "$name not found. Install the Windows SDK or restore Microsoft.Windows.SDK.BuildTools." }
    return $tool.FullName
}
$makepri  = Find-SdkTool "makepri.exe"
$makeappx = Find-SdkTool "makeappx.exe"

# --- 1. Publish ---
if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
New-Item -ItemType Directory -Force $layout | Out-Null

Write-Host "==> dotnet publish (self-contained)" -ForegroundColor Cyan
dotnet publish $appProj -c $Configuration -r win-x64 --self-contained true `
    -p:Platform=x64 -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false `
    -o $layout -nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# Sanity check: the package must carry its own runtime
if (-not (Test-Path (Join-Path $layout "coreclr.dll")))   { throw "coreclr.dll missing - publish is not self-contained" }
if (-not (Test-Path (Join-Path $layout "PresentationFramework.dll"))) { throw "WPF runtime missing - publish is not self-contained" }
Get-ChildItem $layout -Filter *.pdb -Recurse | Remove-Item -Force

# Local sideload testing on machines with Smart App Control / WDAC: our own unsigned binaries
# (including the vi\ satellite) can be blocked with 0x800711C7, so sign them when a cert is given.
if ($CertThumbprint) {
    $signtool = Find-SdkTool "signtool.exe"
    $ours = Get-ChildItem $layout -Recurse -Include "QuickAudioSwitcher*.dll", "QuickAudioSwitcher*.exe"
    Write-Host "==> signing $($ours.Count) app binaries" -ForegroundColor Cyan
    & $signtool sign /fd SHA256 /sha1 $CertThumbprint $ours.FullName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "signtool (binaries) failed" }
}
if (-not (Test-Path (Join-Path $layout "vi\QuickAudioSwitcher.resources.dll"))) { throw "Vietnamese satellite missing from layout" }

# --- 2. Assets + stamped manifest ---
$assetsDst = Join-Path $layout "Assets"
New-Item -ItemType Directory -Force $assetsDst | Out-Null
Copy-Item (Join-Path $assetsSrc "*.png") $assetsDst -Force

$pluginArtifact = Join-Path $artifacts "com.mtdstudio.quickaudioswitcher.streamDeckPlugin"
if (Test-Path $pluginArtifact) {
    Copy-Item $pluginArtifact $layout -Force
}

[xml]$m = Get-Content $manifest -Raw
$m.Package.Identity.Version = $packageVersion
if ($CertThumbprint) {
    $cert = Get-Item "Cert:\CurrentUser\My\$CertThumbprint" -ErrorAction SilentlyContinue
    if (-not $cert) { $cert = Get-Item "Cert:\LocalMachine\My\$CertThumbprint" -ErrorAction SilentlyContinue }
    if ($cert) {
        $m.Package.Identity.Publisher = $cert.Subject
    }
}
$m.Save((Join-Path $layout "AppxManifest.xml"))

# --- 3. resources.pri ---
Write-Host "==> makepri" -ForegroundColor Cyan
$priConfig = Join-Path $artifacts "priconfig.xml"
& $makepri createconfig /cf $priConfig /dq "lang-en-US" /pv 10.0.0 /o | Out-Null
& $makepri new /pr $layout /cf $priConfig /of (Join-Path $layout "resources.pri") /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makepri failed" }

# --- 4. Pack ---
$msix = Join-Path $artifacts "QuickAudioSwitcher_${packageVersion}_x64.msix"
Write-Host "==> makeappx pack" -ForegroundColor Cyan
& $makeappx pack /d $layout /p $msix /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makeappx failed" }

# --- 5. Optional signing for sideload testing ---
if ($CertThumbprint) {
    $signtool = Find-SdkTool "signtool.exe"
    Write-Host "==> signtool" -ForegroundColor Cyan
    & $signtool sign /fd SHA256 /sha1 $CertThumbprint $msix
    if ($LASTEXITCODE -ne 0) { throw "signtool failed" }
}

$sizeMb = [math]::Round((Get-Item $msix).Length / 1MB, 1)
Write-Host "SUCCESS: $msix ($sizeMb MB)" -ForegroundColor Green
