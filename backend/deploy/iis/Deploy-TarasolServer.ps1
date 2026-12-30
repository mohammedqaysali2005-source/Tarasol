#Requires -RunAsAdministrator
#Requires -Version 5.1
<#
.SYNOPSIS
    Deploys Tarasol Production Server on Windows Server + IIS + SQL Server (LAN).
    Same-origin architecture:
      - TarasolAdmin IIS Site (port 443 HTTPS or 80 HTTP with -AllowHttpOnly) serves static SPA from AdminPublishPath
        and reverse-proxies /api, /hubs (WebSockets), and /health to internal TarasolApi (127.0.0.1:5000).
    Generates cryptographically random secrets directly on the server (never committed to repo),
    locks NTFS ACLs, initializes SQL Server schemas/migrations/views, and registers Task Scheduler backups.
#>
[CmdletBinding()]
param(
    [string]$SiteHostName = "",
    [string]$DataRoot = "D:\TarasolData",
    [string]$ApiPublishPath = "C:\inetpub\TarasolApi",
    [string]$AdminPublishPath = "C:\inetpub\TarasolAdmin",
    [string]$SqlServerInstance = "localhost",
    [string]$DatabaseName = "TarasolDb",
    [ValidateSet("Windows", "SqlLogin")]
    [string]$SqlAuthMode = "Windows",
    [string]$SqlUser = "",
    [string]$NasBackupRoot = "",
    [int]$ApiInternalPort = 5000,
    [int]$PublicPort = 0,
    [string]$CertThumbprint = "",
    [switch]$GenerateSelfSignedCert,
    [switch]$AllowHttpOnly,
    [switch]$SkipBackupTasks,
    [switch]$PreserveExistingSecrets = $true,
    [string]$DeploySqlDir = ""
)

$ErrorActionPreference = "Stop"

# Interactive prompts when key server details are omitted
if ([string]::IsNullOrWhiteSpace($SiteHostName)) {
    $SiteHostName = Read-Host "أدخل اسم السيرفر أو عنوان IP على الشبكة الداخلية (مثال: tarasol.local أو 192.168.1.50)"
}
$SiteHostName = $SiteHostName.Trim()
if ([string]::IsNullOrWhiteSpace($SiteHostName)) { throw "SiteHostName is required." }

if ($PublicPort -le 0) {
    $PublicPort = if ($AllowHttpOnly) { 80 } else { 443 }
}

if ($AllowHttpOnly) {
    Write-Warning "===================================================================="
    Write-Warning "تحذير أمني: وضع HTTP بدون شهادة TLS مفعّل (-AllowHttpOnly)."
    Write-Warning "ستُرسل كلمات المرور ورموز JWT وSigning PIN بنص مكشوف على الشبكة الداخلية."
    Write-Warning "يوصى بشدة بتفعيل HTTPS عبر شهادة داخلية أو موقعة ذاتياً (-GenerateSelfSignedCert)."
    Write-Warning "===================================================================="
}

$scheme = if ($AllowHttpOnly) { "http" } else { "https" }
$publicOrigin = if (($scheme -eq "https" -and $PublicPort -eq 443) -or ($scheme -eq "http" -and $PublicPort -eq 80)) {
    "${scheme}://${SiteHostName}"
} else {
    "${scheme}://${SiteHostName}:${PublicPort}"
}

if ([string]::IsNullOrWhiteSpace($DeploySqlDir)) {
    $DeploySqlDir = Join-Path (Split-Path -Parent $PSScriptRoot) "sql"
}
$backupScriptPath = Join-Path (Split-Path -Parent $PSScriptRoot) "backup\run-unified-backup.ps1"

# 1. Create data directories & secure NTFS ACLs
$vaultDir = Join-Path $DataRoot "Vault"
$stagingDir = Join-Path $DataRoot "Staging"
$backupsDir = Join-Path $DataRoot "Backups"
$updatesDir = Join-Path $DataRoot "Updates"
$updatesArchiveDir = Join-Path $DataRoot "Updates-Archive"
$apiLogsDir = Join-Path $ApiPublishPath "logs"
New-Item -ItemType Directory -Force -Path $vaultDir, $stagingDir, $backupsDir, $updatesDir, $updatesArchiveDir, $apiLogsDir | Out-Null

