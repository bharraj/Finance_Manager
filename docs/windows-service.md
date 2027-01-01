# Finance Manager on Windows

Phase 1.5 prepares a separate copy of the household demo for Windows. It does not activate a service during build or publish. No cloud hosting, IIS or public domain is required.

| Mode | How it starts | Local address |
| --- | --- | --- |
| Development | `dotnet run --project src/Finance.Web` | [127.0.0.1 on port 5186](http://127.0.0.1:5186/) |
| Published preview | Run the published executable from its folder | [127.0.0.1 on port 5286](http://127.0.0.1:5286/) |
| Registered service | Windows starts the installed copy automatically | [127.0.0.1 on port 5286](http://127.0.0.1:5286/) |

The two published modes use the same port. Run one at a time. Neither requires a development environment to stay open. The PC must be awake. No firewall change is needed. There is no login or persistent household store yet. Only use fictional data. Authentication, HTTPS and separate device testing come before any home network access.

## 1. Follow the startup path

- [global.json](../global.json) selects SDK 10.0.405 or a later stable patch in the same feature band. Each project targets `net10.0`. SQLite and Windows service support use the .NET 10 package line.
- [launchSettings.json](../src/Finance.Web/Properties/launchSettings.json) selects Development during a normal project run. Its settings override the base port. Development settings stay out of the publish folder.
- [Program.cs](../src/Finance.Web/Program.cs) integrates the service lifetime with Windows. When started by the Service Control Manager, the app uses Production and finds its files beside the executable even if Windows starts it from System32. Kestrel binds only to IPv4 loopback. Extra configured Kestrel endpoints are rejected.
- The demo uses temporary data protection keys and in-memory state. Before introducing persistent logins, set up protected, persistent keys scoped to the service identity.
- [WindowsService.pubxml](../src/Finance.Web/Properties/PublishProfiles/WindowsService.pubxml) produces a framework-dependent x64 executable. Keep the installed ASP.NET Core 10 runtime patched. This allows runtime servicing without bundling a separate copy of .NET in every release. Package updates still require rebuilding and redeploying.

## 2. Build and publish as a normal user

Run from the repository root in PowerShell. Stop a running development copy before rebuilding its Debug binaries. A service installed under Program Files is separate from the build output.

```powershell
dotnet --version
dotnet --list-runtimes
dotnet build FinanceManager.sln -c Release
dotnet run --project tests/Finance.Checks -c Release --no-build
dotnet package list --project FinanceManager.sln --vulnerable --include-transitive
dotnet publish src/Finance.Web -c Release -p:PublishProfile=WindowsService
```

Check for both `Microsoft.NETCore.App 10.0.x` and `Microsoft.AspNetCore.App 10.0.x`. The web publish includes Finance.Household and no personal ledger. Keep the generated `artifacts/windows-service` folder dedicated to this release. Use a fresh output folder for each subsequent release to avoid stale files.

To preview before registration, run the following from the repository root. Open the published address above, try an entry and stop the preview with Ctrl+C.

```powershell
Push-Location .\artifacts\windows-service
try { .\Finance.Web.exe } finally { Pop-Location }
```

## 3. Optional first installation

Review [the installer](../scripts/Install-FinanceService.ps1). Use 64-bit PowerShell 7.3 or later. The dry run checks the package, settings, service name, install folder and port. It makes no changes and cannot verify service startup.

```powershell
.\scripts\Install-FinanceService.ps1 -WhatIf
```

When ready to enable automatic startup, use an **administrator** PowerShell session at the repository root.

```powershell
.\scripts\Install-FinanceService.ps1
```

The installer copies the published files to `C:\Program Files\Finance Manager` on a standard Windows installation. It registers `FinanceManager` under its own virtual account, `NT SERVICE\FinanceManager`, then starts it. No personal password is stored. The installer refuses to replace an existing service or directory. Administrative control of the host still permits inspection of the shared service. Keep personal ledgers off it.

## 4. Verify and maintain the service

Run these in administrator PowerShell after registration. Expect Running, Auto, the dedicated account and a listener on 127.0.0.1 only. The page should return HTTP 200 after startup. Check the new process ID against the listener.

```powershell
Get-CimInstance Win32_Service -Filter "Name='FinanceManager'" |
    Select-Object State, StartMode, StartName, PathName, ProcessId
Get-NetTCPConnection -LocalPort 5286 -State Listen |
    Select-Object LocalAddress, LocalPort, OwningProcess
(Invoke-WebRequest http://127.0.0.1:5286/).StatusCode
Restart-Service FinanceManager
```

After restart, reopen the dashboard and repeat the checks. On failure inspect Windows Event Viewer under Application and System, check the installed runtime and confirm port 5286 is free. A partial install may leave a directory or service registration. Inspect both before retrying.

For updates, publish and preview a fresh build first on an alternate loopback port with `.\Finance.Web.exe --Household:Port 5386` from its publish folder. Stop the preview. In administrator PowerShell, stop the installed service with `Stop-Service FinanceManager`. Rename the existing install folder as a rollback copy, then place the verified new folder contents in the original location under Program Files with inherited permissions. Use `Start-Service FinanceManager` and repeat verification. If it fails, stop the service, restore the previous folder and start again.

To retire an installed copy, stop it and unregister the service. This leaves the files on disk for inspection.

```powershell
Stop-Service FinanceManager
sc.exe delete FinanceManager
```

References include [Microsoft's Windows service guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/windows-service?view=aspnetcore-10.0) and [SDK selection rules](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json).
