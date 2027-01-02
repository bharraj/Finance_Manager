# Finance Manager on Windows

Phase 2 adds HTTPS and individual sign-ins to the Windows hosting setup. It does not activate a service during build or publish. No cloud hosting, IIS or public domain is required.

| Mode | How it starts | Local address |
| --- | --- | --- |
| Development | `dotnet run --project src/Finance.Web` | [localhost on port 7186](https://localhost:7186/) |
| Published preview | Run the published executable from its folder | [localhost on port 5286](https://localhost:5286/) |
| Registered service | Windows starts the installed copy automatically | [localhost on port 5286](https://localhost:5286/) |

The two published modes use the same port. Run one at a time. Neither requires a development environment to stay open. The PC must be awake. Local use requires no firewall change. Use fictional financial entries only. See [the account walkthrough](household-access.md) to create a test household.

## 1. Follow the startup path

- [global.json](../global.json) selects SDK 10.0.405 or a later stable patch in the same feature band. Each project targets `net10.0`. SQLite and Windows service support use the .NET 10 package line.
- [launchSettings.json](../src/Finance.Web/Properties/launchSettings.json) selects Development during a normal project run. Its settings override the base port. Development settings stay out of the publish folder.
- [Program.cs](../src/Finance.Web/Program.cs) integrates the service lifetime with Windows. When started by the Service Control Manager, the app uses Production and finds its files beside the executable even if Windows starts it from System32. [LocalHosting.cs](../src/Finance.Web/LocalHosting.cs) binds Kestrel to IPv4 loopback by default. Extra configured Kestrel endpoints are rejected.
- Accounts, permissions and the saved household ledger live in `access.db` with a separate `keys` folder for ASP.NET Core Data Protection. Windows DPAPI protects the keys. The default parent directories are `%LOCALAPPDATA%\FinanceManager\Development` for development, `%LOCALAPPDATA%\FinanceManager\Production` for the published preview and `%ProgramData%\FinanceManager\Service` for the service. Each has a separate set of users. Changes to sample finances disappear on restart.
- [WindowsService.pubxml](../src/Finance.Web/Properties/PublishProfiles/WindowsService.pubxml) produces a framework-dependent x64 executable. Keep the installed ASP.NET Core 10 runtime patched. This allows runtime servicing without bundling a separate copy of .NET in every release. Package updates still require rebuilding and redeploying.

## 2. Build and publish as a normal user

Run from the repository root in PowerShell. Stop a running development copy before rebuilding its Debug binaries. A service installed under Program Files is separate from the build output.

```powershell
dotnet --version
dotnet --list-runtimes
dotnet build FinanceManager.sln -c Release
dotnet run --project tests/Finance.Checks -c Release --no-build
dotnet run --project tests/Finance.WebChecks -c Release --no-build
dotnet package list --project FinanceManager.sln --vulnerable --include-transitive
dotnet publish src/Finance.Web -c Release -p:PublishProfile=WindowsService
```

Check for both `Microsoft.NETCore.App 10.0.x` and `Microsoft.AspNetCore.App 10.0.x`. The web publish includes Finance.Household and no personal ledger. Keep the generated `artifacts/windows-service` folder dedicated to this release. Use a fresh output folder for each subsequent release to avoid stale files.

The two foreground modes use the current user's ASP.NET Core development certificate. Check it with `dotnet dev-certs https --check --trust` and see the [README](../README.md) for setup. To preview before registration, run the following from the repository root. Open the published address above, try an entry and stop the preview with Ctrl+C.

```powershell
Push-Location .\artifacts\windows-service
try { .\Finance.Web.exe } finally { Pop-Location }
```

## 3. Optional first installation

Review [the installer](../scripts/Install-FinanceService.ps1). Use 64-bit PowerShell 7.3 or later. The dry run checks the package, settings, service name, install folder and port. It makes no changes and cannot verify service startup.

```powershell
.\scripts\Install-FinanceService.ps1 -WhatIf
```

Without a thumbprint, the dry run skips certificate validation. Installation needs a separate HTTPS server certificate in the local computer's Personal store (`Cert:\LocalMachine\My`). It must have a private key, cover `localhost` and have a valid chain trusted by Windows. The service runs under a separate account and cannot rely on the developer's personal certificate.

Use **administrator** PowerShell at the repository root. Enter the machine certificate's 40-character thumbprint when prompted. Keep private key files out of the repository.

```powershell
$thumbprint = Read-Host 'Machine HTTPS certificate thumbprint'
.\scripts\Install-FinanceService.ps1 -CertificateThumbprint $thumbprint -WhatIf
.\scripts\Install-FinanceService.ps1 -CertificateThumbprint $thumbprint
```

The installer copies the package to `C:\Program Files\Finance Manager`, writes the thumbprint into the installed `appsettings.json`, registers automatic startup under `NT SERVICE\FinanceManager` and restricts access to the service data directory. It refuses to replace an existing service, install folder or service data directory. It leaves the service stopped.

In `certlm.msc`, go to **Personal → Certificates** and select that certificate. Use **All Tasks → Manage Private Keys** to grant `NT SERVICE\FinanceManager` read permission on the key. Then run `Start-Service FinanceManager`. Keep private ledgers off the shared host.

## 4. Verify and maintain the service

Run these in administrator PowerShell after registration. Expect Running, Auto, the dedicated account and a listener on 127.0.0.1 only. The page should return HTTP 200 after startup. Check the new process ID against the listener.

```powershell
Get-CimInstance Win32_Service -Filter "Name='FinanceManager'" |
    Select-Object State, StartMode, StartName, PathName, ProcessId
Get-NetTCPConnection -LocalPort 5286 -State Listen |
    Select-Object LocalAddress, LocalPort, OwningProcess
(Invoke-WebRequest https://localhost:5286/).StatusCode
Restart-Service FinanceManager
```

After restart, confirm the same test account can sign in, saved ledger activity persists and sample activity has reset. On failure inspect Windows Event Viewer under Application and System, check the installed runtime and confirm port 5286 is free. A partial install may leave a directory or service registration. Inspect both before retrying.

For updates, publish and preview a fresh build first on an alternate loopback port with `.\Finance.Web.exe --Household:Port 5386` from its publish folder. Stop the preview. In administrator PowerShell, stop the installed service with `Stop-Service FinanceManager`. Back up the stopped service data directory, including the database, sidecar files and protected keys. Verify its permissions and keep that copy separate from the binaries. Review the [database upgrade notes](household-access.md). Rename the existing install folder as a rollback copy, then place the verified new folder contents in the original location under Program Files with inherited permissions. Carry the installed certificate thumbprint and any approved network settings into the new configuration. Preserve the service data folder and permissions. Use `Start-Service FinanceManager` and repeat verification. If it fails, stop the service, preserve any new data for inspection and verify database compatibility before rolling back. Restore matching binaries and data with the original permissions before starting again.

To retire an installed copy, stop it and unregister the service. This leaves the files on disk for inspection.

```powershell
Stop-Service FinanceManager
sc.exe delete FinanceManager
```

## 5. Optional home network test for the Mac

The default preview works only on this Windows computer. On a Mac, `localhost` points to the Mac itself. Cross-device use has not been validated yet.

1. Reserve a private IPv4 address for the PC on your home network. The service certificate must cover both `localhost` and the chosen IP address in its subject alternative names. Verify the chain is trusted on both devices. Keep the private key on Windows.
2. Once local service verification passes, add `LanAddress` under `Household` in the installed `appsettings.json` with that exact IP address. Only the installed service accepts this setting. Restart the service and verify the two expected listener addresses.
3. Limit any inbound Windows firewall rule to the private home network and intended client on TCP port 5286. Keep router port forwarding disabled. In Safari open `https://<PC-private-IP>:5286/` using the actual address. Stop if Safari reports a certificate warning.
4. Repeat the [two-user tour](household-access.md) with fictional data. Confirm role changes and removal from the Windows owner session. To return to local use, remove the inbound rule and the `LanAddress` setting, restart and verify only loopback is listening.

References include [Microsoft's Windows service guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/windows-service?view=aspnetcore-10.0) and [SDK selection rules](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json).
