#Requires -Version 5.1
<#
.SYNOPSIS
    Unified build, package, publish, and rollback script for Tarasol Desktop (Velopack, win-x64, self-contained, per-user).
    Zero secrets in repo: optional Authenticode code signing reads exclusively from environment variables:
      - TARASOL_SIGN_PFX            (path to .pfx outside repository)
      - TARASOL_SIGN_PASSWORD       (certificate password)
      - TARASOL_SIGN_TIMESTAMP_URL  (optional; omit on fully offline LAN)
      - TARASOL_SIGN_PARAMS         (optional raw signtool arguments overriding the above)

.EXAMPLE (Publish new version with delta + Arabic release notes):
    .\Publish-DesktopUpdate.ps1 -Version "2.3.1" -ReleaseNotesAr "إصلاحات أمنية وتحسين سرعة الطباعة."

.EXAMPLE (Rollback live feed to previous archived version):
    .\Publish-DesktopUpdate.ps1 -RollbackTo "2.3.0"
#>
[CmdletBinding(DefaultParameterSetName = "Publish")]
param(
    [Parameter(ParameterSetName = "Publish", Mandatory = $true)]
    [ValidatePattern("^\d+\.\d+\.\d+(-[0-9A-Za-z\.-]+)?$")]
    [string]$Version,

    [Parameter(ParameterSetName = "Publish")]
    [string]$ReleaseNotesAr = "",

    [Parameter(ParameterSetName = "Publish")]
    [string]$ReleaseNotesFile = "",

    [Parameter(ParameterSetName = "Publish")]
    [string]$MinSupportedVersion = "",

    [Parameter(ParameterSetName = "Rollback", Mandatory = $true)]
    [ValidatePattern("^\d+\.\d+\.\d+(-[0-9A-Za-z\.-]+)?$")]
    [string]$RollbackTo,

    [string]$UpdatesRoot = "",
    [string]$ArchiveRoot = "",
    [string]$PackId = "TarasolDesktop",
    [string]$MainExe = "Tarasol.Desktop.Wpf.exe",
    [string]$ApiBaseUrl = "",
    [string]$AdminBearerToken = "",
    [string[]]$NuGetSources = @()
)

$ErrorActionPreference = "Stop"

$tarasolRoot = Resolve-Path "$PSScriptRoot\..\.."
if ([string]::IsNullOrWhiteSpace($UpdatesRoot)) {
    $UpdatesRoot = Join-Path $tarasolRoot "dist-release\updates"
}
if ([string]::IsNullOrWhiteSpace($ArchiveRoot)) {
    $ArchiveRoot = Join-Path $tarasolRoot "dist-release\updates-archive"
}

