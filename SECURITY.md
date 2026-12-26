# Security and recovery

Use a non-production Windows machine for the experimental transport. These locally built binaries are unsigned. Verify the MSI and its origin independently before approval. The supplied SHA-256 file detects changes relative to a trusted copy. Hashes distributed with a binary do not establish who published it.

## Trust boundaries

* The main desktop process requests asInvoker. Startup, inventory, settings and monitoring require no administrator token. Do not run the main UI elevated. Prefer the MSI with its protected Program Files location. Elevating binaries from a writable or shared directory is unsafe.
* Sharing and manual recovery launch the same executable with Windows runas. The broker accepts a fixed operation, a random pipe name, a device fingerprint, one GUID and an enumerated policy. It re-enumerates the device and source. The pipe carries status out of the broker. It cannot carry arbitrary commands, file paths or registry values. The client uses anonymous impersonation level. Same-user pipe ACLs may prevent a different administrator account from performing over-the-shoulder elevation.
* The session mutex is global. The GUI mutex is per login session. A held lock can deny service. A second broker must never run concurrent changes. Disconnecting the status pipe normally initiates cleanup at the next write. An open elevation or driver confirmation prompt can delay cancellation. A kernel or COM hang can exceed the UI timeout.
* An additional elevated prompt protects temporary USB staging. It can interrupt sync, enumeration, backups and normal photo access. Only the selected node and its existing driver key are eligible. It does not modify class-wide filters, install packages, disable a service, bypass signing, alter Secure Boot or make broad network changes.
* Windows is responsible for verifying installed drivers. The app does not attest preinstalled filter binaries or bypass their ACLs. A malicious device can spoof identifiers. Use only trusted hardware. A signed release, independent installer and privilege-boundary review, and supervised driver testing are required before deployment.

## State ownership

The version 1 recovery record lives under HKLM\SOFTWARE\Portlight.68ADEB66.Session.v1, with ACLs restricted to administrators and SYSTEM. Intent is serialized to a single registry value and flushed before a mutation. A snapshot records configuration values with type and presence, ordered upper and lower filters, driver key and INF identity, child services, initial sharing roles and the target's DHCP/static configuration. The code only writes known fields. Settings are restored against expected values. If someone else changed a field, the app refuses to overwrite it. A failed attempt can leave the original hardware configuration inactive until a cable replug.

The MSI uses Windows Installer transactions and component ownership. Its self-contained payload includes manifest.json with SHA-256 for each distributed file except the manifest itself. Installation identity and schema are versioned by MSI ProductVersion and the recovery journal version. The optional Run entry has a unique name and an existing-value guard. Windows Installer manages its removal. Avoid editing that entry directly. Windows-owned driver-store contents, caches and installation logs are outside Portlight's ownership.

## Privacy

Settings, device fingerprints, local adapter and device names in history, and logs are stored under %LOCALAPPDATA%\Portlight with inherited user permissions. A stable SHA-256 fingerprint is pseudonymous. Local files are not application-encrypted. History keeps 500 entries. Event records exclude raw device identifiers and rotate near 500 KB with one prior file. The exported allowlist omits addresses, names, instance paths, GUIDs, local history and fingerprints. Review reports before sharing them.

There is no telemetry, auto-updater or runtime dependency download. Only opt-in network checks contact Microsoft web infrastructure and your configured resolvers. A source check can send unencrypted UDP DNS. The device check briefly serves an HTTP page bound to the private IPv4 address and an ephemeral port. It accepts same-prefix clients and validates the Host header and a short-lived random callback path. No personal content or credentials are collected.

## Incident procedure

Stop sharing and preserve the journal. Reconnect the original device and adapters, then use **Restore** in Diagnostics. Confirm the sharing roles, USB driver and original connectivity before restarting. If recovery remains blocked, leave the journal in place and seek administrator assistance. Never delete filters by name, blindly set registry defaults or run the legacy removal script. In a crash investigation, preserve the dump privately. Do not post raw dumps to a public issue tracker.
