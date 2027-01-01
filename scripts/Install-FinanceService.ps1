#Requires -Version 7.3
[CmdletBinding(SupportsShouldProcess)]
param()

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not [Environment]::Is64BitProcess) {
    throw 'Use 64-bit PowerShell 7.3 or later on Windows.'
}

$name = 'FinanceManager'
$source = Join-Path $PSScriptRoot '..\artifacts\windows-service'
$installDir = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Finance Manager'
$exe = Join-Path $installDir 'Finance.Web.exe'
$account = "NT SERVICE\$name"

foreach ($file in 'Finance.Web.exe','Finance.Web.dll','Finance.Web.runtimeconfig.json',
    'Microsoft.Extensions.Hosting.WindowsServices.dll','appsettings.json','wwwroot\household.css') {
    if (-not (Test-Path -LiteralPath (Join-Path $source $file) -PathType Leaf)) {
        throw "Missing $file. Publish the WindowsService profile first."
    }
}
$settings = Get-Content -Raw -LiteralPath (Join-Path $source 'appsettings.json') | ConvertFrom-Json
if ($settings.Household.Port -ne 5286 -or $settings.AllowedHosts -ne 'localhost;127.0.0.1' -or $settings.Kestrel.Endpoints) {
    throw 'Expected the local-only service settings on port 5286.'
}
if (Get-Service -Name $name -ErrorAction SilentlyContinue) {
    throw 'FinanceManager is already registered. See docs/windows-service.md for updates.'
}
if (Test-Path -LiteralPath $installDir) { throw "Refusing to overwrite $installDir." }
if (Get-NetTCPConnection -State Listen -LocalPort 5286 -ErrorAction SilentlyContinue) {
    throw 'Port 5286 is in use. Stop the published preview before installing.'
}
if (-not $PSCmdlet.ShouldProcess($exe, "Install and start $name automatically as $account")) { return }

$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run the install from an administrator PowerShell session.'
}

# Publish without elevation. Only the installed copy runs as the dedicated virtual account.
New-Item -ItemType Directory -Path $installDir | Out-Null
Get-ChildItem -LiteralPath $source | Copy-Item -Destination $installDir -Recurse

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
Start-Service -Name $name
Get-Service -Name $name
Write-Output 'Open http://127.0.0.1:5286/ on this PC.'