Write-Host "[1/8] Checking IIS modules & ASP.NET Core 8 Hosting Bundle..."
Import-Module WebAdministration -ErrorAction Stop

$hasAncm = Get-WebGlobalModule -Name "AspNetCoreModuleV2" -ErrorAction SilentlyContinue
if (-not $hasAncm) {
    throw "ASP.NET Core 8 Hosting Bundle (AspNetCoreModuleV2) is not installed on IIS."
}
$hasRewrite = Get-WebGlobalModule -Name "RewriteModule" -ErrorAction SilentlyContinue
if (-not $hasRewrite) {
    throw "IIS URL Rewrite Module 2.1 is required for same-origin /api and /hubs reverse proxy."
}

# Enable WebSockets & ARR proxy if ARR is installed
try {
    Set-WebConfigurationProperty -PSPath "MACHINE/WEBROOT/APPHOST" -Filter "system.webServer/proxy" -Name "enabled" -Value "True" -ErrorAction SilentlyContinue
    Set-WebConfigurationProperty -PSPath "MACHINE/WEBROOT/APPHOST" -Filter "system.webServer/webSocket" -Name "enabled" -Value "True" -ErrorAction SilentlyContinue
} catch {
    Write-Warning "Could not auto-enable ARR proxy/WebSocket at MACHINE level; verify ARR 3.0 & WebSocket Protocol feature are installed."
}

# 2. Generate or preserve production secrets on the server ONLY
Write-Host "[2/8] Configuring server-local secrets in appsettings.Production.json..."
$prodConfigPath = Join-Path $ApiPublishPath "appsettings.Production.json"
$existingConfig = $null
if ($PreserveExistingSecrets -and (Test-Path $prodConfigPath)) {
    try { $existingConfig = Get-Content -Raw -Encoding UTF8 $prodConfigPath | ConvertFrom-Json } catch { $existingConfig = $null }
}

function New-RandomBase64Key([int]$bytesLen) {
    $buf = New-Object byte[] $bytesLen
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($buf)
    return [Convert]::ToBase64String($buf)
}

$jwtKey = if ($existingConfig -and $existingConfig.Jwt.SigningKey -and $existingConfig.Jwt.SigningKey -notmatch "^<") {
    $existingConfig.Jwt.SigningKey
} else { New-RandomBase64Key 48 }

$vaultKey = if ($existingConfig -and $existingConfig.Vault.MasterKeyBase64 -and $existingConfig.Vault.MasterKeyBase64 -notmatch "^<") {
    $existingConfig.Vault.MasterKeyBase64
} else { New-RandomBase64Key 32 }

$qrSecret = if ($existingConfig -and $existingConfig.Security.QrHmacSecret -and $existingConfig.Security.QrHmacSecret -notmatch "^<") {
    $existingConfig.Security.QrHmacSecret
} else { New-RandomBase64Key 48 }

