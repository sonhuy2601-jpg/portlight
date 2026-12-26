// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Buffers.Binary;
using System.Net;

namespace Portlight.Core;

public record Address(string Ip, int Prefix)
{
    public static uint Numeric(string ip)
    {
        var bytes = IPAddress.Parse(ip).GetAddressBytes();
        if (bytes.Length != 4) throw new FormatException("Expected IPv4.");
        return BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }

    public bool Overlaps(Address other)
    {
        int bits = Math.Min(Prefix, other.Prefix);
        if (bits is < 0 or > 32) throw new ArgumentOutOfRangeException(nameof(Prefix));
        return bits == 0 || ((Numeric(Ip) ^ Numeric(other.Ip)) >> (32 - bits)) == 0;
    }
    public bool Usable => !Ip.StartsWith("169.254.") && Ip != "0.0.0.0" && !Ip.StartsWith("127.");
    public override string ToString() => $"{Ip}/{Prefix}";
}

public record Link(Guid Id, int Index, string Name, string Description, string Kind, bool Up,
    Address[] V4, string[] V6, string[] Gateways, string[] Dns, int Metric, bool Dhcp,
    long Rx, long Tx, long PacketsIn, long PacketsOut)
{
    public Address? Ip => V4.FirstOrDefault(x => x.Usable);
    public bool Routed => Up && Index > 0 && Ip != null && Metric < int.MaxValue;
    public override string ToString() => $"{Name}  ·  {(Up ? Kind : "Offline")}";
}
public record Probe(bool Dns, bool Https, bool Gateway, DateTimeOffset Time)
{
    public bool Fresh => DateTimeOffset.UtcNow - Time < TimeSpan.FromMinutes(1);
}
public record Inventory(Device[] Devices, Link[] Links)
{
    public static readonly Inventory Empty = new([], []);
    public Link? Find(Guid? id) => Links.FirstOrDefault(x => x.Id == id);
    public bool IsDevice(Guid id) => Devices.Any(d => d.Children.Any(c => c.NetworkId == id));
}
public static class Selection
{
    public static int Quality(Device device, Child child, Link link)
    {
        if (!device.Started || device.Problem != 0 || child.NetworkId != link.Id ||
            !child.Started || child.Problem != 0 || !link.Up || link.Index <= 0 || child.Number == null)
            return -1;
        var active = device.Current;
        var control = active?.Interfaces.FirstOrDefault(i => i.Ncm && i.Number == child.Number);
        if (active != null && control == null) return -1;
        if (control == null) return child.NcmId ? 1 : -1;
        if (!control.InterruptIn) return -1;
        return 3 + (active!.Paired(control) ? 2 : 0) + (control.NcmFunctional ? 1 : 0);
    }

    public static Link? Target(Device d, Link[] links)
    {
        var ranked = (from c in d.Children from link in links
                      let score = Quality(d,c,link) where score >= 0
                      orderby score descending select (link,score)).ToArray();
        if (ranked.Length == 0 || ranked.Length > 1 && ranked[0].score == ranked[1].score) return null;
        return ranked[0].link;
    }

    public static Link? Source(Inventory inventory, Guid? pinned, IReadOnlyDictionary<Guid,Probe> results,
        IReadOnlyDictionary<Guid,DateTimeOffset> since)
    {
        int Rank(Link l) => results.TryGetValue(l.Id, out var p) && p.Fresh ? p.Https ? 2 : 0 : 1;
        return inventory.Links.Where(l => l.Routed && !inventory.IsDevice(l.Id) && (pinned == null || l.Id == pinned))
            .OrderByDescending(Rank).ThenBy(l => l.Metric)
            .ThenBy(l => since.GetValueOrDefault(l.Id, DateTimeOffset.MaxValue)).ThenBy(l => l.Id).FirstOrDefault();
    }
}

public enum Phase { Inspecting, Disconnected, Detected, Compatible, Initializing, Connecting, Sharing, Connected, Recovering, Stopping, Error }
public enum Code { Ok, Denied, Busy, Unavailable, Control, UnknownMode, Rejected, NcmTimeout, WrongTarget, NoSource,
    SharingBusy, IcsUnavailable, Conflict, StaticIp, Verify, Restore, Cancelled, Timeout, NoPeer, Interrupted, Unknown,
    UsbBusy, WinUsbOpen, WinUsbInit, ModeRead, ModeWrite, ReplugTimeout, InactiveNcm, JournalIo, WorkerLost, SettingsIo,
    UnplugTimeout, BindingChanged, UsbNotReady, UsbLayout, FilterActive, NoNcmDescriptor, NcmDriver, NcmLink }
