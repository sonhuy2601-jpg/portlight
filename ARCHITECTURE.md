# Portlight architecture

The solution separates domain decisions, Win32 integration, presentation and packaging. The runtime has no Python, script execution, permanent service or downloaded dependencies.

| Project | Responsibilities |
| --- | --- |
| src/Portlight.Core | Descriptor parser, endpoint and network selection, typed failures, history, probe records, throughput, retry policy and transactional state. No Windows API calls. |
| src/Portlight.Windows | PnP enumeration, hub requests, vendor transport, network state, probes, ICS, recovery ledger, orchestrator and elevated worker. |
| src/Portlight.Desktop | Standard-token WPF shell, tray, notifications, profile editor, device and connection views, report export. |
| tests/Portlight.Tests | Executable regression suite with injected drivers, sharing roles, storage and lease doubles. Separate read-only host and WPF rendering options. |
| installer | WiX MSI, startup feature, isolation test variant, payload verification and icon generation. |

## Session lifetime

1. WPF receives WM_DEVICECHANGE, network events and resume signals. A 650 ms debounce coalesces arrivals. A 20 s fallback covers missed notifications. A failed inventory is marked stale. A single physical device may be selected automatically.
2. The shell holds device fingerprints and adapter GUIDs. It passes the selected device and source to Coordinator. The elevated worker independently resolves them. UI snapshots cannot supply driver or registry paths.
3. The worker serializes access with a global mutex and persists a versioned HKLM intent before mutation. It can use an existing adapter, an existing control binding, or the separately approved advanced configuration path.
4. The worker publishes progress to a random local named pipe and checks its connection via writes. The UI can cancel by closing the pipe. A disconnected UI, failed verification or unavailable source unwinds the session. A wedged native call or worker crash can leave a journal for explicit recovery. No kernel watchdog is present.
5. Sharing requires both roles and a matching host IP. A separate browser callback promotes the state to Connected for up to two minutes. USB adapter samples drive the graph. Bounded recoverable failures retain the selected source and parent. Retries that would repeat an experimental switch are suppressed.
6. Normal exit requests cleanup, waits for completion and writes history. An interrupted current record is identified on restart. A pending journal blocks a new start until recovery succeeds.

## Boundaries and extension points

IDiscovery and ILease allow controller tests without privileged operations. IControl admits only parameterized vendor reads. ISharing, ILedger and IUsbSettings let the transaction replay the same failure paths in memory. The Windows code owns all registry locations. The current worker uses one aggregate network and one private endpoint. Supporting independent concurrent sessions needs a different sharing backend and ownership model.

UI work is dispatched on the WPF synchronization context. Native inventory and IP queries are offloaded, probes use cancellation tokens, and the elevated COM worker runs on its own STA. Session history keeps up to 500 records. The last unsuccessful write disables new starts to protect recoverability. See [security](SECURITY.md) for the trust boundary and [audit](docs/AUDIT.md) for the technology evaluation.