if ($SqlAuthMode -eq "SqlLogin") {
    if ([string]::IsNullOrWhiteSpace($SqlUser)) {
        $SqlUser = Read-Host "أدخل اسم مستخدم SQL Server"
    }
    $secPwd = Read-Host "أدخل كلمة مرور SQL Server لـ ($SqlUser)" -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secPwd)
    try { $plainSqlPwd = [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
    $connStr = "Server=$SqlServerInstance;Database=$DatabaseName;User Id=$SqlUser;Password=$plainSqlPwd;Encrypt=True;TrustServerCertificate=True;"
} else {
    $connStr = "Server=$SqlServerInstance;Database=$DatabaseName;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;"
}

$prodObj = [ordered]@{
    ConnectionStrings = @{ DefaultConnection = $connStr }
    Jwt = @{
        Issuer = "Tarasol.Api"
        Audience = "Tarasol.Clients"
        SigningKey = $jwtKey
        AccessTokenMinutes = 15
        RefreshTokenHours = 8
        AbsoluteSessionHours = 24
    }
    Vault = @{
        RootPath = $vaultDir
        StagingRootPath = $stagingDir
        MasterKeyBase64 = $vaultKey
        CurrentKeyVersionId = 1
        PreviousMasterKeyBase64 = if ($existingConfig.Vault.PreviousMasterKeyBase64) { [string]$existingConfig.Vault.PreviousMasterKeyBase64 } else { "" }
    }
    Security = @{ QrHmacSecret = $qrSecret }
    Backups = @{
        RootPath = $backupsDir
        RetentionDays = 30
    }
    Cors = @{ AllowedOrigins = @($publicOrigin) }
    ForwardedHeaders = @{ KnownProxies = @() }
    Database = @{ AutoInitializeOnStartup = $false }
    AllowedHosts = "$SiteHostName;localhost;127.0.0.1"
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($prodConfigPath, ($prodObj | ConvertTo-Json -Depth 6), $utf8NoBom)

# 3. Create IIS AppPools & Sites
Write-Host "[3/8] Configuring IIS AppPools and Sites (TarasolApi internal + TarasolAdmin public)..."
$apiPool = "TarasolApiPool"
if (-not (Test-Path "IIS:\AppPools\$apiPool")) {
    New-WebAppPool -Name $apiPool | Out-Null
}
Set-ItemProperty "IIS:\AppPools\$apiPool" -Name "managedRuntimeVersion" -Value ""
Set-ItemProperty "IIS:\AppPools\$apiPool" -Name "startMode" -Value "AlwaysRunning"
Set-ItemProperty "IIS:\AppPools\$apiPool" -Name "processModel.idleTimeout" -Value ([TimeSpan]::Zero)

# Lock NTFS ACLs on secrets & data folders strictly to SYSTEM, Administrators, and TarasolApiPool
$aclTarget = "IIS AppPool\$apiPool"
foreach ($dir in @($vaultDir, $stagingDir, $backupsDir, $apiLogsDir)) {
    & icacls $dir /grant "${aclTarget}:(OI)(CI)M" /Q | Out-Null
}
& icacls $prodConfigPath /inheritance:r /grant:r "SYSTEM:(F)" "Administrators:(F)" "${aclTarget}:(R)" /Q | Out-Null

# Internal API site bound strictly to 127.0.0.1
if (Test-Path "IIS:\Sites\TarasolApi") { Remove-Website -Name "TarasolApi" }
New-Website -Name "TarasolApi" -PhysicalPath $ApiPublishPath -ApplicationPool $apiPool -IPAddress "127.0.0.1" -Port $ApiInternalPort -HostHeader "" | Out-Null

# Public Admin SPA site (also proxies /api, /hubs, /health to 127.0.0.1:$ApiInternalPort)
if (-not (Test-Path $AdminPublishPath)) { throw "AdminPublishPath does not exist: $AdminPublishPath" }
$adminConfigJson = @{ apiBaseUrl = "" } | ConvertTo-Json
[System.IO.File]::WriteAllText((Join-Path $AdminPublishPath "config.json"), $adminConfigJson, $utf8NoBom)

# Update proxy port inside admin-panel web.config if non-5000
$adminWebConfig = Join-Path $AdminPublishPath "web.config"
if (Test-Path $adminWebConfig) {
    $wc = Get-Content -Raw -Encoding UTF8 $adminWebConfig
    $wc = $wc -replace "http://127\.0\.0\.1:\d+/", "http://127.0.0.1:${ApiInternalPort}/"
    if (-not $AllowHttpOnly -and $wc -notmatch "Strict-Transport-Security") {
        $wc = $wc -replace "(<add name=""Referrer-Policy""[^>]*/>)", "`$1`r`n        <add name=""Strict-Transport-Security"" value=""max-age=31536000; includeSubDomains"" />"
    } elseif ($AllowHttpOnly) {
        $wc = $wc -replace "\s*<add name=""Strict-Transport-Security""[^/>]*/>", ""
    }
    Set-Content -Path $adminWebConfig -Value $wc -Encoding UTF8
}

$adminPool = "TarasolAdminPool"
if (-not (Test-Path "IIS:\AppPools\$adminPool")) {
    New-WebAppPool -Name $adminPool | Out-Null
}
Set-ItemProperty "IIS:\AppPools\$adminPool" -Name "managedRuntimeVersion" -Value ""

if (Test-Path "IIS:\Sites\TarasolAdmin") { Remove-Website -Name "TarasolAdmin" }
if ($AllowHttpOnly) {
    New-Website -Name "TarasolAdmin" -PhysicalPath $AdminPublishPath -ApplicationPool $adminPool -Port $PublicPort | Out-Null
} else {
    if ([string]::IsNullOrWhiteSpace($CertThumbprint) -and $GenerateSelfSignedCert) {
        Write-Host "Generating internal Self-Signed TLS certificate for $SiteHostName (5 years)..."
        $parsedIp = $null
        if ([System.Net.IPAddress]::TryParse($SiteHostName, [ref]$parsedIp)) {
            $cert = New-SelfSignedCertificate -Subject "CN=$SiteHostName" -TextExtension @("2.5.29.17={text}IPAddress=$SiteHostName&DNS=localhost") -CertStoreLocation "Cert:\LocalMachine\My" -NotAfter (Get-Date).AddYears(5) -FriendlyName "Tarasol LAN TLS"
        } else {
            $cert = New-SelfSignedCertificate -DnsName $SiteHostName, "localhost" -CertStoreLocation "Cert:\LocalMachine\My" -NotAfter (Get-Date).AddYears(5) -FriendlyName "Tarasol LAN TLS"
        }
        $CertThumbprint = $cert.Thumbprint
        $cerPath = Join-Path $DataRoot "Tarasol-RootCert.cer"
        Export-Certificate -Cert $cert -FilePath $cerPath | Out-Null
        Write-Host "Exported public certificate for workstations: $cerPath"
    }
    if ([string]::IsNullOrWhiteSpace($CertThumbprint)) {
        throw "Provide -CertThumbprint, pass -GenerateSelfSignedCert, or explicitly pass -AllowHttpOnly."
    }
    New-Website -Name "TarasolAdmin" -PhysicalPath $AdminPublishPath -ApplicationPool $adminPool -Port $PublicPort -Ssl | Out-Null
    $binding = Get-WebBinding -Name "TarasolAdmin" -Protocol "https"
    $binding.AddSslCertificate($CertThumbprint, "My")
}

# Mount /updates virtual directory pointing to D:\TarasolData\Updates (read-only to TarasolAdminPool)
$adminAclTarget = "IIS AppPool\$adminPool"
& icacls $updatesDir /grant "${adminAclTarget}:(OI)(CI)RX" /Q | Out-Null
if (-not (Get-WebVirtualDirectory -Site "TarasolAdmin" -Name "updates" -ErrorAction SilentlyContinue)) {
    New-WebVirtualDirectory -Site "TarasolAdmin" -Name "updates" -PhysicalPath $updatesDir | Out-Null
}

# 4. Firewall rules
Write-Host "[4/8] Applying Windows Firewall LAN rules..."
$fwName = "Tarasol Web $PublicPort"
if (-not (Get-NetFirewallRule -DisplayName $fwName -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName $fwName -Direction Inbound -Protocol TCP -LocalPort $PublicPort -Action Allow -Profile Domain,Private | Out-Null
}
if (-not (Get-NetFirewallRule -DisplayName "Tarasol Block Remote SQL 1433" -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName "Tarasol Block Remote SQL 1433" -Direction Inbound -Protocol TCP -LocalPort 1433 -Action Block -Profile Domain,Private,Public | Out-Null
}

# 5. Initialize SQL Server database (00_init_database.sql)
Write-Host "[5/8] Initializing SQL Server database '$DatabaseName' on '$SqlServerInstance'..."
$sqlAuthArgs = if ($SqlAuthMode -eq "SqlLogin") {
    $env:SQLCMDPASSWORD = $plainSqlPwd
    @("-U", $SqlUser)
} else {
    @("-E")
}
try {
    $initSqlFile = Join-Path $DeploySqlDir "00_init_database.sql"
    if (Test-Path $initSqlFile) {
        $tmpInit = Join-Path $env:TEMP "tarasol-init-$([Guid]::NewGuid().ToString('N')).sql"
        (Get-Content -Raw -Encoding UTF8 $initSqlFile) -replace "\[TarasolDb\]", "[$($DatabaseName.Replace(']', ']]'))]" -replace "N'TarasolDb'", "N'$($DatabaseName.Replace("'", "''"))'" | Set-Content -Path $tmpInit -Encoding UTF8
        try { & sqlcmd -S $SqlServerInstance @sqlAuthArgs -b -f 65001 -i $tmpInit; if ($LASTEXITCODE -ne 0) { throw "00_init_database.sql failed" } }
        finally { Remove-Item $tmpInit -Force -ErrorAction SilentlyContinue }
    }

    # 6. Run EF Core Migrations & Core Seed (--seed only, 0 users!)
    Write-Host "[6/8] Applying EF Core migrations (--seed only)..."
    $env:ASPNETCORE_ENVIRONMENT = "Production"
    Push-Location $ApiPublishPath
    try {
        & dotnet ".\Tarasol.Api.dll" --seed
        if ($LASTEXITCODE -ne 0) { throw "Tarasol.Api.dll --seed failed with exit code $LASTEXITCODE" }
    } finally { Pop-Location }

    # 7. Apply Post-Migration SQL Permissions, Triggers & Views (01_audit_permissions_and_views.sql)
    $viewsSqlFile = Join-Path $DeploySqlDir "01_audit_permissions_and_views.sql"
    if (Test-Path $viewsSqlFile) {
        Write-Host "[7/8] Applying append-only audit triggers, permissions, and reporting views..."
        $tmpViews = Join-Path $env:TEMP "tarasol-views-$([Guid]::NewGuid().ToString('N')).sql"
        (Get-Content -Raw -Encoding UTF8 $viewsSqlFile) -replace "\[TarasolDb\]", "[$($DatabaseName.Replace(']', ']]'))]" | Set-Content -Path $tmpViews -Encoding UTF8
        try { & sqlcmd -S $SqlServerInstance @sqlAuthArgs -b -f 65001 -i $tmpViews; if ($LASTEXITCODE -ne 0) { throw "01_audit_permissions_and_views.sql failed" } }
        finally { Remove-Item $tmpViews -Force -ErrorAction SilentlyContinue }
    }
    if ($SqlAuthMode -eq "Windows") {
        $isLocalSql = ($SqlServerInstance -match "^(localhost|\.|127\.0\.0\.1|\(local\)|$env:COMPUTERNAME)(\\|$)") -or ($SqlServerInstance -eq $env:COMPUTERNAME)
        if ($isLocalSql) {
            Write-Host "Granting local SQL Server access to IIS AppPool\$apiPool (append-only audit preserved)..."
            $safeDb = $DatabaseName.Replace("]", "]]")
            $poolSql = @"
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'IIS AppPool\$apiPool')
    CREATE LOGIN [IIS AppPool\$apiPool] FROM WINDOWS;
USE [$safeDb];
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'IIS AppPool\$apiPool')
    CREATE USER [IIS AppPool\$apiPool] FOR LOGIN [IIS AppPool\$apiPool];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[iam]     TO [IIS AppPool\$apiPool];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[core]    TO [IIS AppPool\$apiPool];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dms]     TO [IIS AppPool\$apiPool];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[config]  TO [IIS AppPool\$apiPool];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[ops]     TO [IIS AppPool\$apiPool];
GRANT SELECT, INSERT                 ON SCHEMA::[reports] TO [IIS AppPool\$apiPool];
GRANT UPDATE, DELETE ON [reports].[ReportDefinitions]     TO [IIS AppPool\$apiPool];
GRANT SELECT, INSERT                 ON SCHEMA::[audit]   TO [IIS AppPool\$apiPool];
GRANT CREATE SEQUENCE                                     TO [IIS AppPool\$apiPool];
GRANT ALTER ON SCHEMA::[core]                             TO [IIS AppPool\$apiPool];
GRANT EXECUTE ON [core].[RevokeDigitalSignaturesForReissue] TO [IIS AppPool\$apiPool];
DENY  UPDATE, DELETE                 ON SCHEMA::[audit]   TO [IIS AppPool\$apiPool];
DENY  UPDATE, DELETE ON [reports].[DocumentPrintLogs]     TO [IIS AppPool\$apiPool];
DENY  UPDATE, DELETE ON [core].[DigitalSignatures]        TO [IIS AppPool\$apiPool];
"@
            & sqlcmd -S $SqlServerInstance -E -b -f 65001 -Q $poolSql
            if ($LASTEXITCODE -ne 0) { Write-Warning "Could not grant IIS AppPool SQL permissions automatically; verify DBA login mapping." }
        } else {
            Write-Warning "SQL Server ($SqlServerInstance) appears remote while using Windows Auth. Grant the IIS server's domain account (DOMAIN\SERVER$) equivalent permissions (matching TarasolAppUser + CREATE SEQUENCE / ALTER ON SCHEMA::[core]) on [$DatabaseName]."
        }
    }
} finally {
    if ($env:SQLCMDPASSWORD) { Remove-Item Env:\SQLCMDPASSWORD -ErrorAction SilentlyContinue }
    $plainSqlPwd = $null
}

# 8. Schedule 3-2-1 Unified Backups in Windows Task Scheduler
if (-not $SkipBackupTasks -and (Test-Path $backupScriptPath)) {
    Write-Host "[8/8] Registering automated Windows Task Scheduler backup jobs..."
    $commonArgs = "-NoProfile -ExecutionPolicy Bypass -File `"$backupScriptPath`" -SqlServerInstance `"$SqlServerInstance`" -DatabaseName `"$DatabaseName`" -VaultPath `"$vaultDir`" -LocalBackupRoot `"$backupsDir`""
    if (-not [string]::IsNullOrWhiteSpace($NasBackupRoot)) {
        $commonArgs += " -NasBackupRoot `"$NasBackupRoot`""
    }
    $tasks = @(
        @{ Name = "Tarasol-Backup-FULL"; Trigger = (New-ScheduledTaskTrigger -Daily -At 2:00AM); Job = "FULL" },
        @{ Name = "Tarasol-Backup-Diff"; Trigger = (New-ScheduledTaskTrigger -Once -At 8:00AM -RepetitionInterval (New-TimeSpan -Hours 6) -RepetitionDuration (New-TimeSpan -Days 3650)); Job = "Differential" },
        @{ Name = "Tarasol-Backup-Log";  Trigger = (New-ScheduledTaskTrigger -Once -At 12:05AM -RepetitionInterval (New-TimeSpan -Minutes 15) -RepetitionDuration (New-TimeSpan -Days 3650)); Job = "Log" }
    )
    if (-not [string]::IsNullOrWhiteSpace($NasBackupRoot)) {
        $tasks += @{ Name = "Tarasol-Backup-OffSite"; Trigger = (New-ScheduledTaskTrigger -Weekly -DaysOfWeek Wednesday -At 11:00PM); Job = "OffSite" }
    }
    foreach ($t in $tasks) {
        $action = New-ScheduledTaskAction -Execute "powershell.exe" -Argument "$commonArgs -JobType $($t.Job)"
        Register-ScheduledTask -TaskName $t.Name -Action $action -Trigger $t.Trigger -User "SYSTEM" -RunLevel Highest -Force | Out-Null
    }
}

Write-Host ""
Write-Host "===================================================================="
Write-Host "Tarasol Server deployment completed!"
Write-Host "Admin Portal URL : $publicOrigin"
Write-Host "Desktop Updates  : $publicOrigin/updates"
Write-Host "Health Check URL : $publicOrigin/health/ready"
Write-Host "Data Root        : $DataRoot"
Write-Host "Updates Folder   : $updatesDir (Archive: $updatesArchiveDir)"
Write-Host "Secrets file     : $prodConfigPath (ACL locked to SYSTEM/Admin/AppPool)"
if ($NasBackupRoot) { Write-Host "NAS Backup Copy  : $NasBackupRoot" }
Write-Host "IMPORTANT: Back up appsettings.Production.json securely offline (Vault key cannot be regenerated!)."
Write-Host "===================================================================="