$dotnetRoot = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet"
if (Test-Path (Join-Path $dotnetRoot "dotnet.exe")) {
    $env:DOTNET_ROOT = $dotnetRoot
    $env:PATH = "$dotnetRoot;$env:PATH"
    $dotnet = Join-Path $dotnetRoot "dotnet.exe"
} else {
    $dotnet = "dotnet"
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Update-ServerPolicy {
    param(
        [string]$BaseUrl,
        [string]$Token,
        [hashtable]$Settings
    )
    if ([string]::IsNullOrWhiteSpace($BaseUrl) -or [string]::IsNullOrWhiteSpace($Token)) {
        return
    }
    $headers = @{ Authorization = "Bearer $Token" }
    $normalizedBase = $BaseUrl.TrimEnd("/")
    foreach ($kv in $Settings.GetEnumerator()) {
        if ($null -eq $kv.Value) { continue }
        $body = (@{ key = $kv.Key; value = [string]$kv.Value } | ConvertTo-Json)
        $bytes = $utf8NoBom.GetBytes($body)
        Invoke-RestMethod -Method Put -Uri "$normalizedBase/api/admin/config/settings" -Headers $headers -ContentType "application/json; charset=utf-8" -Body $bytes | Out-Null
        Write-Host "Updated server setting: $($kv.Key) = $($kv.Value)"
    }
}

# ── ROLLBACK MODE ────────────────────────────────────────────────────────────
if ($PSCmdlet.ParameterSetName -eq "Rollback") {
    $targetArchive = Join-Path $ArchiveRoot $RollbackTo
    if (-not (Test-Path $targetArchive)) {
        throw "Archived release not found for version '$RollbackTo' at: $targetArchive"
    }

    $staging = Join-Path $env:TEMP "tarasol-rollback-$([Guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Force -Path $staging, $UpdatesRoot | Out-Null
    try {
        Copy-Item (Join-Path $targetArchive "*") $staging -Recurse -Force
        # Validate feed index exists before touching live directory
        if (-not (Test-Path (Join-Path $staging "releases.win.json"))) {
            throw "Archived release '$RollbackTo' is missing releases.win.json."
        }

        # Atomic-style swap: remove stale release files, copy archived release into live UpdatesRoot
        Get-ChildItem -Path $UpdatesRoot -File -ErrorAction SilentlyContinue | Remove-Item -Force
        Copy-Item (Join-Path $staging "*") $UpdatesRoot -Recurse -Force

        # Update local metadata manifest for auditability
        $meta = [ordered]@{
            activeVersion = $RollbackTo
            allowDowngrade = $true
            rolledBackAtUtc = (Get-Date).ToUniversalTime().ToString("O")
        }
        [System.IO.File]::WriteAllText((Join-Path $UpdatesRoot "tarasol-release-meta.json"), ($meta | ConvertTo-Json), $utf8NoBom)

        $serverSettings = @{
            "Client.LatestVersion" = $RollbackTo
            "Client.MinSupportedVersion" = $RollbackTo
            "Client.AllowDowngrade" = "true"
        }
        if (-not [string]::IsNullOrWhiteSpace($ApiBaseUrl) -and -not [string]::IsNullOrWhiteSpace($AdminBearerToken)) {
            Update-ServerPolicy -BaseUrl $ApiBaseUrl -Token $AdminBearerToken -Settings $serverSettings
        } else {
            Write-Host ""
            Write-Host "NEXT STEP (Admin Panel / API): Set these SystemSettings on the server so clients downgrade safely:"
            Write-Host "  Client.LatestVersion       = $RollbackTo"
            Write-Host "  Client.MinSupportedVersion = $RollbackTo"
            Write-Host "  Client.AllowDowngrade      = true"
        }

        Write-Host "ROLLBACK_READY: Live feed restored to version $RollbackTo at $UpdatesRoot"
    } finally {
        Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
    exit 0
}

# ── PUBLISH MODE ─────────────────────────────────────────────────────────────
$vpkCmd = Get-Command vpk -ErrorAction SilentlyContinue
if (-not $vpkCmd) {
    $dotnetTools = Join-Path $env:USERPROFILE ".dotnet\tools\vpk.exe"
    if (Test-Path $dotnetTools) {
        $vpkExe = $dotnetTools
    } else {
        throw "Velopack CLI (vpk) is not installed on this build machine. Install once online via: dotnet tool install --global vpk"
    }
} else {
    $vpkExe = $vpkCmd.Source
}

$workDir = Join-Path $env:TEMP "tarasol-vpk-$Version-$([Guid]::NewGuid().ToString('N').Substring(0,8))"
$publishDir = Join-Path $workDir "publish"
$outPackDir = Join-Path $workDir "releases"
$notesPath = $ReleaseNotesFile

New-Item -ItemType Directory -Force -Path $publishDir, $outPackDir, $UpdatesRoot, $ArchiveRoot | Out-Null

try {
    if ([string]::IsNullOrWhiteSpace($notesPath) -or -not (Test-Path $notesPath)) {
        $notesPath = Join-Path $workDir "release-notes.md"
        $text = if ([string]::IsNullOrWhiteSpace($ReleaseNotesAr)) { "إصدار نظام تراسل رقم $Version." } else { $ReleaseNotesAr }
        [System.IO.File]::WriteAllText($notesPath, $text, $utf8NoBom)
    }

    Write-Host "[1/4] Publishing Tarasol.Desktop.Wpf $Version (Release, win-x64, self-contained)..."
    $csproj = Join-Path $tarasolRoot "frontend\src\Tarasol.Desktop.Wpf\Tarasol.Desktop.Wpf.csproj"
    $restoreSources = @()
    if ($NuGetSources.Count -gt 0) {
        $restoreSources = $NuGetSources
    } elseif (Test-Path "C:\NuGetPackages") {
        $restoreSources = @("C:\NuGetPackages", (Join-Path $env:USERPROFILE ".nuget\packages"))
    }
    if ($restoreSources.Count -gt 0) {
        $restoreArgs = @("restore", $csproj, "-r", "win-x64", "--ignore-failed-sources")
        foreach ($src in $restoreSources) { $restoreArgs += @("--source", $src) }
        & $dotnet @restoreArgs
        if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed ($LASTEXITCODE)." }
        & $dotnet publish $csproj -c Release -r win-x64 --self-contained true --no-restore -p:PublishSingleFile=false -p:Version=$Version -p:AssemblyVersion="$Version.0" -p:FileVersion="$Version.0" -o $publishDir
    } else {
        & $dotnet publish $csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:Version=$Version -p:AssemblyVersion="$Version.0" -p:FileVersion="$Version.0" -o $publishDir
    }
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }

    # Never ship dev appsettings.json inside Velopack payload
    Remove-Item (Join-Path $publishDir "appsettings.json") -Force -ErrorAction SilentlyContinue

    # Carry forward previous releases so vpk generates compact delta .nupkg packages
    $existingFeed = Join-Path $UpdatesRoot "releases.win.json"
    if (Test-Path $existingFeed) {
        Write-Host "[2/4] Carrying forward previous feed files for delta generation..."
        Copy-Item (Join-Path $UpdatesRoot "*") $outPackDir -Recurse -Force -Exclude "tarasol-release-meta.json", "checksums.sha256"
    } else {
        Write-Host "[2/4] No prior feed found; generating initial full package..."
    }

    $iconPath = Join-Path $tarasolRoot "frontend\src\Tarasol.Desktop.Wpf\Assets\Brand\TarasulDesktop.ico"
    $vpkArgs = @(
        "pack",
        "--packId", $PackId,
        "--packVersion", $Version,
        "--packDir", $publishDir,
        "--mainExe", $MainExe,
        "--runtime", "win-x64",
        "--outputDir", $outPackDir,
        "--packTitle", "نظام تراسل",
        "--packAuthors", "نظام تراسل للمراسلات الإدارية",
        "--icon", $iconPath,
        "--releaseNotes", $notesPath,
        "--delta", "BestSpeed",
        "--noPortable"
    )

    # Optional Authenticode signing — strictly from env vars outside repository
    $signParams = $env:TARASOL_SIGN_PARAMS
    if ([string]::IsNullOrWhiteSpace($signParams) -and -not [string]::IsNullOrWhiteSpace($env:TARASOL_SIGN_PFX)) {
        if (-not (Test-Path $env:TARASOL_SIGN_PFX)) {
            throw "TARASOL_SIGN_PFX points to a missing file: $($env:TARASOL_SIGN_PFX)"
        }
        $signParams = "/td sha256 /fd sha256 /f `"$($env:TARASOL_SIGN_PFX)`""
        if (-not [string]::IsNullOrWhiteSpace($env:TARASOL_SIGN_PASSWORD)) {
            $signParams += " /p `"$($env:TARASOL_SIGN_PASSWORD)`""
        }
        if (-not [string]::IsNullOrWhiteSpace($env:TARASOL_SIGN_TIMESTAMP_URL)) {
            $signParams += " /tr `"$($env:TARASOL_SIGN_TIMESTAMP_URL)`""
        }
    }
    if (-not [string]::IsNullOrWhiteSpace($signParams)) {
        Write-Host "Code signing enabled via environment variables."
        $vpkArgs += @("--signParams", $signParams)
    } else {
        Write-Warning "Code signing NOT configured (TARASOL_SIGN_PFX / TARASOL_SIGN_PARAMS not set). Binaries will be unsigned."
    }

    Write-Host "[3/4] Running vpk pack..."
    & $vpkExe @vpkArgs
    if ($LASTEXITCODE -ne 0) { throw "vpk pack failed ($LASTEXITCODE)." }

    # Publish to live UpdatesRoot and snapshot version archive for rollback
    Write-Host "[4/4] Publishing feed to $UpdatesRoot and archiving to $ArchiveRoot\$Version..."
    $verArchive = Join-Path $ArchiveRoot $Version
    if (Test-Path $verArchive) { Remove-Item $verArchive -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $verArchive | Out-Null

    Copy-Item (Join-Path $outPackDir "*") $UpdatesRoot -Recurse -Force
    Copy-Item (Join-Path $outPackDir "*") $verArchive -Recurse -Force

    # Generate SHA-256 checksums for integrity verification
    $checksumLines = Get-ChildItem -Path $UpdatesRoot -File | Where-Object { $_.Extension -in @(".exe", ".nupkg", ".json") } | Sort-Object Name | ForEach-Object {
        $h = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
        "$h  $($_.Name)"
    }
    [System.IO.File]::WriteAllLines((Join-Path $UpdatesRoot "checksums.sha256"), $checksumLines, $utf8NoBom)

    $serverSettings = @{
        "Client.LatestVersion" = $Version
        "Client.AllowDowngrade" = "false"
    }
    if (-not [string]::IsNullOrWhiteSpace($ReleaseNotesAr)) {
        $serverSettings["Client.ReleaseNotesAr"] = $ReleaseNotesAr
    }
    if (-not [string]::IsNullOrWhiteSpace($MinSupportedVersion)) {
        $serverSettings["Client.MinSupportedVersion"] = $MinSupportedVersion
    }

    if (-not [string]::IsNullOrWhiteSpace($ApiBaseUrl) -and -not [string]::IsNullOrWhiteSpace($AdminBearerToken)) {
        Update-ServerPolicy -BaseUrl $ApiBaseUrl -Token $AdminBearerToken -Settings $serverSettings
    } else {
        Write-Host ""
        Write-Host "NEXT STEP (Admin Panel / API): Update SystemSettings on server if needed:"
        Write-Host "  Client.LatestVersion       = $Version"
        Write-Host "  Client.AllowDowngrade      = false"
        if (-not [string]::IsNullOrWhiteSpace($MinSupportedVersion)) {
            Write-Host "  Client.MinSupportedVersion = $MinSupportedVersion"
        }
    }

    Write-Host "VELOPACK_RELEASE_READY: $Version at $UpdatesRoot"
} finally {
    Remove-Item $workDir -Recurse -Force -ErrorAction SilentlyContinue
}
