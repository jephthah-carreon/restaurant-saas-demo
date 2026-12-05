<#
.SYNOPSIS
Trusts the Caddy local root CA for the current Windows user, so browsers accept the local HTTPS hosts.
.DESCRIPTION
Copies the root certificate out of the running caddy container and adds it to the current user's
Trusted Root store. Windows asks you to confirm. Running it again changes nothing.
#>
$ErrorActionPreference = 'Stop'

$compose = Join-Path $PSScriptRoot '..\docker-compose.yml'
$rootFile = Join-Path ([IO.Path]::GetTempPath()) "caddy-local-root-$PID.crt"

try {
    docker compose -f $compose cp caddy:/data/caddy/pki/authorities/local/root.crt $rootFile
    if ($LASTEXITCODE -ne 0) { throw 'Could not copy the root certificate. Start the stack first: docker compose up -d --wait' }

    $cert = [Security.Cryptography.X509Certificates.X509Certificate2]::new($rootFile)
    if (Get-ChildItem Cert:\CurrentUser\Root | Where-Object Thumbprint -EQ $cert.Thumbprint) {
        Write-Output "Already trusted: $($cert.Subject) ($($cert.Thumbprint))"
        return
    }

    $certutil = certutil -user -addstore Root $rootFile 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "certutil failed with exit code ${LASTEXITCODE}: $($certutil.Trim())" }
    Write-Output "Trusted: $($cert.Subject) ($($cert.Thumbprint))"
}
finally {
    Remove-Item $rootFile -ErrorAction SilentlyContinue
}
