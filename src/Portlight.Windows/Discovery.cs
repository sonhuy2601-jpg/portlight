// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Portlight.Core;

namespace Portlight.Windows;

internal static class Cm
{
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, int flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] ids, int length, int flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_List_SizeW(out int length, ref Guid category, string id, int flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_Interface_ListW(ref Guid category, string id, [Out] char[] paths, int length, int flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    internal static extern int CM_Locate_DevNodeW(out uint node, string id, int flags = 0);
    [DllImport("cfgmgr32.dll")]
    internal static extern int CM_Get_Parent(out uint parent, uint node, int flags = 0);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_IDW(uint node, StringBuilder id, int size, int flags);
    [DllImport("cfgmgr32.dll")]
    internal static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint node, int flags = 0);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    internal static extern int CM_Get_DevNode_Registry_PropertyW(uint node, int property, out uint type, byte[] buffer, ref int length, int flags);

    internal static string Id(uint node)
    {
        var s = new StringBuilder(256);
        return CM_Get_Device_IDW(node, s, 256, 0) == 0 ? s.ToString() : "";
    }
    internal static string[] Paths(Guid category, string id)
    {
        if (CM_Get_Device_Interface_List_SizeW(out var size, ref category, id, 0) != 0) return [];
        var buf = new char[size];
        return CM_Get_Device_Interface_ListW(ref category, id, buf, size, 0) == 0
            ? new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries) : [];
    }

    internal static string[] UsbIds()
    {
        const int presentEnumerator = 0x101;
        for (int n = 0; n < 3; n++)
        {
            if (CM_Get_Device_ID_List_SizeW(out int size, "USB", presentEnumerator) != 0) continue;
            var buf = new char[size];
            if (CM_Get_Device_ID_ListW("USB", buf, size, presentEnumerator) == 0)
                return new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
        throw new Fault(Code.Unavailable);
    }
    internal const string EnumPath = @"SYSTEM\CurrentControlSet\Enum\";
    internal const string ClassPath = @"SYSTEM\CurrentControlSet\Control\Class\";
    internal static RegistryKey? DeviceKey(string instance) => Registry.LocalMachine.OpenSubKey(EnumPath + instance);
    internal static string[] Values(RegistryKey? key, string name) => key?.GetValue(name) as string[] ?? [];
    internal static bool Has(string text, string value) => text.Contains(value, StringComparison.OrdinalIgnoreCase);

    internal static IEnumerable<string> WinPaths(string instance)
    {
        using var key = DeviceKey(instance + @"\Device Parameters");
        var guids = Values(key, "DeviceInterfaceGUIDs")
            .Append(key?.GetValue("DeviceInterfaceGUID") as string)
            .Append("{664be590-54bd-4964-8a8c-6cd1314f6dc2}")
            .Append("{f0b32be3-6678-4879-9230-e43845d805ee}")
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var text in guids)
            if (Guid.TryParse(text, out var guid))
                foreach (var path in Paths(guid, instance)) yield return path;
    }
}

public interface IDiscovery { Inventory Read(); }
public sealed partial class Discovery : IDiscovery
{
    [GeneratedRegex(@"^USB\\VID_05AC&PID_[0-9A-F]{4}[^\\]*\\", RegexOptions.IgnoreCase)]
    private static partial Regex Apple();
    [GeneratedRegex(@"&MI_([0-9A-F]{2})(?:&|\\)", RegexOptions.IgnoreCase)]
    private static partial Regex Interface();

    public Inventory Read() => new(Devices(), Network.Read());

    public static Device[] Devices()
    {
        var nodes = new Dictionary<uint,string>();
        foreach (var id in Cm.UsbIds().Where(s => Apple().IsMatch(s)))
            if (Cm.CM_Locate_DevNodeW(out uint node, id) == 0) nodes[node] = id;

        List<Device> devices = [];
        foreach (var (node, id) in nodes.Where(p => !Interface().IsMatch(p.Value)))
        {
            using var key = Cm.DeviceKey(id);
            if (key == null || Cm.CM_Get_DevNode_Status(out uint flags, out uint problem, node) != 0) continue;
            string driver = (string?)key.GetValue("Driver") ?? "";
            using var sw = driver.Length > 0 ? Registry.LocalMachine.OpenSubKey(Cm.ClassPath + driver) : null;
            string name = Label(key);
            var children = new List<Child>();
            foreach (var (child, instance) in nodes)
            {
                if (child == node || !DescendsFrom(child,node)) continue;
                using var ck = Cm.DeviceKey(instance);
                if (ck == null || Cm.CM_Get_DevNode_Status(out uint status, out uint code, child) != 0) continue;
                var match = Interface().Match(instance);
                string service = (string?)ck.GetValue("Service") ?? "";
                string? childDriver = ck.GetValue("Driver") as string;
                using var ckDriver = childDriver == null ? null : Registry.LocalMachine.OpenSubKey(Cm.ClassPath + childDriver);
                Guid? networkId = Guid.TryParse(ckDriver?.GetValue("NetCfgInstanceId") as string, out var g) ? g : null;
                var compatible = Cm.Values(ck,"CompatibleIDs");
                bool ncm = Cm.Has(instance, "&CDC_0D&") || service.Equals("UsbNcm",StringComparison.OrdinalIgnoreCase)
                    || compatible.Any(x => Cm.Has(x,@"USB\Class_02&SubClass_0D"));
                children.Add(new(instance, service, match.Success ? Convert.ToInt32(match.Groups[1].Value,16) : null,
                    networkId, (status & 8) != 0, code, ncm));
                var label = Label(ck);
                if (Cm.Has(label,"iPhone") || Cm.Has(label,"iPad")) name = label;
            }
            var (active, configs, product) = Hub.Describe(node,id);
            if (product != null && (Cm.Has(product,"iPhone") || Cm.Has(product,"iPad"))) name = product;
            bool filter = Cm.Values(key,"UpperFilters").Contains("libusb0",StringComparer.OrdinalIgnoreCase);
            bool winUsb = children.Any(c => c.Started && Device.IsMuxService(c.Service)
                && Cm.WinPaths(c.Instance).Any());
            bool apple = Cm.Values(key,"LowerFilters").Contains("AppleLowerFilter",StringComparer.OrdinalIgnoreCase);
            var device = new Device(id, name, id.Split('\\')[1], driver, (string?)sw?.GetValue("InfPath") ?? "Unknown",
                problem,(flags & 8) != 0, filter,winUsb,apple,active,configs,children.ToArray());
            if (children.Count > 0 || Cm.Has(name,"iPhone") || Cm.Has(name,"iPad") || Cm.Has(name,"Mobile Device")
                || device.ExposesNcm || configs.Any(c => c.Interfaces.Any(f => f.Multiplexer)))
                devices.Add(device);
        }
        return devices.ToArray();
    }

