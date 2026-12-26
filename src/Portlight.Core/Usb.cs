// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Portlight.Core;

public record Function(int Number, int Alternate, int Class, int Subclass, int Protocol,
    bool InterruptIn = false, bool BulkIn = false, bool BulkOut = false, int? Slave = null, bool NcmFunctional = false)
{
    public bool Ncm => Class == 2 && Subclass == 13;
    public bool Multiplexer => Class == 255 && Subclass == 254 && Protocol == 2;
}

public record Configuration(int Index, int Value, Function[] Interfaces)
{
    public static Configuration Parse(int index, ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 9 || bytes[0] < 9 || bytes[1] != 2 || bytes[5] == 0 ||
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]) != bytes.Length)
            throw new InvalidDataException("Incomplete USB configuration.");
        List<Function> list = [];
        for (int i = 0; i < bytes.Length;)
        {
            int size = bytes[i];
            if (size < 2 || size > bytes.Length - i) throw new InvalidDataException("Invalid descriptor length.");
            var d = bytes.Slice(i, size);
            i += size;
            switch (d[1])
            {
                case 4:
                    if (size < 9 || list.AnyDuplicate(d[2], d[3])) throw new InvalidDataException("Invalid interface.");
                    list.Add(new(d[2], d[3], d[5], d[6], d[7]));
                    break;
                case 5:
                    if (size < 7 || list.Count == 0) throw new InvalidDataException("Invalid endpoint.");
                    var f = list[^1];
                    bool input = (d[2] & 128) != 0;
                    int kind = d[3] & 3;
                    list[^1] = f with
                    {
                        InterruptIn = f.InterruptIn || input && kind == 3,
                        BulkIn = f.BulkIn || input && kind == 2,
                        BulkOut = f.BulkOut || !input && kind == 2
                    };
                    break;
                case 0x24 when list.Count > 0 && list[^1].Ncm && size >= 3:
                    if (d[2] == 6 && size >= 5 && d[3] == list[^1].Number)
                        list[^1] = list[^1] with { Slave = d[4] };
                    if (d[2] == 0x1a && size >= 6)
                        list[^1] = list[^1] with { NcmFunctional = true };
                    break;
            }
        }
        if (list.Select(x => x.Number).Distinct().Count() != bytes[4])
            throw new InvalidDataException("Interface count mismatch.");
        return new(index, bytes[5], list.ToArray());
    }

    public bool Paired(Function f) => f.Ncm && Interfaces.Any(x => x.Number == f.Slave && x.Class == 10 && x.BulkIn && x.BulkOut);
}
internal static class DescriptorChecks
{
    public static bool AnyDuplicate(this List<Function> list, byte number, byte alt) =>
        list.Exists(x => x.Number == number && x.Alternate == alt);
}

public record Child(string Instance, string Service, int? Number, Guid? NetworkId, bool Started, uint Problem, bool NcmId);

public record Device(string Instance, string Name, string Hardware, string Driver, string Inf, uint Problem,
    bool Started, bool Filter, bool WinUsb, bool AppleFilter, int? Active, Configuration[] Configs, Child[] Children)
{
    public string Key => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Instance.ToUpperInvariant())));
    public Configuration? Current => Configs.SingleOrDefault(x => x.Value == Active);
    public bool ExposesNcm => Configs.Any(x => x.Interfaces.Any(i => i.Ncm)) || Children.Any(x => x.NcmId);
    public Configuration? InitialMux => Configs.Where(c=>c.Interfaces.Any(f=>f.Multiplexer)
        && c.Interfaces.All(f=>f.Class==6 || f.Multiplexer))
        .OrderBy(c=>c.Interfaces.Length).FirstOrDefault();
    public static bool IsMuxService(string service) =>
        service.Equals("WinUSB", StringComparison.OrdinalIgnoreCase) ||
        service.StartsWith("USBAAPL", StringComparison.OrdinalIgnoreCase);
    public bool CanStage => Started && Problem==0 && Current!=null && InitialMux!=null &&
        (Name.Contains("iPhone",StringComparison.OrdinalIgnoreCase) || Name.Contains("iPad",StringComparison.OrdinalIgnoreCase));
    public bool IsMux(Child child) => child.Started && child.Problem==0 &&
        IsMuxService(child.Service) &&
        Current?.Interfaces.Any(i=>i.Number==child.Number && i.Multiplexer)==true;
    public bool MuxReady => WinUsb && Children.Any(IsMux);
    public bool CanTryMode => Started && Problem == 0 && (Filter || MuxReady) &&
        (Name.Contains("iPhone", StringComparison.OrdinalIgnoreCase) || Name.Contains("iPad", StringComparison.OrdinalIgnoreCase)
         || Configs.Any(c => c.Interfaces.Any(i => i.Multiplexer)));
    public string Assessment(Link[] links)
    {
        if (!Started || Problem != 0) return $"USB parent unavailable · PnP {Problem}. Unlock and reconnect.";
        if (Selection.Target(this, links) != null) return "Operational CDC-NCM link";
        if (Children.Any(c => c.NcmId && c.Problem != 0))
            return "NCM failed to start · check driver and PnP codes";
        if (ExposesNcm) return "NCM detected · no unique working link. Check the driver or wait for link.";
        if (CanTryMode) return "USB control candidate · mode support unverified";
        if (CanStage) return "No active NCM link · USB multiplexing available in another configuration";
        return "No usable NCM link or supported USB control path";
    }
}

public interface IControl : IDisposable
{
    byte[] VendorIn(byte request, ushort index, ushort length, int timeout);
}

public static class AppleMode
{
    public const uint MuxControlIoctl = 0x002200A0;
    public static string MuxPath(string path) =>
        path.EndsWith(@"\MUX1", StringComparison.OrdinalIgnoreCase) ? path : path.TrimEnd('\\') + @"\MUX1";
    public static byte[] MuxControlBuffer(byte request, ushort index, ushort length)
    {
        var buffer = new byte[8 + length];
        buffer[0] = 0xC0;
        buffer[1] = request;
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(4, 2), index);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(6, 2), length);
        return buffer;
    }
    public static byte[] MuxControlReply(byte request, ushort length, ReadOnlySpan<byte> buffer, int transferred)
    {
        if (transferred != 8 + length || buffer.Length < 8 + length)
            throw new Fault(request == 0x45 ? Code.ModeRead : Code.ModeWrite);
        return buffer.Slice(8, length).ToArray();
    }
    public static void Activate(IControl pipe, Action? beforeSwitch=null)
    {
        var mode = pipe.VendorIn(0x45, 0, 4, 1000);
        if (mode is not ([3,3,3,0] or [4,4,3,4]))
            throw new Fault(Code.UnknownMode, mode.Length == 4 ? BinaryPrimitives.ReadInt32BigEndian(mode) : null);
        beforeSwitch?.Invoke();
        if (pipe.VendorIn(0x52, 3, 1, 2000) is not [0]) throw new Fault(Code.Rejected);
    }
}