public enum Step { Start, Elevation, Inventory, SharingCheck, UsbSettings, Replug, OpenControl, GetMode, SetMode, FindNcm, VerifyTarget, SharingSetup, Monitor, Rollback,
    Unplug, CheckUsb }

public sealed class Fault(Code code, int? nativeError=null) : Exception(Describe(code))
{
    public int? NativeError => nativeError;
    public Code Code => code;
    public static string Describe(Code code) => code switch
    {
        Code.UsbBusy => "The USB interface is busy or access was denied. Finish syncing or backing up and close apps using this device.",
        Code.WinUsbOpen => "Windows could not open the WinUSB interface. Unlock the device, reconnect and refresh Devices.",
        Code.WinUsbInit => "The detected driver did not initialize a WinUSB handle. Check its binding in Devices.",
        Code.ModeRead => "WinUSB could not read the USB mode. No switch was sent. Check for an app holding the interface.",
        Code.ModeWrite => "The USB switch did not return a valid acknowledgement. Reconnect and inspect Devices before retrying.",
        Code.UnplugTimeout => "Windows did not detect removal. Next time, leave the cable out until Portlight asks you to reconnect.",
        Code.ReplugTimeout => "The same device did not return in time. Unlock it, reconnect to the original USB port and refresh Devices.",
        Code.BindingChanged => "The USB driver changed during initialization. Check the driver and PnP status in Devices.",
        Code.UsbNotReady => "Windows saw the phone but its USB driver did not start. Check the PnP status in Devices.",
        Code.UsbLayout => "Windows could not read the active USB configuration. Check Devices after reconnecting.",
        Code.FilterActive => "The Apple filter is still present. Check Devices before retrying. Do not remove drivers manually.",
        Code.NoNcmDescriptor => "The phone returned without an NCM configuration after the USB mode request. Check Devices.",
        Code.NcmDriver => "NCM is active but Windows has no working USB network adapter for it. Check the driver and PnP status in Devices.",
        Code.NcmLink => "Windows found a USB network adapter but no unique working NCM link. Check Devices and Network connections.",
        Code.InactiveNcm => "The device advertised NCM but Windows selected another USB configuration. No sharing was enabled.",
        Code.JournalIo => "Windows could not write or read the session journal. Check Diagnostics for pending recovery.",
        Code.WorkerLost => "Portlight lost contact with its sharing worker. Check Diagnostics before retrying.",
        Code.SettingsIo => "The profile could not be saved. Check write access to the local Portlight folder.",
        Code.Denied => "Administrator access was denied. Approve Windows elevation to share.",
        Code.Busy => "Another sharing session is active. Stop it first.",
        Code.Unavailable => "USB device disconnected. Reconnect the same device.",
        Code.Control => "No matching USB control endpoint. Use an existing compatible NCM or managed driver binding.",
        Code.UnknownMode => "Unrecognized USB mode. No switch was sent.",
        Code.Rejected => "The device declined mode 3. Unlock it and reconnect.",
        Code.NcmTimeout => "NCM did not come up. Check the active configuration, driver and USB filters.",
        Code.WrongTarget => "The selected NCM link changed or is ambiguous. Inspect Devices.",
        Code.NoSource => "The selected source has no usable IPv4 route.",
        Code.SharingBusy => "Windows already shares another connection. Check Mobile Hotspot and Sharing settings.",
        Code.IcsUnavailable => "Windows sharing is unavailable. Check SharedAccess, adapter support and group policy.",
        Code.Conflict => "Cannot establish a conflict-free Windows sharing scope. Check local subnets and routes.",
        Code.StaticIp => "The USB adapter has custom IP or DNS settings. They were left untouched.",
        Code.Verify => "Windows did not confirm the requested sharing configuration.",
        Code.Restore => "Recovery pending. Reconnect the original adapters and run Restore in Diagnostics.",
        Code.Cancelled => "Stopped by user",
        Code.Timeout => "The operation timed out. Verify system state in Diagnostics.",
        Code.NoPeer => "No reachable USB peer. Check Ethernet and automatic IP settings on the device.",
        Code.Interrupted => "A previous session ended unexpectedly.",
        Code.Ok => "Sharing stopped",
        _ => "Operation failed. Check Diagnostics."
    };
}
