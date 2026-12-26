// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

namespace Portlight.Core;

public enum IssueKind { StaleIp, OrphanIcs, OrphanJournal, UsbBusyHint, UnknownModeHint, NcmConfigHint }

public record Issue(IssueKind Kind, Guid? Adapter, bool Fixable, string Detail)
{
    public string Key => Kind switch
    {
        IssueKind.StaleIp when Adapter is Guid g => $"stale-ip:{g:N}",
        IssueKind.OrphanIcs when Adapter is Guid g => $"orphan-ics:{g:N}",
        IssueKind.OrphanJournal => "orphan-journal",
        _ => Kind.ToString()
    };

    public string Wire => $"Issue {Kind} {(Adapter.HasValue ? Adapter.Value.ToString("N") : "-")} {(Fixable ? "1" : "0")} {Detail.Replace('\r', ' ').Replace('\n', ' ')}";

    public static Issue? Parse(string line)
    {
        if (!line.StartsWith("Issue ", StringComparison.Ordinal)) return null;
        var parts = line.Split(' ', 5);
        if (parts.Length != 5 || !Enum.TryParse<IssueKind>(parts[1], out var kind) || !Enum.IsDefined(kind)) return null;
        Guid? adapter = null;
        if (parts[2] != "-")
        {
            if (!Guid.TryParseExact(parts[2], "N", out var parsed)) return null;
            adapter = parsed;
        }
        if (parts[3] is not ("0" or "1")) return null;
        return new(kind, adapter, parts[3] == "1", parts[4]);
    }
}

public static class Doctor
{
    public static string FormatMode(int native) =>
        $"{(native >> 24) & 0xFF}:{(native >> 16) & 0xFF}:{(native >> 8) & 0xFF}:{native & 0xFF}";

    public static bool IsAllowedFixKey(string key) =>
        key == "orphan-journal" ||
        (key.StartsWith("stale-ip:", StringComparison.Ordinal) && Guid.TryParseExact(key[9..], "N", out _)) ||
        (key.StartsWith("orphan-ics:", StringComparison.Ordinal) && Guid.TryParseExact(key[11..], "N", out _));

    public static Issue[] Diagnose(
        Inventory inventory,
        IReadOnlyDictionary<Guid, int> roles,
        Journal? journal,
        Func<Guid, Baseline?> inspectIp,
        string? icsScopeIp,
        Session? lastSession = null)
    {
        List<Issue> issues = [];

        // 1. Stuck recovery journal when ICS is already idle, no USB registry edits remain, and target adapter is absent.
        if (journal is { Version: 1, Sharing.Count: 0, ArmedIndex: null, Changes: null } &&
            journal.Target != Guid.Empty && roles.Count == 0 && inventory.Find(journal.Target) == null)
        {
            issues.Add(new(IssueKind.OrphanJournal, journal.Target, true,
                "Recovery journal left behind after disconnect; ICS is empty and no USB driver edits remain."));
        }

        // 2. Orphan private ICS flag (Role=1 on Apple NCM adapter with no Role=0 public source).
        if (roles.Count > 0 && !roles.Values.Contains(0))
        {
            foreach (var (id, role) in roles)
            {
                if (role == 1 && (inventory.IsDevice(id) || journal?.Target == id))
                {
                    var name = inventory.Find(id)?.Name ?? id.ToString("D");
                    issues.Add(new(IssueKind.OrphanIcs, id, true,
                        $"Orphaned private ICS flag on {name} with no active internet source."));
                }
            }
        }

        // 3. Stale IP/gateway on an Apple NCM adapter (including hidden IPAddress while EnableDHCP=1).
        foreach (var device in inventory.Devices)
        {
            foreach (var child in device.Children.Where(c => c.NcmId && c.NetworkId.HasValue))
            {
                var id = child.NetworkId!.Value;
                var b = inspectIp(id);
                if (b == null) continue;
                bool hasStaleDhcpIp = b.Dhcp && (b.Addresses.Length > 0 || b.Gateways.Length > 0);
                bool hasStaleScopeIp = !string.IsNullOrEmpty(icsScopeIp) && b.Addresses.Contains(icsScopeIp);
                if (hasStaleDhcpIp || hasStaleScopeIp)
                {
                    var name = inventory.Find(id)?.Name ?? $"MI_{child.Number:X2}";
                    var addrs = b.Addresses.Length > 0 ? string.Join(", ", b.Addresses) : string.Join(", ", b.Gateways);
                    issues.Add(new(IssueKind.StaleIp, id, true,
                        $"Stale IP/gateway ({addrs}) on {name} (EnableDHCP={(b.Dhcp ? 1 : 0)})."));
                }
            }
        }

        // 4. Report-only diagnostic hints (never auto-edit drivers or services).
        if (lastSession?.Reason == Code.UnknownMode && lastSession.NativeError is int mode)
            issues.Add(new(IssueKind.UnknownModeHint, null, false,
                $"Last GET_MODE reply was {FormatMode(mode)} (0x{mode:X8}); report this mode if it repeats."));
        else if (lastSession?.Reason == Code.UsbBusy)
            issues.Add(new(IssueKind.UsbBusyHint, null, false,
                "USB interface was busy. Close Apple Devices or iTunes before retrying."));
        else if (lastSession?.Reason is Code.InactiveNcm or Code.NcmDriver)
            issues.Add(new(IssueKind.NcmConfigHint, null, false,
                "NCM was exposed but inactive or ungrouped. Review Option 2 in Settings (explicit consent required)."));

        return issues.ToArray();
    }
}
