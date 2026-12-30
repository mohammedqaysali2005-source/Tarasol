#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Deploys signed Tarasol Desktop MSIX package silently to employee workstations via GPO (no AD auth coupling).
#>
param(
    [string]$AppInstallerUri = "https://tarasol.local/install/Tarasol.Desktop.appinstaller",
    [string]$OfflineBundlePath = "",
    [string]$ApiBaseUrl = ""
)

$ErrorActionPreference = "Stop"

if (-not [string]::IsNullOrWhiteSpace($ApiBaseUrl)) {
    $parsedApiBaseUrl = $null
    if (-not [Uri]::TryCreate($ApiBaseUrl, [UriKind]::Absolute, [ref]$parsedApiBaseUrl) -or
        $parsedApiBaseUrl.Scheme -notin @("http", "https")) {
        throw "ApiBaseUrl must be an absolute HTTP or HTTPS URL."
    }
}

if (-not [string]::IsNullOrWhiteSpace($OfflineBundlePath) -and (Test-Path $OfflineBundlePath)) {
    Add-AppxProvisionedPackage -Online -PackagePath $OfflineBundlePath -SkipLicense
} else {
    Add-AppxPackage -AppInstallerFile $AppInstallerUri
}

if (-not [string]::IsNullOrWhiteSpace($ApiBaseUrl)) {
    $policyPath = "HKLM:\SOFTWARE\Policies\Tarasol"
    New-Item -Path $policyPath -Force | Out-Null
    New-ItemProperty -Path $policyPath -Name "ApiBaseUrl" -Value $parsedApiBaseUrl.AbsoluteUri.TrimEnd("/") -PropertyType String -Force | Out-Null
}

Write-Host "Tarasol Desktop provisioned successfully for workstation use."
