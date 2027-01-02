#Requires -Version 7.3
[CmdletBinding(SupportsShouldProcess)]
param([string]$CertificateThumbprint)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not [Environment]::Is64BitProcess) {
    throw 'Use 64-bit PowerShell 7.3 or later on Windows.'
}

$name = 'FinanceManager'
$source = Join-Path $PSScriptRoot '..\artifacts\windows-service'
$installDir = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Finance Manager'
$exe = Join-Path $installDir 'Finance.Web.exe'
$account = "NT SERVICE\$name"
$serviceData = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'FinanceManager\Service'

foreach ($file in 'Finance.Web.exe','Finance.Web.dll','Finance.Web.runtimeconfig.json',
    'Microsoft.Extensions.Hosting.WindowsServices.dll','appsettings.json','wwwroot\household.css') {
    if (-not (Test-Path -LiteralPath (Join-Path $source $file) -PathType Leaf)) {
        throw "Missing $file. Publish the WindowsService profile first."
    }
}
$settings = Get-Content -Raw -LiteralPath (Join-Path $source 'appsettings.json') | ConvertFrom-Json
if ($settings.Household.Port -ne 5286 -or $settings.AllowedHosts -ne 'localhost;127.0.0.1' -or $settings.Kestrel.Endpoints -or $settings.Household.LanAddress -or $settings.Household.DataDirectory) {
    throw 'Expected the local-only service settings on port 5286.'
}
if (Get-Service -Name $name -ErrorAction SilentlyContinue) {
    throw 'FinanceManager is already registered. See docs/windows-service.md for updates.'
}
if (Test-Path -LiteralPath $installDir) { throw "Refusing to overwrite $installDir." }
if (Get-NetTCPConnection -State Listen -LocalPort 5286 -ErrorAction SilentlyContinue) {
    throw 'Port 5286 is in use. Stop the published preview before installing.'
}
if (Test-Path -LiteralPath $serviceData) { throw "Review the existing service data directory before installing: $serviceData" }
if ($CertificateThumbprint) {
    if ($CertificateThumbprint -notmatch '^[0-9a-fA-F]{40}$') { throw 'Expected a certificate thumbprint.' }
    $certificate = Get-Item -LiteralPath "Cert:\LocalMachine\My\$CertificateThumbprint"
    if (-not $certificate.HasPrivateKey -or -not $certificate.MatchesHostname('localhost') -or -not $certificate.Verify()) {
        throw 'Use a valid, trusted machine certificate for localhost with a private key.'
    }
} elseif ($WhatIfPreference) {
    Write-Warning 'No certificate supplied. Certificate checks skipped for this dry run.'
} else { throw 'Pass -CertificateThumbprint for the machine HTTPS certificate. See docs/windows-service.md.' }
if (-not $PSCmdlet.ShouldProcess($exe, "Register $name as $account and prepare restricted service data storage")) { return }

$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run the install from an administrator PowerShell session.'
}

# Publish without elevation. Only the installed copy runs as the dedicated virtual account.
New-Item -ItemType Directory -Path $installDir | Out-Null
Get-ChildItem -LiteralPath $source | Copy-Item -Destination $installDir -Recurse
$settings.Household | Add-Member -NotePropertyName CertificateThumbprint -NotePropertyValue $CertificateThumbprint -Force
$settings | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $installDir 'appsettings.json')

# Preserve the literal quotes around the service executable, including paths with spaces.
$info = [Diagnostics.ProcessStartInfo]::new((Join-Path ([Environment]::SystemDirectory) 'sc.exe'))
$info.UseShellExecute = $false
foreach ($argument in 'create', $name, 'binPath=', ('"' + $exe + '"'), 'start=', 'auto',
    'obj=', $account, 'DisplayName=', 'Finance Manager (local household demo)') {
    $info.ArgumentList.Add($argument)
}
$registration = [Diagnostics.Process]::Start($info)
$registration.WaitForExit()
if ($registration.ExitCode -ne 0) { throw "Service registration failed. Check $installDir and the sc.exe output." }
New-Item -ItemType Directory -Path $serviceData | Out-Null
icacls.exe $serviceData /inheritance:r /grant:r "${account}:(OI)(CI)M" '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F'
if ($LASTEXITCODE -ne 0) { throw 'Service data permissions were not set. Do not start the service.' }
Get-Service -Name $name
Write-Output "Grant $account read access to the certificate private key, then run Start-Service $name."
