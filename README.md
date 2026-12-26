# Portlight

Share a Windows 10/11 PC's internet connection with an iPhone or iPad over a USB cable — no Wi-Fi hotspot, no Bluetooth tethering, no extra hardware, and no third-party kernel driver (`libusb0.sys`).

Portlight is a clean-room C# / .NET 10 WPF desktop application that speaks directly to Apple's stock `AppleUsbFilter.dll` (`\MUX1`) transport, switches the device into CDC-NCM USB Ethernet mode, and manages Windows Internet Connection Sharing (ICS) with a durable rollback journal.

## Verified Status (v0.9.3)

| Environment | Result |
| --- | --- |
| Windows 11 x64 + Realtek Gaming 2.5GbE (Ethernet uplink) + iPhone 13 (`VID_05AC&PID_12A8`) | **Working** — `AppleUsbFilter` (`\MUX1` + `IOCTL 0x002200A0`) mode switch succeeded, `UsbNcm` (`MI_02`) brought up `Ethernet 2`, ICS assigned `192.168.137.1/24`, sustained traffic observed (> 1.1 GB transferred, peak ~43.5 MB/s) |
| Automated unit & UI checks (`Portlight.Tests`) | **60/60 passed** + USB dashboard state checks + 16 WPF page renders (Light & Dark) |
| MSI / ZIP packaging (x64) | Verified (`479/479` file hashes matched, PE x64 confirmed) |
| ARM64 build (`0.9.3`) | Not rebuilt / not tested on physical ARM64 hardware |

> **Preview notice:** Local builds are unsigned. Keep Windows recovery intact and stop sharing before unplugging when possible.

## How It Works

1. **Read-only USB discovery:** Uses Windows Configuration Manager (`cfgmgr32.dll`) and hub descriptor IOCTLs to inspect composite Apple devices (`VID_05AC`), configurations, interfaces, and endpoints — without relying on hardcoded adapter names or interface indices.
2. **Stock Apple control transport (no `libusb0.sys`):** On Windows 11 with Apple's official `AppleUsb.inf`, the `usbmux` interface (`MI_01`) sits behind `AppleUsbFilter.dll` (`WUDFRd`). Bare `WinUSB` opens fail with `ERROR_NOT_SUPPORTED (0x32)`. Portlight opens the `\MUX1` sub-path and sends the vendor mode-switch requests (`0x45` GET_MODE / `0x52` SET_MODE=3) over `IOCTL 0x002200A0`.
3. **CDC-NCM selection:** Ranks operational `UsbNcm` interfaces by descriptor evidence (active configuration match, interrupt IN endpoint, union data pair, NCM functional descriptor) and rejects ambiguous candidates or failed auxiliary interfaces (e.g., `MI_04`).
4. **Guarded Windows ICS & rollback:** An elevated single-session worker selects any active IPv4 upstream adapter (Ethernet, Wi-Fi, etc.) by GUID, refuses to overwrite existing ICS shares or static IP/DNS settings, writes a durable journal before every mutation, and restores state on stop or failure.

## Features

- Eight-page native WPF UI (**Dashboard**, **Devices**, **Network connections**, **Connection monitor**, **Diagnostics**, **Connection history**, **Settings**, **About**) with Light and Dark themes.
- Automatic or manual (GUID-pinned) upstream adapter selection — never hardcodes Wi-Fi and works with Ethernet uplinks.
- Real-time USB throughput graph, session history, redacted JSON diagnostic export, and system tray controls.
- Safe experimental **two-stage USB configuration** option (disabled by default, requires explicit confirmation) for setups where `AppleLowerFilter` blocks NCM selection.
- No Python runtime, no `libusb0.sys` driver install, no permanent background service, and no telemetry.

## Quick Start (End User)

1. Install `Portlight-x64.msi` (unsigned preview; built locally from source).
2. Close **Apple Devices** / **iTunes** if running, unlock your iPhone, and connect via a USB data cable.
3. Open **Portlight** → **Settings**:
   - Enable **`Allow a USB mode request over an existing compatible driver`**
   - Leave **`Allow temporary Apple filter and USB configuration changes`** unchecked first
   - Click **Save profile**
4. Return to **Dashboard** and click **Start sharing**, then approve the UAC prompt.
5. Once **Sharing active** appears, you can disable Wi-Fi/Cellular on the iPhone to confirm traffic flows over USB (**Settings → Ethernet**).
6. Click **Stop sharing** when finished so ICS and adapter state are restored cleanly.

If a previous legacy script left a stale `192.168.137.1` entry in the registry under `EnableDHCP = 1`, Portlight safely reports `SharingSetup / StaticIp` until that stale entry is cleared on the iPhone USB adapter (`MI_02`).

## Build From Source

Requirements: Windows 10/11 x64, .NET 10 SDK, PowerShell, `tar.exe`.

```powershell
# Build Release (zero warnings allowed)
dotnet build Portlight.slnx -c Release

# Run automated unit tests (60 checks)
dotnet run --project tests/Portlight.Tests -c Release --no-build

# Run UI render & dashboard regression checks
dotnet run --project tests/Portlight.Tests -c Release --no-build -- --conflict-ui

# Build self-contained x64 MSI and ZIP packages
./build.ps1 -Architectures x64 -Destination "release\0.9.3"
```

## Documentation

- [Architecture](ARCHITECTURE.md) · [Driver design](DRIVER_DESIGN.md) · [Networking design](NETWORKING_DESIGN.md)
- [User guide](USER_GUIDE.md) · [Installation](INSTALLATION.md) · [Troubleshooting](TROUBLESHOOTING.md)
- [Security](SECURITY.md) · [Testing](TESTING.md) · [Compatibility](COMPATIBILITY.md)
- [Known limitations](KNOWN_LIMITATIONS.md) · [Changelog](CHANGELOG.md) · [v0.9.3 notes (VI)](docs/UPDATE-0.9.3.md)
- [Upstream audit](docs/AUDIT.md) · [Third-party notices](THIRD_PARTY_NOTICES.md)

## Credits & License

- Originally inspired by and referencing [0xaander/iphone-usb-reverse-tethering-windows](https://github.com/0xaander/iphone-usb-reverse-tethering-windows) (MIT License, Copyright (c) 2026 Baksa (0xbaksa)).
- Protocol research credits: [Synacktiv — iOS: a journey in the USB networking stack](https://www.synacktiv.com/en/publications/ios-a-journey-in-the-usb-networking-stack) and [libimobiledevice/usbmuxd](https://github.com/libimobiledevice/usbmuxd).
- Maintained and rebuilt under the [MIT License](LICENSE) — Copyright (c) 2026 [sonhuy2601-jpg](https://github.com/sonhuy2601-jpg).
