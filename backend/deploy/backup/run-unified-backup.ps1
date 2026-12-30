#Requires -Version 5.1
<#
.SYNOPSIS
    Tarasol 3-2-1 Unified Backup Orchestrator (SQL Server + Encrypted FileVault).
.DESCRIPTION
    Executes atomic SQL Server backup (FULL / Differential / Log / OffSite) with CHECKSUM,
    runs RESTORE VERIFYONLY, archives FileVault synchronously, computes SHA-256 manifest,
    and enforces retention pruning. Executed exclusively on the central application/database server.
#>
[CmdletBinding()]
param(
    [ValidateSet("FULL", "Differential", "Log", "OffSite")]
    [string]$JobType = "FULL",
    [string]$SqlServerInstance = "(localdb)\MSSQLLocalDB",
    [string]$DatabaseName = "TarasolDb",
    [string]$VaultPath = "C:\TarasolData\Vault",
    [string]$LocalBackupRoot = "C:\TarasolBackups",
    [string]$NasBackupRoot = "",
    [int]$LocalRetentionDays = 30,
    [int]$NasRetentionDays = 14
)

$ErrorActionPreference = "Stop"
$stamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd-HHmmss")
$targetDir = Join-Path $LocalBackupRoot (Join-Path $JobType $stamp)
New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
New-Item -ItemType Directory -Force -Path $VaultPath | Out-Null

$bakFile = Join-Path $targetDir "$DatabaseName-$JobType-$stamp.bak"
$vaultZip = Join-Path $targetDir "FileVault-$JobType-$stamp.zip"
$manifestFile = Join-Path $targetDir "backup-manifest.json"

$safeDbName = $DatabaseName.Replace("]", "]]")
$safeBakFile = $bakFile.Replace("'", "''")

Write-Host "[1/4] Executing SQL Server $JobType backup ($DatabaseName -> $bakFile)..."
$tsql = switch ($JobType) {
    "Log"          { "BACKUP LOG [$safeDbName] TO DISK = N'$safeBakFile' WITH CHECKSUM, INIT;" }
    "Differential" { "BACKUP DATABASE [$safeDbName] TO DISK = N'$safeBakFile' WITH DIFFERENTIAL, CHECKSUM, INIT;" }
    default        { "BACKUP DATABASE [$safeDbName] TO DISK = N'$safeBakFile' WITH CHECKSUM, INIT;" }
}
& sqlcmd -S $SqlServerInstance -E -b -f 65001 -Q $tsql
if ($LASTEXITCODE -ne 0) { throw "SQL Server BACKUP command failed with exit code $LASTEXITCODE" }

Write-Host "[2/4] Running RESTORE VERIFYONLY WITH CHECKSUM..."
& sqlcmd -S $SqlServerInstance -E -b -f 65001 -Q "RESTORE VERIFYONLY FROM DISK = N'$safeBakFile' WITH CHECKSUM;"
if ($LASTEXITCODE -ne 0) { throw "RESTORE VERIFYONLY failed with exit code $LASTEXITCODE" }

Write-Host "[3/4] Archiving encrypted FileVault snapshot..."
if ((Get-ChildItem -Path $VaultPath -Force | Measure-Object).Count -gt 0) {
    Compress-Archive -Path (Join-Path $VaultPath "*") -DestinationPath $vaultZip -CompressionLevel Optimal -Force
} else {
    "EmptyFileVaultMarker-$stamp" | Out-File -FilePath "$targetDir\empty-vault.txt" -Encoding utf8
    Compress-Archive -Path "$targetDir\empty-vault.txt" -DestinationPath $vaultZip -Force
    Remove-Item "$targetDir\empty-vault.txt" -Force
}

$bakHash = (Get-FileHash -Path $bakFile -Algorithm SHA256).Hash.ToLowerInvariant()
$vaultHash = (Get-FileHash -Path $vaultZip -Algorithm SHA256).Hash.ToLowerInvariant()

$manifest = @{
    jobType            = $JobType
    timestampUtc       = $stamp
    database           = $DatabaseName
    verifyOnlyPassed   = $true
    sqlBackupFile      = $bakFile
    sqlBackupSha256    = $bakHash
    vaultArchiveFile   = $vaultZip
    vaultArchiveSha256 = $vaultHash
} | ConvertTo-Json -Depth 4
Set-Content -Path $manifestFile -Value $manifest -Encoding UTF8

if (-not [string]::IsNullOrWhiteSpace($NasBackupRoot)) {
    Write-Host "[4/4] Replicating verified backup package to isolated NAS ($NasBackupRoot)..."
    $nasTarget = Join-Path $NasBackupRoot (Join-Path $JobType $stamp)
    New-Item -ItemType Directory -Force -Path $nasTarget | Out-Null
    Copy-Item -Path (Join-Path $targetDir "*") -Destination $nasTarget -Force

    $nasCutoff = (Get-Date).AddDays(-$NasRetentionDays)
    Get-ChildItem -Path (Join-Path $NasBackupRoot $JobType) -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.CreationTime -lt $nasCutoff } |
        Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
}

# Retention pruning on local folder
$cutoff = (Get-Date).AddDays(-$LocalRetentionDays)
Get-ChildItem -Path (Join-Path $LocalBackupRoot $JobType) -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.CreationTime -lt $cutoff } |
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "Unified backup $JobType succeeded and verified. Manifest: $manifestFile"
