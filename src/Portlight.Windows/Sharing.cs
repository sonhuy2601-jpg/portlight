// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Portlight.Core;

namespace Portlight.Windows;

public sealed class MachineLedger : ILedger
{
    const string Path = @"SOFTWARE\Portlight.68ADEB66.Session.v1";
    public static bool Pending
    {
        get
        {
            try { using var k = Registry.LocalMachine.OpenSubKey(Path); return k != null; }
            catch (UnauthorizedAccessException) { return true; }
            catch (System.Security.SecurityException) { return true; }
        }
    }
    public Journal? Read()
    {
        using var k = Registry.LocalMachine.OpenSubKey(Path);
        if (k == null) return null;
        if (k.GetValue("Intent") is not string data) throw new Fault(Code.Restore);
        return JsonSerializer.Deserialize<Journal>(data) ?? throw new Fault(Code.Restore);
    }
    public void Commit(Journal j)
    {
        var security = new RegistrySecurity();
        security.SetAccessRuleProtection(true,false);
        foreach (var type in new[] {WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid})
            security.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier(type,null), RegistryRights.FullControl,AccessControlType.Allow));
        using var k = Registry.LocalMachine.CreateSubKey(Path,RegistryKeyPermissionCheck.ReadWriteSubTree,security);
        k.SetValue("Intent",JsonSerializer.Serialize(j),RegistryValueKind.String);
        k.Flush();
    }
    public void Clear()
    {
        using (var key = Registry.LocalMachine.OpenSubKey(Path))
            if (key == null || key.ValueCount != 1 || key.SubKeyCount != 0 || key.GetValue("Intent")==null)
                throw new Fault(Code.Restore);
        Registry.LocalMachine.DeleteSubKey(Path);
        // Reopening in Transaction.Restore verifies that the journal is absent.
    }
}

public sealed class DeviceSettings : IUsbSettings
{
    const string IndexName = "OriginalConfigurationValue";
    static Setting Capture(RegistryKey? k,string name)
    {
        var value = k?.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value == null) return new(name,-1,null);
        string data = value is int number ? number.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : JsonSerializer.Serialize(value);
        return new(name,(int)k!.GetValueKind(name),data);
    }
    public static Binding Snapshot(Device device)
    {
        using var dev = Cm.DeviceKey(device.Instance) ?? throw new Fault(Code.Unavailable);
        using var parameters = dev.OpenSubKey("Device Parameters");
        using var driver = Registry.LocalMachine.OpenSubKey(Cm.ClassPath+device.Driver);
        return new(device.Instance,device.Driver,device.Inf,
            [Capture(dev,"UpperFilters"),Capture(dev,"LowerFilters"),Capture(parameters,IndexName),
             Capture(parameters,"AltConfigurationValue"),Capture(driver,"EnumeratorClass")],
             device.Children.Select(c=>c.Service).ToArray());
    }

    static RegistryKey Key(Binding b, string name, bool write)
    {
        if (!b.Instance.StartsWith(@"USB\VID_05AC&PID_",StringComparison.OrdinalIgnoreCase) ||
            b.Instance.Split('\\').Length != 3) throw new Fault(Code.Restore);
        using var dev = Cm.DeviceKey(b.Instance);
        if ((string?)dev?.GetValue("Driver") != b.Driver || dev == null) throw new Fault(Code.Restore);
        using var driver=Registry.LocalMachine.OpenSubKey(Cm.ClassPath+b.Driver);
        if (driver?.GetValue("InfPath") as string != b.Inf ||
            !string.Equals(dev.GetValue("Service") as string,"usbccgp",StringComparison.OrdinalIgnoreCase))
            throw new Fault(Code.Restore);
        string path=name switch
        {
            "EnumeratorClass"=>Cm.ClassPath+b.Driver,
            "LowerFilters"=>Cm.EnumPath+b.Instance,
            IndexName=>Cm.EnumPath+b.Instance+@"\Device Parameters",
            _=>throw new Fault(Code.Restore)
        };
        return Registry.LocalMachine.OpenSubKey(path,write) ?? throw new Fault(Code.Restore);
    }
    public Setting Read(Binding binding,string name)
    {
        using var k = Key(binding,name,false);
        return Capture(k,name);
    }
    public void Write(Binding binding,Setting value)
    {
        using var k = Key(binding,value.Name,true);
        if (value.Type == -1) k.DeleteValue(value.Name,false);
        else if (value is {Name:"LowerFilters",Type:7}) k.SetValue(value.Name,JsonSerializer.Deserialize<string[]>(value.Data!)!,RegistryValueKind.MultiString);
        else if (value is {Name:"EnumeratorClass",Type:3}) k.SetValue(value.Name,JsonSerializer.Deserialize<byte[]>(value.Data!)!,RegistryValueKind.Binary);
        else if (value is {Name:IndexName,Type:4}) k.SetValue(IndexName,int.Parse(value.Data!,System.Globalization.CultureInfo.InvariantCulture),RegistryValueKind.DWord);
        else throw new Fault(Code.Restore);
        k.Flush();
    }
}

public sealed class WindowsSharing : ISharing
{
    public static bool Available => Type.GetTypeFromProgID("HNetCfg.HNetShare") != null &&
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\SharedAccess","Start",null) is int start && start != 4;

