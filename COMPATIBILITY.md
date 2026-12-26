# Compatibility matrix

Portlight targets capabilities, not a list of devices. A functional combination requires data access, an operational NCM control/data pair on the selected parent, a compatible Windows driver, a routed IPv4 source and permissions for ICS. The matrix records evidence for this build only.

| Hardware | Device OS | Cable | Windows | Result |
| --- | --- | --- | --- | --- |
| iPhone, generation unknown, VID 05AC PID 12A8 | Unknown | USB data, connector unknown | Windows 11 x64 build 26300 | **Live discovery only.** Parent and WPD child started with problem code 0. Read four configurations. Active configuration 1 included only photo transfer. Multiplexing appeared in configurations 3 and 4. No active NCM or compatible control handle verified. |
| iPhone 11 / 12 | Compatible installed iOS | Lightning to USB-A | Windows 10 x64 | Unverified target. Check NCM driver availability first. |
| iPhone 13 / 14 | iOS 26.3 | Lightning to USB-C | Windows 11 x64 | Unverified target. |
| iPhone 15 / 16 | iOS 26.3 | USB-C to USB-C | Windows 11 x64 | Unverified target. |
| iPhone with USB-C | Newer supported iOS | USB-C hub | Windows 11 ARM64 | Unverified target. |
| iPad 9th generation | iPadOS 26.3 | Lightning | Windows 10 x64 | Unverified target. |
| iPad Air 5th generation | iPadOS 26.3 | USB-C | Windows 11 x64 | Unverified target. |
| iPad Pro M-series | iPadOS 26.3 and later | USB-C direct and dock | Windows 11 ARM64 | Unverified target. |
| Two Apple devices | Mixed | Separate ports, then a hub | Windows 11 x64 | Simulated parent matching only. No physical simultaneous sessions tested. |

The iPhone entry records only what Windows and descriptors revealed. The USB product ID does not establish the model, connector or OS version. No physical row establishes a successful end-to-end share. The original project's screenshot and third-party issue reports are historical evidence for another implementation.

## Evidence to add per physical trial

Record Windows build and architecture, device model and OS as confirmed on the device, connection type, active configurations, anonymized candidate scores, PnP codes and driver versions. Record consent and backup before the test. Require an isolated USB browser result, verified lease evidence and post-stop baseline comparison before marking a combination working. Preserve failure details even when a later retry succeeds.
