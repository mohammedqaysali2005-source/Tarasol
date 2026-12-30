#Requires -Version 5.1
<#
.SYNOPSIS
    Publishes Tarasol.Desktop.Wpf as self-contained win-x64 (zero manual .NET needed on workstations)
    and compiles the Inno Setup 6 installer (TarasolDesktop-Setup-<Version>.exe).
#>
[CmdletBinding()]
param(
    [string]$Version = "2.0.0",
    [string]$OutputDir = "$PSScriptRoot\out"
)

$ErrorActionPreference = "Stop"

$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

$isccCandidates = @(
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install via: winget install --id JRSoftware.InnoSetup --source winget"
}

$csproj = Resolve-Path "$PSScriptRoot\..\..\src\Tarasol.Desktop.Wpf\Tarasol.Desktop.Wpf.csproj"
$publishDir = Join-Path $OutputDir "win-x64-selfcontained"
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $publishDir | Out-Null

Write-Host "[1/2] Publishing Tarasol.Desktop.Wpf (Release, win-x64, self-contained)..."
& $dotnet publish $csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:Version=$Version `
    -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

# Do not ship any developer appsettings.json; installer generates it from user-supplied server URL
$devSettings = Join-Path $publishDir "appsettings.json"
if (Test-Path $devSettings) { Remove-Item $devSettings -Force }

Write-Host "[2/2] Compiling Inno Setup installer via $iscc..."
$issFile = Join-Path $PSScriptRoot "TarasolDesktop.iss"
& $iscc "/DMyAppVersion=$Version" "/DPublishDir=$publishDir" "/DOutputDir=$OutputDir" $issFile
if ($LASTEXITCODE -ne 0) { throw "ISCC compilation failed with exit code $LASTEXITCODE" }

$setupExe = Join-Path $OutputDir "TarasolDesktop-Setup-$Version.exe"
if (-not (Test-Path $setupExe)) { throw "Expected installer not found: $setupExe" }
$sizeMb = [Math]::Round((Get-Item $setupExe).Length / 1MB, 2)
Write-Host "INSTALLER_READY: $setupExe ($sizeMb MB)"
