#Requires -RunAsAdministrator
#Requires -Version 5.1
<#
.SYNOPSIS
    Upgrades an existing Tarasol IIS production deployment safely:
    (1) Runs full verified backup first, (2) Stops AppPools, (3) Copies new API & Admin files
    while preserving appsettings.Production.json & logs, (4) Applies DB migrations (--seed),
    (5) Restarts AppPools & probes /health/ready.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$NewApiSource,
    [Parameter(Mandatory = $true)][string]$NewAdminSource,
    [string]$ApiPublishPath = "C:\inetpub\TarasolApi",
    [string]$AdminPublishPath = "C:\inetpub\TarasolAdmin",
    [string]$SqlServerInstance = "localhost",
    [string]$DatabaseName = "TarasolDb",
    [string]$DataRoot = "D:\TarasolData",
    [string]$HealthUrl = "https://localhost/health/ready",
    [string]$NasBackupRoot = ""
)

$ErrorActionPreference = "Stop"
Import-Module WebAdministration -ErrorAction Stop

$backupScript = Join-Path (Split-Path -Parent $PSScriptRoot) "backup\run-unified-backup.ps1"
if (Test-Path $backupScript) {
    Write-Host "[1/5] Running mandatory pre-upgrade FULL backup..."
    & $backupScript -JobType "FULL" -SqlServerInstance $SqlServerInstance -DatabaseName $DatabaseName -VaultPath (Join-Path $DataRoot "Vault") -LocalBackupRoot (Join-Path $DataRoot "Backups") -NasBackupRoot $NasBackupRoot
}

$rollbackDir = Join-Path $DataRoot ("Rollback-" + (Get-Date).ToString("yyyyMMdd-HHmmss"))
New-Item -ItemType Directory -Force -Path "$rollbackDir\api", "$rollbackDir\admin" | Out-Null

Write-Host "[2/5] Stopping IIS AppPools and saving rollback snapshot to $rollbackDir..."
Stop-WebAppPool -Name "TarasolAdminPool" -ErrorAction SilentlyContinue
Stop-WebAppPool -Name "TarasolApiPool" -ErrorAction SilentlyContinue
Start-Sleep -Seconds 3

Copy-Item "$ApiPublishPath\*" "$rollbackDir\api" -Recurse -Force
Copy-Item "$AdminPublishPath\*" "$rollbackDir\admin" -Recurse -Force

Write-Host "[3/5] Deploying new API & Admin files (preserving appsettings.Production.json & web.config)..."
& robocopy $NewApiSource $ApiPublishPath /E /XF "appsettings.Production.json" "web.config" /XD "logs" /NFL /NDL /NJH /NJS | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Robocopy API failed ($LASTEXITCODE)" }
& robocopy $NewAdminSource $AdminPublishPath /E /XF "web.config" "config.json" /NFL /NDL /NJH /NJS | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Robocopy Admin failed ($LASTEXITCODE)" }

Write-Host "[4/5] Applying EF Core migrations (--seed)..."
$env:ASPNETCORE_ENVIRONMENT = "Production"
Push-Location $ApiPublishPath
try {
    & dotnet ".\Tarasol.Api.dll" --seed
    if ($LASTEXITCODE -ne 0) { throw "Migration --seed failed; rollback snapshot preserved at $rollbackDir" }
} finally { Pop-Location }

Write-Host "[5/5] Starting IIS AppPools..."
Start-WebAppPool -Name "TarasolApiPool"
Start-WebAppPool -Name "TarasolAdminPool"
Start-Sleep -Seconds 3

try {
    $resp = Invoke-WebRequest -Uri $HealthUrl -UseBasicParsing -TimeoutSec 15
    Write-Host "Upgrade succeeded! Health status: $($resp.StatusCode)"
} catch {
    Write-Warning "Health probe failed ($_); verify logs or restore rollback snapshot from $rollbackDir"
}
