# Changelog

## 0.9.6 · Automatic unplug recovery

* Automatically fall back to `ClearOrphanJournal` during session teardown (`finally`) and `--restore` when `Restore()` encounters `Code.Restore` solely because the USB target adapter disappeared after unplugging while ICS is already idle and no USB driver edits remain.
* Prevents stuck `Recovery pending` banners on clean cable unplugs without weakening any recovery guard.

## 0.9.5 · Auto-diagnose & repair

* Added read-only **Auto-diagnose & repair** (`Diagnostics → Scan for issues`) and strictly allowlisted elevated fixes (`--diagnose` / `--fix`) for the three real-world recovery bugs: stale hidden `IPAddress` on Apple NCM adapters while `EnableDHCP = 1`, orphaned private ICS flags (`Role = 1` with no active `Role = 0` source), and stuck recovery journals when ICS is idle and the target adapter is absent.
* Never modifies non-Apple network adapters, never silently disables an active `Role = 0` ICS share / Mobile Hotspot, and never changes USB kernel drivers or filters.
* Report `StaticIp` instead of generic `WrongTarget` when the NCM adapter already has an IPv4 address/gateway at verification time.
* Recognize `Probe`, `Delay`, and `Stale` neighbor states alongside `Reachable` in `Network.Peer()` so active USB links no longer falsely report no peer.
* Format `UnknownMode` 4-byte replies as `a:b:c:d` alongside hex in session history.
* Added 4 new unit test groups (`64/64` total checks).

## 0.9.4 · Support initial USB mode 4:4:3:4

* Accept the live-observed `GET_MODE` (`0x45`) initial response `4:4:3:4` in addition to `3:3:3:0` before sending `SET_MODE 3` (`0x52`).
* Include the raw 4-byte `GET_MODE` reply as a hex code (`NativeError`) when `UnknownMode` is raised so future unexpected replies are directly visible in session history.

## 0.9.3 · Apple WinUSB filter transport

* Support Apple's stock `AppleUsbFilter.dll` (`WUDFRd` upper filter on `AppleUsbMux`) and legacy `USBAAPL` control path (`\MUX1` + `IOCTL 0x002200A0`) when raw `WinUSB` returns `ERROR_NOT_SUPPORTED` (`0x00000032`).
* Reuse an active `WinUSB` / `USBAAPL` multiplexer on any initial configuration (such as configuration 3 or 4) without forcing an extra preliminary replug.
* Allow the staged configuration path to recover a phone that already exposes an inactive or ungrouped NCM configuration (for example right after trying the non-staged mode request) in a single replug, and tolerate `AppleLowerFilter` updating `OriginalConfigurationValue` before staging while preserving rollback to the captured baseline.
* Added unit tests for `\MUX1` path/buffer framing, multi-configuration mux reuse, `InactiveNcm` staging, and pre-stage registry drift. End-to-end iPhone 13 (iOS 26.1) USB internet sharing remains unverified on live hardware.

## 0.9.2 · Reconnecting a phone

* Reuse an already active WinUSB multiplexer before making experimental configuration changes. If a uniquely identified NCM link is already usable after reconnecting, use it without sending another switch request.
* The dashboard waits for Windows to detect removal before asking the user to plug the phone back in. It shows when the phone is back and when Windows is starting the network adapter.
* Separate timeouts for removal and return, driver start, configuration, missing NCM descriptors and missing links are visible in session history. The journal and the final adapter identity check still apply.
* The reconnect paths have been tested with simulated Windows and USB states. A working connection on iPhone 13 with iOS 26.1 remains unverified.

## 0.9.1 · Windows sharing diagnostics

* A read-only **Check sharing** command identifies Windows public and private adapters by GUID and displays their current local names. An existing sharing arrangement blocks startup before the USB switch. The app never takes it over.
* Dashboard and Diagnostics now link to Mobile hotspot and Network Connections. Recent 0.9.0 conflicts remain recognizable. Checking status does not initiate tethering.
* The session history shows the failed stage and available Windows error code. Redacted reports include the latest outcome without adapter names or identifiers.
* Automatic-source profiles are recognized on device arrival. An unsaved profile draft survives page refreshes. WinUSB control requests use the Windows default control deadline.
* Added seven checks and an isolated UI regression fixture. This update does not certify USB sharing or eliminate the need to resolve an existing Windows sharing configuration.

## 0.9.0 · Engineering preview

* Replaced runtime scripts with a WPF application, portable core, Windows integration layer and temporary elevated worker.
* Added live USB discovery, capability reports, dynamic NCM ranking, existing binding support and an experimental two-stage USB configuration workflow.
* Added GUID-based source selection, guarded Internet Connection Sharing, a typed journal and explicit restoration.
* Added source probes, a device browser test, traffic graph, history, profiles, tray controls, themes and redacted reports.
* Added regressions for issues 1 and 3, Windows integration checks, MSI authoring, self-contained builds and verification tools.
* Preserved the original snapshot separately in the working directory. No automatic legacy migration.

See [limitations](KNOWN_LIMITATIONS.md) and [release evidence](RELEASE_REPORT.md) before use.