    static Dictionary<Guid,int> Visit(Guid? change=null,int? role=null)
    {
        if (!Available) throw new Fault(Code.IcsUnavailable);
        var map = new Dictionary<Guid,int>();
        dynamic manager = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.HNetShare",true)!)!;
        try
        {
            if (!manager.SharingInstalled) throw new Fault(Code.IcsUnavailable);
            dynamic connections = manager.EnumEveryConnection;
            if (connections is null) throw new Fault(Code.IcsUnavailable);
            try
            {
                foreach (dynamic connection in connections)
                {
                    try
                    {
                        dynamic props = manager.NetConnectionProps(connection);
                        Guid id;
                        try { id = Guid.Parse((string)props.Guid); }
                        finally { Marshal.ReleaseComObject(props); }
                        dynamic config = manager.INetSharingConfigurationForINetConnection(connection);
                        try
                        {
                            if (change == id)
                            {
                                if (role.HasValue) config.EnableSharing(role.Value);
                                else config.DisableSharing();
                                return map;
                            }
                            if (config.SharingEnabled) map.Add(id,(int)config.SharingConnectionType);
                        }
                        finally { Marshal.ReleaseComObject(config); }
                    }
                    finally { Marshal.ReleaseComObject(connection); }
                }
                if (change.HasValue) throw new Fault(Code.IcsUnavailable);
            }
            finally { Marshal.ReleaseComObject(connections); }
            return map;
        }
        finally { Marshal.ReleaseComObject(manager); }
    }

    public Dictionary<Guid,int> Roles() => Visit();
    public void Set(Guid id,int? role) => Visit(id,role);
    public Address Scope(Guid target)
    {
        const string key = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters";
        if (Registry.GetValue(key,"ScopeAddress",null) is not string ip ||
            !System.Net.IPAddress.TryParse(ip,out var address) || address.GetAddressBytes().Length != 4)
            throw new Fault(Code.Conflict);
        var scope = new Address(ip,24);
        var links = Network.Read();
        int index = links.Single(x => x.Id == target).Index;
        if (!scope.Usable || links.Where(l=>l.Id!=target).Any(l=>l.V4.Any(scope.Overlaps))
            || Network.Routes().Any(r=>r.Index!=index && r.Subnet.Prefix>0 && scope.Overlaps(r.Subnet)))
            throw new Fault(Code.Conflict);
        return scope;
    }

    public static string? ScopeIp =>
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters","ScopeAddress",null) as string;

    public Baseline? TryInspect(Guid id)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id.ToString("B"));
        if (key == null) return null;
        string[] Static(string name) => Cm.Values(key,name).Where(x=>x.Length>0 && x!="0.0.0.0").ToArray();
        return new(key.GetValue("EnableDHCP") is 1,Static("IPAddress"),Static("DefaultGateway"),
            (string?)key.GetValue("NameServer") ?? "");
    }

    public static void ResetAdapterToBaseline(Guid id, Baseline baseline)
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id.ToString("B"), true);
        if (key == null) return;
        key.SetValue("IPAddress", baseline.Addresses, RegistryValueKind.MultiString);
        key.SetValue("SubnetMask", baseline.Addresses.Length == 0 ? [] : Cm.Values(key, "SubnetMask"), RegistryValueKind.MultiString);
        key.SetValue("DefaultGateway", baseline.Gateways, RegistryValueKind.MultiString);
        key.SetValue("EnableDHCP", baseline.Dhcp ? 1 : 0, RegistryValueKind.DWord);
        key.Flush();
    }

    public static void ResetAppleNcmStaleIp(Guid id, Device[] devices, bool clearDns = false)
    {
        // Hard safety guard: only ever modify a verified Apple CDC-NCM child adapter.
        if (!devices.Any(d => d.Children.Any(c => c.NcmId && c.NetworkId == id)))
            throw new Fault(Code.WrongTarget);
        using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id.ToString("B"), true)
            ?? throw new Fault(Code.Restore))
        {
            key.SetValue("IPAddress", Array.Empty<string>(), RegistryValueKind.MultiString);
            key.SetValue("SubnetMask", Array.Empty<string>(), RegistryValueKind.MultiString);
            key.SetValue("DefaultGateway", Array.Empty<string>(), RegistryValueKind.MultiString);
            if (clearDns) key.SetValue("NameServer", "", RegistryValueKind.String);
            key.SetValue("EnableDHCP", 1, RegistryValueKind.DWord);
            key.Flush();
        }
        var link = Network.Read().SingleOrDefault(l => l.Id == id);
        if (link is { Index: > 0 })
        {
            using var process = Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,"netsh.exe"))
            {
                UseShellExecute=false,CreateNoWindow=true,
                ArgumentList={"interface","ipv4","set","address","name="+link.Index,"source=dhcp"}
            });
            process?.WaitForExit(10000);
        }
    }

    public Baseline Inspect(Guid id) => TryInspect(id) ?? throw new Fault(Code.Restore);
    public void RestoreIp(Guid id, Baseline before, Address scope)
    {
        bool Matches(Baseline b) => b.Dhcp == before.Dhcp && b.Addresses.SequenceEqual(before.Addresses)
            && b.Gateways.SequenceEqual(before.Gateways) && b.Dns == before.Dns;
        for (int i=0;i<8;i++)
        {
            if (Matches(Inspect(id))) return;
            Thread.Sleep(250);
        }
        var current = Inspect(id);
        var link = Network.Read().SingleOrDefault(l=>l.Id==id);
        if (!before.Dhcp || link?.Ip != scope || current.Dhcp || current.Dns!=before.Dns ||
            current.Gateways.Length!=0 || !current.Addresses.SequenceEqual([scope.Ip])) throw new Fault(Code.Restore);
        using var process = Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,"netsh.exe"))
        {
            UseShellExecute=false,CreateNoWindow=true,
            ArgumentList={"interface","ipv4","set","address","name="+link.Index,"source=dhcp"}
        });
        if (process==null || !process.WaitForExit(10000) || process.ExitCode!=0 || !Matches(Inspect(id))) throw new Fault(Code.Restore);
    }
}
