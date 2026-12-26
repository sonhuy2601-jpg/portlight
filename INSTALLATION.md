# Installation and removal

## Requirements

Use 64-bit Windows 10 or 11 with a compatible USB stack. The MSI architecture must match the target machine. Most testing so far has been on a Windows 11 x64 host. The ARM64 payload is cross-built. Availability of an appropriate NCM driver and supported Windows build matters more than the model name.

A data cable, usable IPv4 default route and Windows Internet Connection Sharing are required for sharing. Administrator approval is required for machine installation, active configuration, recovery and removal. Existing network sharing, policy restrictions, a static USB configuration and missing device drivers can prevent operation. No Python, SDK, global .NET installation or third-party USB driver is installed by the MSI.

## Install

1. Choose release/Portlight-x64.msi or release/Portlight-arm64.msi. Check its digest against a trusted copy of release/SHA256SUMS.txt. This engineering preview has no publisher signature. Follow local software policy. Do not disable OS protections.
2. Open the installer, review the license and features and keep the optional sign-in feature disabled unless all accounts on this PC should launch the application. Use the default protected installation directory. Wait for Windows Installer to finish.
3. Launch **Portlight** from Start as your regular user. Connect a trusted unlocked device. Open **Devices** and **Network connections** before attempting sharing. See [the guide](USER_GUIDE.md).
4. The self-contained ZIP is intended for inspection and lab use. Extract the whole archive, preserve the directory layout and open Portlight.exe. Only use a trusted administrator-controlled folder for any elevated action.

The installer will not migrate or undo the old scripts. If those scripts ran previously, verify a known-good baseline independently. There is no reliable way to infer overwritten preexisting values from an old installation.

## Recovery and uninstall

Use Stop sharing. If prompted, reconnect the device and choose Restore under Diagnostics. Close the application and let cleanup finish. Use Windows Settings → Apps → Installed apps → Portlight → Uninstall. Windows Installer requests the worker to stop any session and verify the machine journal before removing installed components. Recovery failure is intended to block removal. Reconnect the original interfaces, repair missing files with the MSI if necessary, restore, then retry.

MSI repair and removal use component ownership. A cancelled or interrupted transaction is handled by Windows Installer rollback. Use the same MSI for repair if setup was interrupted. A pending recovery record can require manual recovery. This behavior still needs validation through destructive failure tests in a disposable VM.

Local settings, history and logs survive removal by design. To erase them, close the application, review %LOCALAPPDATA%\Portlight and remove only the files you no longer want. ZIP users should stop, restore and exit before removing their extracted files. No installed machine service or driver needs deletion.
