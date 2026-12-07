<#
.SYNOPSIS
Removes the Caddy local root CA from the current Windows user's Trusted Root store.
.DESCRIPTION
Reads the thumbprint from the running caddy container, or takes it from -Thumbprint once the
container or its volume is gone. Removes only that certificate.
#>
param(
    [ValidatePattern('^[0-9A-Fa-f]{40}$')]
    [string] $Thumbprint
)
$ErrorActionPreference = 'Stop'

if (-not $Thumbprint) {
    $compose = Join-Path $PSScriptRoot '..\docker-compose.yml'
    $rootFile = Join-Path ([IO.Path]::GetTempPath()) "caddy-local-root-$PID.crt"
    try {
        docker compose -f $compose cp caddy:/data/caddy/pki/authorities/local/root.crt $rootFile
        if ($LASTEXITCODE -ne 0) { throw "Could not read the root certificate from the caddy container. Pass -Thumbprint; list candidates with: Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -like 'CN=Caddy Local Authority*'" }
        $Thumbprint = [Security.Cryptography.X509Certificates.X509Certificate2]::new($rootFile).Thumbprint
    }
    finally {
        Remove-Item $rootFile -ErrorAction SilentlyContinue
    }
}

$cert = Get-ChildItem Cert:\CurrentUser\Root | Where-Object Thumbprint -EQ $Thumbprint
if (-not $cert) {
    Write-Output "Not trusted: $Thumbprint"
    return
}
if ($cert.Subject -notlike 'CN=Caddy Local Authority*') {
    throw "Not a Caddy local root CA, so nothing was removed: $($cert.Subject)"
}

$certutil = certutil -user -delstore Root $Thumbprint 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) { throw "certutil failed with exit code ${LASTEXITCODE}: $($certutil.Trim())" }
Write-Output "Removed: $($cert.Subject) ($Thumbprint)"
