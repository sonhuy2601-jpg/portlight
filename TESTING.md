# Verification plan

Refer to [the release report](RELEASE_REPORT.md) for the executed subset. This plan includes pending tests. Passing a fixture or reading a physical descriptor does not qualify a device for tethering.

## Automated coverage

The test runner in tests/Portlight.Tests executes domain and integration checks. [Development](DEVELOPMENT.md) gives exact commands.

| Area | Evidence |
| --- | --- |
| USB | Variable configuration values and indices, malformed sizes, missing endpoints, union and alternate setting, unexpected modes and acknowledgements. |
| Issue 3 | Failed MI_04 and healthy MI_02, reversed numbers with a stale up link, a different MI, duplicate candidates, contradictory descriptors, failed parent, separate parents and a reset. |
| Networks | Default routes, stable identity, pinned source loss, probe rank, prefix overlap, bad DNS answer and a valid A record. |
| Issue 1 | Synthetic journal reload, missing and nonzero registry value restoration, binary and ordered multi-string restoration, intervening filter changes, unrelated sharing refusal, failed private enable and repeated restoration. |
| Runtime | Errors after a USB write, DNS protection, counter resets, atomic settings, redaction, session state, cancellation, bounded retries and reconnect after rename. |
| Browser test | Two real loopback endpoints exercise page serving and callback nonce handling. A client simulates the callback. No physical device or external image load is implied. |
| Host | Optional enumeration, route, actual bound DNS, ping and TLS tests. WPF rendering in two themes. |
| Installer | Isolated per-user install and repair, hash comparisons, removal and repeat removal. Separate administrative image and ZIP verification. |

## Required lab work

1. Snapshot a disposable Windows installation. Record OS, architecture, GUIDs, USB hierarchy, driver packages, registry presence and types, ordered filters, IP and DNS settings, role map, firewall policy and reachability. Protect the raw baseline locally.
2. Run a full machine installation, repair, removal and reinstall. Simulate interruptions during component execution on independent VM snapshots. Verify rollback, shortcuts, runtime inventory, optional startup, preserved user files and unrelated settings. Test UAC cancellation and attempts by another user.
3. Exercise each [matrix row](COMPATIBILITY.md). Start without a cable, then lock, unlock, attach, remove, reconnect and add a second device. Verify stale adapter rejection and that only the intended parent can receive a request. Test initial, auxiliary, failed-start and unavailable WinUSB paths.
4. Close sync applications before any advanced test. Review the elevated warning. Cancel at each reconnect step and simulate worker failure at every journal boundary. Verify exact registry equality and preserved filter ordering. Test a driver update and a competing edit. Conflicts should retain the journal and refuse destructive cleanup.
5. Verify unrelated sharing and Mobile Hotspot are preserved. Test Wi-Fi, Ethernet, cellular, multiple routed adapters, blocked ICMP, VPNs, overlapping subnets, failed DNS and a missing service. Check routes and the actual private prefix.
6. Obtain independent evidence of a DHCP exchange in a controlled lab. Turn off Wi-Fi and cellular. Confirm a fresh HTTPS fetch in Safari, DNS resolution and the local callback. Compare counters with an independent transfer. Disconnect the source, resume from sleep, rename and restore the original source. Confirm no unintended switch or unbounded retries.
7. Exit during sharing, simulate UI failure and interrupt removal. Require a verified baseline or an actionable recovery block. Replug and confirm normal photo access, sync and backup. In case of a bug check stop testing and preserve a private dump for diagnosis.

Release gates include independent security review, signed packages, production MSI testing, a verified device on each supported platform, endpoint isolation, recovery and reproducible end-to-end results.
