# Troubleshooting

| Symptom | Safe next step |
| --- | --- |
| No USB device | Unlock the device, use a known data cable and connect directly. Follow [Apple's connection checks](https://support.apple.com/en-us/108643). Refresh with F5. |
| Photo transfer only | Check the active USB configuration. An alternate multiplexer does not establish NCM support. Review [experimental controls](DRIVER_DESIGN.md) before considering any lab trial. |
| No compatible control endpoint | Another app may own WinUSB or the compatible driver may be absent. Finish backups first. Do not replace unrelated bindings or disable driver-signature checks. |
| NCM PnP problem 10 or no network adapter | Inspect all functions on this parent. A working peer may coexist with a failed auxiliary function. Do not select by MI number, disable photo import or delete filters. |
| Reconnect prompt | Wait for **Unplug the USB cable now**. After removal, wait for **Reconnect the same device now**. Use the original port and keep the phone unlocked. Complete both steps within one minute. |
| UnplugTimeout / ReplugTimeout | Windows missed the removal or the original phone did not return in time. Check the cable and original port. |
| CheckUsb / Control | The phone returned but the control transport was unavailable. After recovery, check Devices for a working WinUSB interface before trying the first advanced option alone. |
| FindNcm / NoNcmDescriptor | Windows did not see an NCM configuration following the mode request. A trusted phone can still have this result. Export a redacted report and avoid repeated attempts. |
| FindNcm / InactiveNcm | Windows selected another USB configuration. Check the active configuration in Devices. |
| NcmDriver / NcmLink | Check Devices for NCM PnP codes, then Network connections for a unique operational adapter on this phone. |
| No selected source | Check for a preferred IPv4 address and active default route. Manually select an eligible source if a pinned GUID disappeared. |
| Gateway unanswered | Some routers drop echo requests. Compare the source DNS and HTTPS tests before diagnosing a failure. |
| DNS or HTTPS failure | Check upstream sign-in, DNS and VPN policy. The direct test uses an IPv4 resolver and does not use a system HTTP proxy. |
| ICS not available | Ensure local policy permits Windows sharing and SharedAccess is available. Use an administrative account with normal UAC. No service start mode is changed by Portlight. |
| Existing share or Mobile Hotspot | Portlight declines takeover. Keep the current setup if it is needed. An administrator can plan a separate maintenance window. |
| Subnet conflict | Compare routes and addresses under Network connections. Use an approved alternate upstream network. Do not edit the registry to force a subnet. |
| Custom USB IP | Preserve manual settings. Use a clean lab adapter configured for automatic IPv4 and DNS. |
| Peer or DHCP unconfirmed | Check Settings → Ethernet on the device for an address in the observed private prefix, a router and DNS. Renew automatically there if available. Do not treat 169.254.x.x as a routed address. |
| Browser test blocked | Use Safari with Wi-Fi and cellular off. Check the exact HTTP URL and current two-minute window. Respect firewall policy and try a new HTTPS page directly. |
| Recovery pending | Stop other sharing tools. Reconnect the original adapters. Run Restore, check the prior settings and replug. If restoration is still blocked, preserve the journal and contact an administrator. |
| Blue screen or repeated driver reset | Stop testing. Preserve a private dump, Windows build, device driver versions and event times. A WDF stop code alone cannot identify the cause. See [Microsoft's bug check reference](https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-0x10d---wdf-violation). |

Export a redacted report from Diagnostics. Avoid sharing screenshots that reveal network details. Do not run the archived setup or uninstaller to fix a Portlight session.
