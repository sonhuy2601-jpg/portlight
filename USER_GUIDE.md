# Using Portlight 0.9.1

## If Start sharing stops immediately

If **Connection history** says Windows already shares another connection, choose **Diagnostics → Check sharing** and approve the read-only lookup. Look at **Shared source** and **Shared with**. Portlight does not turn off an existing share. If the current share is no longer needed, open **Mobile hotspot** and switch it off. If it was already off, open **Network connections**, find the indicated shared source, then use **Properties → Sharing**. Only clear the sharing checkbox if you intend to stop that share. Other devices may lose their internet connection.

Choose **Check sharing** again. Once no active share is reported, return to Dashboard and try once. If a different error appears, read the step and code in Connection history. No USB changes are needed to diagnose this conflict.

This is an unsigned engineering preview. Read the safety notes before trying experimental USB changes. Use a dedicated test computer for those changes. A USB data cable, a visible phone and an active internet source are necessary. The USB driver stack must also expose a usable network function.

## Connect

1. Open Portlight, unlock the iPhone or iPad and connect it directly. Leave the app open. On **Devices**, inspect the USB parent, PnP codes, active configuration and interface list. With several devices, select one explicitly.
2. On **Network connections**, use **Test** to check a routed source. This sends a DNS request to the interface resolver and an HTTPS request to Microsoft. Gateway ping can fail even when web access works. Use **Use source** to pin the adapter. Automatic selection ranks reachability, default-route metric and link stability. Connection attempts keep that source even if another network becomes available.
3. With an operational CDC-NCM link, choose **Start sharing** and review the device and source. Approve Windows elevation only if you intended to do this. The application refuses an existing ICS share, an ambiguous adapter, custom USB IP settings or a conflicting scope. A device can reset during initialization.
4. **Sharing active** means Portlight confirmed both Windows sharing roles and the private IPv4 address. Check Settings → Ethernet on the phone. Use automatic IP and DNS. Compare the address, router and prefix with the Windows USB address. A reachable neighbor alone cannot confirm a DHCP lease.
5. In **Diagnostics**, choose **Test device**. Temporarily turn off Wi-Fi and cellular data on the device. Open the exact local HTTP URL shown in Safari. An image loads from Microsoft over HTTPS with a cache-busting query. A successful callback from the same USB subnet confirms a browser result for two minutes. A VPN, proxy or alternate route can affect this test. The app never changes firewall rules. If blocked, check a new HTTPS page directly in Safari.
6. Use **Stop sharing** before closing. Wait for cleanup. Reconnect the cable once after any USB mode changes so normal Windows drivers reload. Restore your usual Wi-Fi and cellular settings.

## When only the photo interface is active

First check the cable, unlock state, Windows driver status and Apple Devices recognition. The default policy uses only working links. A visible multiplexing configuration does not establish support for the Apple vendor command.

**Experimental options carry driver risk.** Do not run during synchronization or backup. Do not use on a production machine. These paths have not been exercised on an actual phone.

* Under **Settings**, allow a mode request only if a compatible device-scoped control transport exists. This can interrupt USB sessions. Save the profile. No new driver is installed.
* The additional configuration option can temporarily remove AppleLowerFilter from the selected device's ordered list, enable CDC grouping and change OriginalConfigurationValue. The elevated worker requires a separate confirmation. A ready WinUSB multiplexer allows Portlight to try the mode request first.
* Keep Portlight in the foreground and leave the cable connected until **Unplug the USB cable now** appears. After unplugging, wait for **Reconnect the same device now** before plugging the unlocked phone back into the same port. Complete both steps within one minute. Up to two cycles may be needed. Keep the cable connected while Portlight checks the driver and network adapter. Check the newest **Outcome** in Connection history if the session stops.
* Stop and check **Diagnostics**. Replug after stopping or a failed attempt. If a journal is pending, reconnect the original adapters and choose **Restore**. Never manually erase the recovery key or run the old uninstall script. Seek driver support if recovery fails.

## Monitoring and settings

**Connection monitor** shows USB adapter counters from Windows. Received means device to PC. Sent means PC to device. These counters include local traffic and are not a billing measure. Graph samples arrive roughly once per second. Packet totals are adapter lifetime values. Session time includes initialization and recovery.

A profile records the chosen device fingerprint, selected source, optional periodic testing, retry limit and USB policy. Save it after choosing a source. Automatic starts pin both endpoints, require an existing working link and still require elevation. For a manually selected device use **Settings → Use** to apply a saved profile. One share at a time is supported. DNS stays under Windows control.

Use F5 to refresh and Ctrl + Enter to start or stop. Minimize to the tray for background monitoring. Double-click its icon to reopen. Closing exits and requests cleanup. Tray notifications and theme are in Settings. Login startup is an optional machine-wide installer feature.

**Connection history** keeps up to 500 local attempts. Search by name or outcome. Clear history while idle. **Export report** writes a redacted JSON file. Local history and screenshots can contain personal names and network information. Review any file before sharing it.
