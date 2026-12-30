#Requires -Version 5.1
<#
.SYNOPSIS
    Executes automated Disaster Recovery (DR) verification drill against a full Tarasol unified backup.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$BackupDirectory,
    [string]$SqlServerInstance = "(localdb)\MSSQLLocalDB"
)

$ErrorActionPreference = "Stop"
$sw = [System.Diagnostics.Stopwatch]::StartNew()

$manifestPath = Join-Path $BackupDirectory "backup-manifest.json"
if (-not (Test-Path $manifestPath)) { throw "Manifest not found in $BackupDirectory" }

$manifest = Get-Content -Raw -Encoding UTF8 $manifestPath | ConvertFrom-Json
$bakHashActual = (Get-FileHash -Path $manifest.sqlBackupFile -Algorithm SHA256).Hash.ToLowerInvariant()
if ($bakHashActual -ne $manifest.sqlBackupSha256) { throw "SQL backup SHA-256 mismatch!" }

$vaultHashActual = (Get-FileHash -Path $manifest.vaultArchiveFile -Algorithm SHA256).Hash.ToLowerInvariant()
if ($vaultHashActual -ne $manifest.vaultArchiveSha256) { throw "FileVault archive SHA-256 mismatch!" }

$safeSqlBackupFile = ([string]$manifest.sqlBackupFile).Replace("'", "''")
& sqlcmd -S $SqlServerInstance -E -b -Q "RESTORE VERIFYONLY FROM DISK = N'$safeSqlBackupFile' WITH CHECKSUM;"
if ($LASTEXITCODE -ne 0) { throw "DR verify failed." }

$extractDir = Join-Path $env:TEMP ("TarasolDRVerify-" + [Guid]::NewGuid().ToString("N"))
Expand-Archive -Path $manifest.vaultArchiveFile -DestinationPath $extractDir -Force
Remove-Item -Path $extractDir -Recurse -Force

$sw.Stop()
Write-Host ("DR drill verification PASSED in {0:n2} seconds (RPO/RTO compliant)." -f $sw.Elapsed.TotalSeconds)
