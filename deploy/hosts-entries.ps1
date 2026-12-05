<#
.SYNOPSIS
Adds the local app hosts to the Windows hosts file, for tools that don't resolve *.localhost themselves.
.DESCRIPTION
Browsers and curl send every *.localhost name to this machine on their own. .http clients, .NET and Node use
Windows name resolution, which doesn't. This writes one marked block to the hosts file with the base domain,
admin and each tenant you pass, replacing the block from an earlier run; -Remove deletes it. Entries point at
127.0.0.1 only, because the stack publishes its ports there. Run it from an elevated PowerShell.
.EXAMPLE
powershell -ExecutionPolicy Bypass -File deploy\hosts-entries.ps1 -Tenants demo-tenant
#>
[CmdletBinding()]
param(
    [ValidatePattern('^[a-z0-9]([a-z0-9-]*[a-z0-9])?$')]
    [string[]] $Tenants = @(),
    [string] $BaseDomain = 'demo.localhost',
    [switch] $Remove
)
$ErrorActionPreference = 'Stop'

$identity = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $identity.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this from an elevated PowerShell: the hosts file needs administrator rights.'
}

$hostsFile = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'
$begin = '# restaurant-saas-demo begin'
$end = '# restaurant-saas-demo end'

$lines = [Collections.Generic.List[string]]::new()
$inBlock = $false
foreach ($line in [IO.File]::ReadAllLines($hostsFile)) {
    if ($line -eq $begin) { $inBlock = $true; continue }
    if ($line -eq $end) { $inBlock = $false; continue }
    if (-not $inBlock) { $lines.Add($line) }
}

if ($Remove) {
    Write-Output "Removed the restaurant-saas-demo entries from $hostsFile"
}
else {
    $names = @($BaseDomain, "admin.$BaseDomain") + @($Tenants | ForEach-Object { "$_.$BaseDomain" })
    $lines.Add($begin)
    foreach ($name in $names) { $lines.Add("127.0.0.1`t$name") }
    $lines.Add($end)
    Write-Output "Mapped to 127.0.0.1: $($names -join ', ')"
}

[IO.File]::WriteAllLines($hostsFile, $lines)
Clear-DnsClientCache