    static string Label(RegistryKey key) =>
        ((string?)key.GetValue("FriendlyName") ?? (string?)key.GetValue("DeviceDesc") ?? "Apple USB device").Split(';')[^1];

    static bool DescendsFrom(uint child, uint parent)
    {
        for (int i=0; i<12 && Cm.CM_Get_Parent(out var next,child) == 0; i++)
        {
            if (next == parent) return true;
            child = next;
        }
        return false;
    }
}
internal static class UsbIo
{
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    internal static extern SafeFileHandle CreateFileW(string path, uint access, int share, nint security, int mode, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError=true)]
    internal static extern bool DeviceIoControl(SafeFileHandle fd, uint code, byte[] input, int size,
        [In,Out] byte[] output, int capacity, out int read, nint overlapped);
}
internal static class Hub
{
    // USB_NODE_CONNECTION_INFORMATION_EX and USB_DESCRIPTOR_REQUEST are byte-packed.
    internal static (int?,Configuration[],string?) Describe(uint node, string id)
    {
        int length = 4;
        var port = new byte[length];
        if (Cm.CM_Get_Parent(out var parent,node) != 0 ||
            Cm.CM_Get_DevNode_Registry_PropertyW(node, 0x1D, out _, port, ref length,0) != 0) return defaultInfo;
        var path = Cm.Paths(new("f18a0e88-c30c-11d0-8815-00a0c906bed8"), Cm.Id(parent)).FirstOrDefault();
        if (path == null) return defaultInfo;
        using var handle = UsbIo.CreateFileW(path, 0x40000000, 3, 0, 3, 0, 0);
        if (handle.IsInvalid) return defaultInfo;
        byte[] Request(uint code, int size, byte type=0, byte index=0, ushort lang=0)
        {
            var buffer = new byte[size + 12];
            port.CopyTo(buffer,0);
            if (type != 0)
            {
                buffer[4]=128; buffer[5]=6; buffer[6]=index; buffer[7]=type;
                BitConverter.GetBytes(lang).CopyTo(buffer,8);
                BitConverter.GetBytes((ushort)size).CopyTo(buffer,10);
            }
            if (!UsbIo.DeviceIoControl(handle,code,buffer,buffer.Length,buffer,buffer.Length,out int read,0)
                || read < 12 || read > buffer.Length) return [];
            return buffer[(type==0 ? 0 : 12)..read];
        }
        var info = Request(0x220448, 4096);
        if (info.Length < 23 || BitConverter.ToUInt16(info,12) != 0x05ac ||
            !Cm.Has(id,$"PID_{BitConverter.ToUInt16(info,14):X4}")) return defaultInfo;
        const uint desc = 0x220410;
        string? product = null;
        if (info[19] != 0)
        {
            var langs = Request(desc,255,3);
            if (langs.Length >= 4)
            {
                var text = Request(desc,255,3,info[19],BitConverter.ToUInt16(langs,2));
                if (text.Length >= 4 && text[1] == 3 && text[0] == text.Length)
                    product = Encoding.Unicode.GetString(text,2,text.Length-2);
            }
        }
        List<Configuration> configs = [];
        for (byte i=0; i<Math.Min(32,(int)info[21]); i++)
        {
            var head = Request(desc,9,2,i);
            if (head.Length != 9) continue;
            var data = Request(desc,BitConverter.ToUInt16(head,2),2,i);
            try
            {
                var c = Configuration.Parse(i,data);
                if (configs.Any(x=>x.Value == c.Value)) return defaultInfo;
                configs.Add(c);
            }
            catch (InvalidDataException) { /* report partial data only */ }
        }
        return (info[22],configs.ToArray(),product);
    }
    static readonly (int?, Configuration[], string?) defaultInfo = (null,[],null);
}
