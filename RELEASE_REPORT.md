# Portlight 0.9.0 release report

**Verdict — unsigned engineering preview.** Builds and read-only host checks passed. End-to-end iPhone or iPad internet sharing remains unverified. Keep the advanced driver configuration path in a recoverable lab environment.

## Delivered

* The [solution](Portlight.slnx) contains a .NET 10 domain library, Windows integration and broker, WPF application and executable tests. [Architecture](ARCHITECTURE.md) describes the process boundary.
* The [release directory](release/) contains x64 and ARM64 MSI installers, self-contained ZIP payloads and SHA-256 digests. Windows Installer supplies repair and removal. Each binary payload includes a file hash manifest, license notices and user guide.
* The desktop offers eight pages, light and dark themes, tray actions, a source selector, multiple-device inspection, profiles, bounded retries, throughput and traffic totals, diagnostics, redacted JSON export and local history.
* USB integration includes read-only descriptor inspection, live parent and child association, dynamic NCM selection, guarded vendor requests through existing bindings and an explicitly approved experimental configuration path. No replacement kernel driver is bundled.
* The Windows worker implements ICS role configuration, startup conflict checks, a versioned recovery journal and scoped rollback. Optional source checks and a temporary USB browser test report separate outcomes.

## Verification record

| Check | Result |
| --- | --- |
| Upstream review | All four main commits, initial source and screenshot, three issues including the closed report, one PR and available comments reviewed. See [audit](docs/AUDIT.md). |
| Solution build | Release build passed with SDK 10.0.405. |
| Automated suite | **40 passed**. Synthetic USB protocol, matching, selection, journal, rollback, session and error tests. Real loopback sockets with a simulated browser callback. See [test plan](TESTING.md). |
| Live Windows discovery | Windows 11 x64 build 26300. Initial scan without an Apple device, subsequent scans with an iPhone. Observed four configurations. The active photo interface started successfully. Device generation and OS version remained unknown. |
| Live host network | 39 interfaces in the snapshot. One routed Ethernet source passed gateway ping, adapter-bound DNS and certificate-validated HTTPS. No USB peer observed. |
| Elevated access | The standard token could not enumerate sharing roles. Privileged role mutation, USB configuration changes and recovery were not run against the host. |
| WPF | All eight pages rendered in light and dark themes, 16 renders. Selected renders inspected at normal and reduced widths. No full accessibility or localized UI certification. |
| MSI builds | WiX 5.0.2 completed release packages for both architectures with no build errors or warnings. Administrative extraction verified 479 files for x64 and 478 for ARM64 against their manifests. |
| ZIP builds | Both archives extracted, manifested hashes matched, and the PE architecture was checked. |
| Installer life cycle | A separate per-user x64 MSI test variant installed, repaired and verified 477 files on each pass, removed its folder and tolerated repeat removal. This earlier test variant excludes privileged cleanup, the common shortcut and sign-in feature. It is not the final machine MSI. |
| Runtime launch | The actual x64 app from the final MSI administrative image ran unelevated and responded to the normal close signal with exit code 0. ARM64 was cross-built only. |
| Hardware sharing | **No verified working device and OS combination.** No vendor mode switch, USB lease, NAT, on-device browser confirmation, privileged stop, interrupted machine installation, driver stress, Windows 10 or ARM64 hardware test was performed. |

## Upstream regressions

[Issue 3](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/issues/3) is addressed in the selection algorithm. The working adapter wins in the reported fixture and when the numbers change. An ambiguous tie is refused. The fix has not been confirmed with that reporter's hardware.

[Issue 1](https://github.com/0xaander/iphone-usb-reverse-tethering-windows/issues/1) is addressed by removing filter installation, global cleanup and unconditional resets from the new product. Regression tests cover restored presence, type, order and prior sharing preservation, including intermediate failure. Recovery blocks on conflicting changes. The original machine state cannot be reconstructed retroactively. No conclusion can be drawn about the cause of the WDF crash.

## Remaining release gates

Run the [physical matrix](COMPATIBILITY.md), including iOS 26.3 and iPadOS 26.3. Capture actual DHCP and internet evidence, test the full MSI in a disposable machine with recovery scenarios, confirm Apple sync after restoration, review the privileged boundary and sign future packages. [Known limitations](KNOWN_LIMITATIONS.md) records unmet features. See [installation](INSTALLATION.md) and [development](DEVELOPMENT.md) for reproducible commands.
