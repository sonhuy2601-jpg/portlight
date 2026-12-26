# Upstream audit and platform evidence

## Scope

The starting directory was a ZIP-style snapshot. I separately fetched [the upstream repository](https://github.com/0xaander/iphone-usb-reverse-tethering-windows) and inspected the four commits reachable from its only branch, the open pull-request diff and commit, and public issue and review threads. The repository API reported Discussions disabled. The local snapshot included README, setup, runtime, uninstaller, launcher, Python control helper, MIT license, redistribution notice, ignore rules, a screenshot and an x64 DLL. The DLL had a valid Authenticode status here and reported 1.4.0.2. It was inspected as data and never loaded. A valid signature offers no assurance against a particular crash.

| Revision | Material change |
| --- | --- |
| [bfec523](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/commit/bfec523) | Original scripts, Python control requests, DLL and README. |
| [cc4a740](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/commit/cc4a740) | Separated library notice from MIT license. |
| [48ada7a](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/commit/48ada7a) | Added a redacted example showing reset, selection, sharing and counters. |
| [583e10b](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/commit/583e10b) | Updated origin story. No new driver fixes. |

## Findings

* Setup.ps1 installs PyUSB, retrieves the filter package, checks an archive digest and catalog, copies a driver, edits per-device settings and restarts a parent. Its hardware ID for filter installation can differ from the enumerated device. A preexisting unpacked package skips archive verification. It records no reliable baseline.
* USB Share.cmd starts PowerShell with a policy override. USB-Share.ps1 uses one mutex, fixed configuration indices, a narrowly matched parent, first matching hidden network adapter, first Wi-Fi connection, fixed subnet, broad PTP changes, device restarts and global ICS cleanup. It can turn off Mobile Hotspot. Its neighbor heuristic can report a share before a lease. The auto loop can remain alive after an error.
* iphone_mode.py chooses the first Apple VID in the filter backend irrespective of the selected physical instance. The GET/SET tuple and acknowledgement were cross-checked against [usbmuxd implementation](https://github.com/libimobiledevice/usbmuxd/blob/master/src/usb.c) and [header](https://github.com/libimobiledevice/usbmuxd/blob/master/src/usb.h).
* Uninstall.ps1 iterates known instances, can replace lower filters with a single item, assigns zero to unknown values, removes a class setting, re-enables interfaces without knowing their prior state, uninstalls filters broadly and deletes a shared service and file. Running this script cannot reconstruct lost pre-install state.
* [Issue 1](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/issues/1) raises those lifecycle concerns and reports WDF_VIOLATION. [Issue 3](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/issues/3) includes another discussion of the stop code with conflicting user experiences. No dump or sufficient parameters were supplied. The [Microsoft bug check reference](https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x10d---wdf-violation) lists multiple independent failure classes. Causality remains unknown.
* [Pull request 2](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/pull/2/files) proposes combined route metrics and a fixed primary MI. The metric is useful. The selection rule cannot generalize. [Issue 3](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/issues/3) supplied the MI_04 failed-start versus MI_02 operational regression. [Issue 4](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/issues/4) was closed without an actionable description.
* The local Windows installation had a USB NCM INF, an Apple package with a composite lower filter and an alternative WinUSB multiplexing binding. The connected iPhone's first configuration was active. Seeing the INF cannot establish that a driver will bind or accept a vendor transfer.

## Design choices

WPF and .NET 10 provide a Windows-only native UI, accessible controls, COM and P/Invoke, a tray icon and architecture-specific self-contained distribution. WinUI 3 would add Windows App SDK deployment. A separate Rust component would add another ABI without removing the need for Windows drivers. A permanent service would keep elevated code running between sessions. The chosen process boundary ties the sharing lifetime to a specific GUI.

The only installed dependencies are the application and private runtime. Windows supplies USB, routing, DNS and sharing services where available. The app requests no pairing records. [Apple's connection guidance](https://support.apple.com/en-us/108643) and [wired accessory policy](https://support.apple.com/en-us/111806) are more appropriate than making assumptions about locked devices. The [libimobiledevice project](https://github.com/libimobiledevice/libimobiledevice) documents a richer trusted-service stack that is outside this build.

See [USB evidence](../DRIVER_DESIGN.md), [Windows networking](../NETWORKING_DESIGN.md), and [the release report](../RELEASE_REPORT.md) for limits and confidence.
