# Development

Use Windows, PowerShell 7, a .NET 10 SDK with desktop reference packs, tar.exe and access to nuget.org. The test host had the runtime only. A workspace-local SDK was checked against the SHA-512 in [Microsoft release metadata](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json) before extraction. No SDK is shipped with the product. The MSI build pins WiX SDK and UI extension 5.0.2.

If using the workspace SDK, put it first on PATH in the current terminal. Skip this step on a machine with an appropriate installed SDK.

```powershell
$env:DOTNET_ROOT = (Resolve-Path .work/dotnet).Path
$env:Path = "$env:DOTNET_ROOT;$env:Path"
```

## Build and test

```powershell
dotnet build Portlight.slnx -c Release
dotnet run --project tests/Portlight.Tests -c Release
dotnet run --project tests/Portlight.Tests -c Release -- --live --probe --render
dotnet run --project src/Portlight.Desktop
./build.ps1
```

The test project is an executable harness. A failed assertion produces a nonzero exit. Use the explicit run command. The combined test reads live PnP and routes, optionally contacts Microsoft and renders the eight pages under .work/previews. Screenshots can contain personal network and device information. The rendering harness injects a lease provider that refuses elevation.

The release script runs tests, publishes self-contained executables and builds MSI and ZIP distributions under release. Use ./build.ps1 -Architectures x64 for one architecture. Each build uses a fresh staging directory. WiX debug databases are stored under .work. Runtime notices are copied from the SDK. The icon is checked in and can be regenerated with installer/Icon.ps1.

## Installer checks

```powershell
./build.ps1 -Architectures x64 -Smoke
./installer/Verify.ps1 -Smoke
./installer/Verify.ps1
./installer/Verify-Archive.ps1 -Architecture x64
./installer/Verify-Archive.ps1 -Architecture arm64
```

The smoke variant uses an isolated product name, upgrade code and LocalAppData path. It excludes the elevated removal action, optional login entry and common shortcut. WiX ICE validation is suppressed for the synthetic per-user configuration only. Its verifier installs, repairs, checks hashes, removes and repeats removal. The standard verifier requests administrative images with msiexec /a. Platform restrictions can prevent ARM64 layouts on x64 Windows. The ZIP verifier checks both PE architecture and extracted hashes.

## Maintenance

Review driver documentation before adjusting control requests. Keep hardware identities out of tests. Add malformed and contradictory cases with new detection signals. Keep executable and registry paths out of mutable user configuration. A new journal layout needs a version bump and recovery reader for old sessions. Increment MSI version for upgrades. Use publisher signing and an independently trusted release digest before production distribution.
