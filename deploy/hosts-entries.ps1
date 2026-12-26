<#
.SYNOPSIS
Adds the local app hosts to the Windows hosts file, for tools that don't resolve *.localhost themselves.
.DESCRIPTION
Browsers and curl send every *.localhost name to this machine on their own. .http clients, .NET and Node use
Windows name resolution, which doesn't. This writes one marked block to the hosts file with the base domain,
admin, media and each tenant you pass, replacing the block from an earlier run; -Remove deletes it. Entries point at
127.0.0.1 only, because the stack publishes its ports there. Run it from an elevated PowerShell.
.EXAMPLE
powershell -ExecutionPolicy Bypass -File deploy\hosts-entries.ps1 -Tenants demo-tenant,second-tenant
#>
[CmdletBinding()]
param(
    [string[]] $Tenants = @(),
    [ValidatePattern('^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)*(localhost|test)$')]
    [string] $BaseDomain = 'demo.localhost',
    [switch] $Remove
)
$ErrorActionPreference = 'Stop'

$Tenants = @($Tenants | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$badTenants = @($Tenants | Where-Object { $_ -cnotmatch '^[a-z0-9]([a-z0-9-]*[a-z0-9])?$' })
if ($badTenants) {
    throw "Not a tenant slug (lower-case letters, digits and inner hyphens): $($badTenants -join ', ')"
}

$identity = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $identity.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this from an elevated PowerShell: the hosts file needs administrator rights.'
}

$hostsFile = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'
$begin = '# restaurant-saas-demo begin'
$end = '# restaurant-saas-demo end'

# Latin-1 keeps every byte, whatever encoding the other entries were written in. ReadAllLines would look for a byte order
# mark and follow that instead.
$encoding = [Text.Encoding]::GetEncoding(28591)
$text = $encoding.GetString([IO.File]::ReadAllBytes($hostsFile))
$current = @(if ($text) { $text -replace '\r?\n\z' -split '\r?\n' })
$beginAt = [Collections.Generic.List[int]]::new()
$endAt = [Collections.Generic.List[int]]::new()
for ($i = 0; $i -lt $current.Count; $i++) {
    if ($current[$i] -eq $begin) { $beginAt.Add($i) }
    if ($current[$i] -eq $end) { $endAt.Add($i) }
}
if ($beginAt.Count -gt 1 -or $beginAt.Count -ne $endAt.Count -or ($beginAt.Count -eq 1 -and $endAt[0] -lt $beginAt[0])) {
    throw "The hosts file has an unmatched '$begin' / '$end' pair. Fix it by hand in $hostsFile, then run this again."
}

$lines = [Collections.Generic.List[string]]::new()
for ($i = 0; $i -lt $current.Count; $i++) {
    if ($beginAt.Count -eq 1 -and $i -ge $beginAt[0] -and $i -le $endAt[0]) { continue }
    $lines.Add($current[$i])
}

if ($Remove -and $beginAt.Count -eq 0) {
    Write-Output "No restaurant-saas-demo entries in $hostsFile; nothing changed"
    return
}

if ($Remove) {
    $done = "Removed the restaurant-saas-demo entries from $hostsFile"
}
else {
    $names = @($BaseDomain, "admin.$BaseDomain", "media.$BaseDomain") + @($Tenants | ForEach-Object { "$_.$BaseDomain" })
    $lines.Add($begin)
    foreach ($name in $names) { $lines.Add("127.0.0.1`t$name") }
    $lines.Add($end)
    $done = "Mapped to 127.0.0.1: $($names -join ', ')"
}

$staged = "$hostsFile.tmp"
[IO.File]::WriteAllLines($staged, $lines, $encoding)
# The first copy is the file as it was before this script, so later runs keep it.
$backup = if (Test-Path "$hostsFile.bak") { [NullString]::Value } else { "$hostsFile.bak" }
[IO.File]::Replace($staged, $hostsFile, $backup)
Clear-DnsClientCache
Write-Output $done
