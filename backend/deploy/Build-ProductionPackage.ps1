#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the complete zero-secret production release bundle for Tarasol:
      dist-release/
        api/                             (ASP.NET Core 8 Release publish + web.config)
        admin/                           (Static SPA build + IIS URL Rewrite web.config + config.json)
        deploy/                          (iis/, sql/, backup/ PowerShell & SQL scripts)
        client/TarasolDesktop-Setup-*.exe (Self-contained win-x64 Inno Setup installer)
        DEPLOYMENT_GUIDE_AR.md
#>
[CmdletBinding()]
param(
    [string]$Version = "2.0.0",
    [string]$ReleaseRoot = ""
)

$ErrorActionPreference = "Stop"
$tarasolRoot = Resolve-Path "$PSScriptRoot\..\.."
if ([string]::IsNullOrWhiteSpace($ReleaseRoot)) {
    $ReleaseRoot = Join-Path $tarasolRoot "dist-release"
}

$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

if (Test-Path $ReleaseRoot) { Remove-Item $ReleaseRoot -Recurse -Force }
$apiOut = Join-Path $ReleaseRoot "api"
$adminOut = Join-Path $ReleaseRoot "admin"
$deployOut = Join-Path $ReleaseRoot "deploy"
$clientOut = Join-Path $ReleaseRoot "client"
New-Item -ItemType Directory -Force -Path $apiOut, $adminOut, $deployOut, $clientOut | Out-Null

# 1. Publish Backend API (framework-dependent for IIS ASP.NET Core 8 Hosting Bundle)
Write-Host "[1/4] Publishing Backend API (Release)..."
$apiProj = Join-Path $tarasolRoot "backend\src\Tarasol.Api\Tarasol.Api.csproj"
& $dotnet publish $apiProj -c Release -o $apiOut
if ($LASTEXITCODE -ne 0) { throw "API publish failed." }

# Overwrite with hardened production web.config, scrub dev CORS/connection defaults, and remove any dev settings/secrets
Copy-Item (Join-Path $tarasolRoot "backend\deploy\iis\web.config") (Join-Path $apiOut "web.config") -Force
Remove-Item (Join-Path $apiOut "appsettings.Development.json") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $apiOut "appsettings.Production.json") -Force -ErrorAction SilentlyContinue
$apiAppSettings = Join-Path $apiOut "appsettings.json"
if (Test-Path $apiAppSettings) {
    $cfgObj = Get-Content -Raw -Encoding UTF8 $apiAppSettings | ConvertFrom-Json
    $cfgObj.ConnectionStrings.DefaultConnection = ""
    $cfgObj.Cors.AllowedOrigins = @()
    $cfgObj.AllowedHosts = "localhost;127.0.0.1"
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($apiAppSettings, ($cfgObj | ConvertTo-Json -Depth 8), $utf8NoBom)
}

# 2. Build Admin Panel static SPA for IIS
Write-Host "[2/4] Building Admin Panel static SPA..."
Push-Location (Join-Path $tarasolRoot "admin-panel")
try {
    & npm run build
    if ($LASTEXITCODE -ne 0) { throw "Admin panel build failed." }
} finally { Pop-Location }

$spaOut = Join-Path $tarasolRoot "admin-panel\dist\client"
if (-not (Test-Path $spaOut)) { throw "SPA build output missing: $spaOut" }
Copy-Item (Join-Path $spaOut "*") $adminOut -Recurse -Force
if (-not (Test-Path (Join-Path $adminOut "index.html")) -and (Test-Path (Join-Path $adminOut "_shell.html"))) {
    Copy-Item (Join-Path $adminOut "_shell.html") (Join-Path $adminOut "index.html") -Force
}

# 3. Copy deploy scripts & guide
Write-Host "[3/4] Copying IIS, SQL, and backup deployment scripts..."
Copy-Item (Join-Path $tarasolRoot "backend\deploy\iis") (Join-Path $deployOut "iis") -Recurse -Force
Copy-Item (Join-Path $tarasolRoot "backend\deploy\sql") (Join-Path $deployOut "sql") -Recurse -Force
Copy-Item (Join-Path $tarasolRoot "backend\deploy\backup") (Join-Path $deployOut "backup") -Recurse -Force
Copy-Item (Join-Path $tarasolRoot "DEPLOYMENT_GUIDE_AR.md") (Join-Path $ReleaseRoot "DEPLOYMENT_GUIDE_AR.md") -Force -ErrorAction SilentlyContinue

# 4. Build self-contained WPF desktop package (Velopack or legacy Inno fallback)
if ($env:TARASOL_LEGACY_INNO -eq "1") {
    Write-Host "[4/4] Building legacy Inno Setup installer (TARASOL_LEGACY_INNO=1)..."
    $innoBuilder = Join-Path $tarasolRoot "frontend\packaging\inno\Build-InnoInstaller.ps1"
    & $innoBuilder -Version $Version -OutputDir (Join-Path $tarasolRoot "frontend\packaging\inno\out")
    Copy-Item (Join-Path $tarasolRoot "frontend\packaging\inno\out\TarasolDesktop-Setup-$Version.exe") $clientOut -Force
} else {
    Write-Host "[4/4] Building Velopack self-contained per-user installer & /updates feed..."
    $velScript = Join-Path $tarasolRoot "backend\deploy\Publish-DesktopUpdate.ps1"
    $updatesOut = Join-Path $ReleaseRoot "updates"
    $archiveOut = Join-Path $ReleaseRoot "updates-archive"
    & $velScript -Version $Version -UpdatesRoot $updatesOut -ArchiveRoot $archiveOut
    $setupCandidate = Get-ChildItem -Path $updatesOut -Filter "*Setup.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($setupCandidate) {
        Copy-Item $setupCandidate.FullName $clientOut -Force
    }
}

Write-Host ""
Write-Host "PRODUCTION_PACKAGE_READY: $ReleaseRoot"
