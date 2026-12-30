#Requires -Version 5.1
<#
.SYNOPSIS
    Publishes Tarasol.Desktop.Wpf for win-x64 and builds a signed MSIX package for GPO/.appinstaller rollout.
#>
param(
    [string]$Version = "2.0.0.0",
    [string]$CertThumbprint = "",
    [string]$OutputDir = "$PSScriptRoot\out"
)

$ErrorActionPreference = "Stop"
$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

$csproj = Resolve-Path "$PSScriptRoot\..\src\Tarasol.Desktop.Wpf\Tarasol.Desktop.Wpf.csproj"
$stageDir = Join-Path $OutputDir "stage"
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

& $dotnet publish $csproj -c Release -r win-x64 -o $stageDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

New-Item -ItemType Directory -Force -Path (Join-Path $stageDir "Assets") | Out-Null
Copy-Item "$PSScriptRoot\..\src\Tarasol.Desktop.Wpf\Assets\Images\default-emblem.png" (Join-Path $stageDir "Assets\default-emblem.png") -Force
Copy-Item "$PSScriptRoot\Tarasol.Desktop.Package\Package.appxmanifest" (Join-Path $stageDir "AppxManifest.xml") -Force

$makeAppx = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\MakeAppx.exe" -ErrorAction SilentlyContinue | Select-Object -Last 1 -ExpandProperty FullName
if ($makeAppx) {
    $msixPath = Join-Path $OutputDir "Tarasol.Desktop_${Version}_x64.msix"
    & $makeAppx pack /o /d $stageDir /p $msixPath
    if (-not [string]::IsNullOrWhiteSpace($CertThumbprint)) {
        $signTool = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\SignTool.exe" -ErrorAction SilentlyContinue | Select-Object -Last 1 -ExpandProperty FullName
        if ($signTool) {
            & $signTool sign /fd SHA256 /sha1 $CertThumbprint $msixPath
        }
    }
    Write-Host "MSIX package built: $msixPath"
} else {
    Write-Host "Windows SDK MakeAppx.exe not present on build host; staged Release win-x64 payload at $stageDir"
}
