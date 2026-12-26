# USB driver design and confidence

## Read-only discovery

Configuration Manager enumerates present USB devnodes, anchors a parent at Apple VID 05AC, walks actual parent links and joins network children through the driver software key's NetCfgInstanceId. Numeric MI values are parsed as hex for association only. No product ID, adapter name or specific interface number is used to approve sharing. Unidentified Apple composite devices may be listed as candidates. The advanced path requires mobile identity and a matching multiplexer configuration.

The hub path comes from the parent devnode and port address. The connection descriptor must match VID/PID. The app reads the active bConfigurationValue and up to 32 descriptor sets with [USB hub descriptor requests](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/usbioctl/ni-usbioctl-ioctl_usb_get_descriptor_from_node_connection). The parser validates record lengths and counts, tracks alternate settings, follows communication unions and identifies notification and bulk endpoints. Index and bConfigurationValue are stored separately.

Windows arrival events trigger a fresh snapshot instead of trusting a stale notification. An alternative for a service would be [CM_Register_Notification](https://learn.microsoft.com/en-us/windows/win32/api/cfgmgr32/nf-cfgmgr32-cm_register_notification). The UI already owns a top-level window.

## Selecting a link

The selected parent and child must be started, problem-free, mapped to a network interface and operational. An available active descriptor must match the child's MI and have a notification endpoint. A union linking a bulk IN/OUT pair and an NCM functional descriptor improve the ranking. Without a readable active configuration, a positive PnP NCM identifier can qualify a unique link with lower confidence. Equal candidates block sharing. This conservative policy can reject otherwise usable devices.

[USB-IF NCM specification](https://www.usb.org/sites/default/files/NCM11.pdf) describes the transport. [Synacktiv's USB research](https://www.synacktiv.com/en/publications/ios-a-journey-in-the-usb-networking-stack) reports a second function for private communication. A missing interrupt endpoint is evidence against automatic selection. It is not a universal model identifier. See [Microsoft USB class support](https://learn.microsoft.com/windows-hardware/drivers/usbcon/supported-usb-classes).

## Experimental sequence

| Dependency | Evidence and confidence |
| --- | --- |
| USB configuration descriptors and Windows devnode hierarchy | Documented. Read successfully on one live device for the initial layout. |
| Multiplexer class FF/FE/02 | Observed on one attached phone and in [usbmuxd](https://github.com/libimobiledevice/usbmuxd/blob/master/src/usb.c). This is a candidate signal. |
| Vendor IN C0, request 45 hex, value and index zero, four bytes | Reverse engineered. Only the observed initial response 03 03 03 00 enables SET. Other replies stop the attempt. Tested with protocol fixtures. |
| Vendor IN C0, request 52 hex, value zero, index 3, one byte | Historical evidence from the original and independent Linux research. A single zero acknowledges the request. NCM is separately rediscovered. No live validation here. |
| WinUSB on the multiplexing child | [WinUSB allows device recipients](https://learn.microsoft.com/en-us/windows/win32/api/winusb/nf-winusb_controltransfer). Whether the Apple stack permits this particular transfer is unknown. The app checks for the binding, interface GUID, correct active child and successful handle open. |
| Existing libusb0 upper filter | Optional, unverified locally. Uses only object-name lookup and vendor-read controls from [the driver's ABI](https://github.com/mcuee/libusb-win32/blob/master/libusb/src/driver/driver_api.h). The PnP key suffix must match the selected instance. No library or kernel package is installed. |
| Temporarily changing USB selection | Experimental. [Composite configuration](https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/selecting-the-configuration-for-a-multiple-interface--composite--usb-d) and [CDC grouping](https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/support-for-interface-collections) are documented. Apple's response, filter interactions, ordering and replug behavior are unverified. |

The default accepts an already active NCM adapter. Enabling basic switching does not write USB settings. Advanced selection requires an additional elevated confirmation. A journal captures typed originals and ordered filters. Only the named Apple lower filter is temporarily omitted, unrelated items retain their order, and CDC grouping is staged on the selected driver's software key. The initial configuration index comes from a multiplexer layout without other vendor functions. Reconnect on the same port. On the first successful mode switch the app learns the extended descriptor. If the NCM configuration exists but is inactive, a second reconnect lets the app arm that learned index after GET succeeds and before SET. Each step has a deadline. The code never guesses an unseen extended index. Restoration is attempted on success and failure. A final cable replug reloads the restored Windows configuration.

No PTP disable, service deletion, sync API call, driver store edit, driver package download or system signing policy change occurs. A temporary USB stack transition can still interrupt sync, cause new Windows-managed child installations or require a reset. The software does not remove Windows-owned devices. [Kernel driver signing](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/kernel-mode-code-signing-policy--windows-vista-and-later-) remains enforced. An unexplained WDF crash remains a reason for lab-only testing.
