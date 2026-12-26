# Windows network sharing

## Discovery and selection

The .NET NetworkInterface API supplies addresses, gateways, DNS, link status and counters, including virtual and broadband interfaces. Windows IP Helper supplies IPv4 defaults and neighbors. The app excludes loopback, links without a preferred usable IPv4 address or default route, and USB destinations mapped to Apple devices. Some VPNs route with split prefixes only. Such routes do not qualify here.

Network identity is a GUID. Names can change. Automatic ranking prefers a recent successful adapter test over an untested source, followed by a failed test. It then minimizes route metric, prefers longer continuous availability and breaks ties by GUID. A selected source is frozen per session. Disconnecting the source can trigger bounded recovery on that same GUID. There is no silent cross-network failover.

Sources include [Windows IP Helper route enumeration](https://learn.microsoft.com/en-us/windows/win32/api/iphlpapi/nf-iphlpapi-getipforwardtable), [Windows neighbor table](https://learn.microsoft.com/en-us/windows-hardware/drivers/network/getipnettable2) and [Windows socket IP options](https://learn.microsoft.com/en-us/windows/win32/winsock/ipproto-ip-socket-options).

## Sharing transaction

1. The elevated worker reads HNetCfg.HNetShare and refuses *any* enabled share. Enabling a new public role can disable a previous share automatically. See [INetSharingConfiguration::EnableSharing](https://learn.microsoft.com/en-us/windows/win32/api/netcon/nf-netcon-inetsharingconfiguration-enablesharing). This exclusion is how the application preserves prior sharing arrangements. There is no takeover mode.
2. The selected USB interface must be operational, different from the public source, set to DHCP, without a pre-existing usable IPv4 address, static gateway or custom DNS. The initial Windows sharing address is read from SharedAccess Parameters ScopeAddress. A missing value blocks preflight. The preview assumes a /24 prefix for that address, checks overlap with other IPv4 addresses and non-default routes and requires a matching private address and prefix after activation. Other prefixes cause failure and rollback. Some VPNs may be conservatively excluded.
3. Journal the GUIDs, network baseline, USB metadata and planned role **before** each enable. Enable only the selected public GUID with role 0 and private GUID with role 1. Re-read roles and private IP. ICS supplies NAT, basic DHCP and DNS forwarding where Windows permits them. [Windows service documentation](https://learn.microsoft.com/en-us/support/windows-server/networking/service-overview-and-network-port-requirements) describes the service. No independent DHCP server runs.
4. On stop, check for unexpected roles before removing the private and public roles. Wait for Windows to restore DHCP. If it retains the exact private static address, original DNS and no gateway, a narrowly scoped system netsh command can request DHCP on that same verified interface. Other changes block restoration and retain the journal. The app never resets the entire stack or silently stops Mobile Hotspot.
5. Dynamic leases, transient IPv6 routes, firewall side effects managed by ICS and settings outside the recorded subset cannot be reconstructed exactly. Check backup and recovery on the target OS before deployment. A concurrent identical change by another ICS client cannot be distinguished from the app's own change.

## Interpreting tests

| Observation | What it establishes |
| --- | --- |
| USB present | A parent devnode exists. |
| NCM operational | A matching started PnP function maps to one up network link. |
| IPv4 configured | Both ICS roles and expected private address were observed. |
| Reachable peer | A reachable same-prefix IPv4 neighbor exists on the chosen USB adapter. This does not identify a DHCP ACK. A stale or sleeping peer may be missed. |
| Gateway ping | A directly connected gateway responded to ICMP. Windows routes this ping. Lack of a response can reflect filtering. |
| Source DNS | A bound IPv4 UDP query to a configured resolver returned an A record for www.microsoft.com. Direct DNS can be blocked by policy. |
| Source web | The source-bound connection passed certificate validation and returned an HTTP success or redirect for a HEAD request. Proxies and captive portals can affect it. |
| Browser callback | A local USB-subnet client fetched the test page and reported loading a fresh HTTPS image using a random per-test path. Other routes must be disabled manually. A client could forge the callback. It is diagnostic evidence only. |

There is no embedded traffic capture, Windows Filtering Platform callout, firewall rule or kernel extension. [WFP](https://learn.microsoft.com/en-us/windows/win32/fwp/about-windows-filtering-platform) would increase privileged integration and privacy exposure. This release shows IPv6 address information but configures only IPv4 sharing. It does not manage DNS preferences, advertise IPv6 prefixes or certify internet reachability without the browser step.
