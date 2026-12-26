// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Buffers.Binary;
using Portlight.Core;

namespace Portlight.Windows;

public record Route(int Index, Address Subnet, int Metric);
public static class Network
{
    [DllImport("iphlpapi.dll")]
    static extern uint GetIpForwardTable(nint table, ref int size, bool sorted);
    [DllImport("iphlpapi.dll")]
    static extern uint GetIpNetTable2(ushort family, out nint table);
    [DllImport("iphlpapi.dll")]
    static extern void FreeMibTable(nint table);

    public static Route[] Routes()
    {
        int size = 0;
        if (GetIpForwardTable(0,ref size,false) != 122 || size < 4) throw new Fault(Code.NoSource);
        var p = Marshal.AllocHGlobal(size);
        try
        {
            if (GetIpForwardTable(p,ref size,false) != 0) throw new Fault(Code.NoSource);
            List<Route> result = [];
            for (int i=0; i<Marshal.ReadInt32(p);i++)
            {
                var row = p + 4 + 56*i; // MIB_IPFORWARDROW
                if (Marshal.ReadInt32(row,20) == 2) continue;
                var dst = new IPAddress((uint)Marshal.ReadInt32(row)).ToString();
                int prefix = System.Numerics.BitOperations.PopCount((uint)Marshal.ReadInt32(row,4));
                result.Add(new(Marshal.ReadInt32(row,16),new(dst,prefix),Marshal.ReadInt32(row,36)));
            }
            return result.ToArray();
        }
        finally { Marshal.FreeHGlobal(p); }
    }

    public static bool IsActiveNeighborState(int state) => state is 2 or 3 or 4 or 5;

    public static string? Peer(Link link)
    {
        if (link.Ip == null || GetIpNetTable2(2,out nint p) != 0) return null;
        try
        {
            string? fallback = null;
            for (int i=0;i<Marshal.ReadInt32(p);i++)
            {
                nint row = p + 8 + 88*i; // MIB_IPNET_ROW2, AF_INET, x64 and ARM64
                int state = Marshal.ReadInt32(row,76);
                if (Marshal.ReadInt32(row,28)!=link.Index || !IsActiveNeighborState(state) || Marshal.ReadInt32(row,72)!=6) continue;
                string ip = new IPAddress((uint)Marshal.ReadInt32(row,4)).ToString();
                if (ip == link.Ip.Ip || !link.Ip.Overlaps(new(ip,32))) continue;
                if (state == 5) return ip;
                fallback ??= ip;
            }
            return fallback;
        }
        finally { FreeMibTable(p); }
    }

    public static Link[] Read()
    {
        var routes = Routes();
        List<Link> result = [];
        foreach (var net in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (net.NetworkInterfaceType == NetworkInterfaceType.Loopback || !Guid.TryParse(net.Id,out Guid id)) continue;
            try
            {
                var properties = net.GetIPProperties();
                var ipv4 = net.Supports(NetworkInterfaceComponent.IPv4) ? properties.GetIPv4Properties() : null;
                int idx = ipv4?.Index ?? 0;
                var ips = properties.UnicastAddresses.Where(x=>x.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Preferred).ToList();
                var stats = net.GetIPStatistics();
                var metric = routes.Where(r => r.Index == idx && r.Subnet.Prefix == 0)
                    .Select(r => r.Metric).DefaultIfEmpty(int.MaxValue).Min();
                var kind = net.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : net.NetworkInterfaceType.ToString();
                result.Add(new(id,idx,net.Name,net.Description,kind,net.OperationalStatus==OperationalStatus.Up,
                    ips.Where(x=>x.Address.AddressFamily==AddressFamily.InterNetwork).Select(x=>new Address(x.Address.ToString(),x.PrefixLength)).ToArray(),
                    ips.Where(x=>x.Address.AddressFamily==AddressFamily.InterNetworkV6).Select(x=>x.Address.ToString()).ToArray(),
                    properties.GatewayAddresses.Select(x=>x.Address.ToString()).ToArray(),properties.DnsAddresses.Select(x=>x.ToString()).ToArray(),
                    metric,ipv4?.IsDhcpEnabled == true,stats.BytesReceived,stats.BytesSent,
                    stats.UnicastPacketsReceived+stats.NonUnicastPacketsReceived,stats.UnicastPacketsSent+stats.NonUnicastPacketsSent));
            }
            catch (NetworkInformationException) { /* adapter disappeared during this snapshot */ }
        }
        return result.ToArray();
    }

    static Socket Bound(Link link, SocketType type)
    {
        var socket = new Socket(AddressFamily.InterNetwork,type,type==SocketType.Stream ? ProtocolType.Tcp : ProtocolType.Udp);
        try
        {
            socket.SetSocketOption(SocketOptionLevel.IP,(SocketOptionName)31,IPAddress.HostToNetworkOrder(link.Index));
            socket.Bind(new IPEndPoint(IPAddress.Parse(link.Ip!.Ip),0));
            return socket;
        }
        catch { socket.Dispose(); throw; }
    }

    const string Host = "www.microsoft.com";
    static async Task<IPAddress> Resolve(Link link,IPAddress dns,CancellationToken ct)
    {
        using var sock = Bound(link,SocketType.Dgram);
        await sock.ConnectAsync(new IPEndPoint(dns,53),ct);
        byte[] id = RandomNumberGenerator.GetBytes(2);
        byte[] query = [..id,1,0,0,1,0,0,0,0,0,0,3,119,119,119,9,..Encoding.ASCII.GetBytes("microsoft"),3,99,111,109,0,0,1,0,1];
        await sock.SendAsync(query,SocketFlags.None,ct);
        var buffer = new byte[4096];
        int n = await sock.ReceiveAsync(buffer,SocketFlags.None,ct);
        return ParseAnswer(buffer.AsSpan(0,n),query);
    }
    public static IPAddress ParseAnswer(ReadOnlySpan<byte> data,ReadOnlySpan<byte> query)
    {
        if (query.Length < 17 || data.Length < query.Length || !data[..2].SequenceEqual(query[..2])
            || (data[2]&0x82)!=128 || (data[3]&15)!=0 || !data[4..6].SequenceEqual(query[4..6])
            || !data[12..query.Length].SequenceEqual(query[12..])) throw new InvalidDataException();
        int pos = query.Length;
        for (int a=BinaryPrimitives.ReadUInt16BigEndian(data[6..]); a>0 && pos<data.Length; a--)
        {
            while (pos<data.Length)
            {
                int len = data[pos++];
                if (len == 0) break;
                if ((len&192)==192) { pos++; break; }
                if (len > 63) throw new InvalidDataException();
                pos += len;
            }
            if (pos+10>data.Length) break;
            int size = BinaryPrimitives.ReadUInt16BigEndian(data[(pos+8)..]);
            if (pos+10+size>data.Length) break;
            if (size == 4 && BinaryPrimitives.ReadUInt32BigEndian(data[pos..]) == 0x00010001)
                return new IPAddress(data.Slice(pos+10,4));
            pos+=10+size;
        }
        throw new InvalidDataException("No IPv4 answer.");
    }
    public static async Task<Probe> Check(Link link, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(7));
        bool dns=false,web=false,ping=false;
        try
        {
            var gateway = link.Gateways.FirstOrDefault(s=>!s.Contains(':'));
            if (gateway != null && link.V4.Any(a=>a.Overlaps(new(gateway,32))))
            {
                using var p = new Ping();
                try { ping = (await p.SendPingAsync(IPAddress.Parse(gateway),800)).Status==IPStatus.Success; }
                catch(PingException) { }
            }
            IPAddress? remote = null;
            foreach (var resolver in link.Dns.Where(s=>!s.Contains(':')).Take(2))
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
                timeout.CancelAfter(1750);
                try { remote = await Resolve(link,IPAddress.Parse(resolver),timeout.Token); break; }
                catch(Exception e) when (e is SocketException or IOException or InvalidDataException or OperationCanceledException) { }
            }
            if (remote != null)
            {
                dns=true;
                using var handler = new SocketsHttpHandler
                {
                    AllowAutoRedirect=false, UseProxy=false, UseCookies=false,
                    ConnectCallback = async (_,ct) =>
                    {
                        var s = Bound(link,SocketType.Stream);
                        try { await s.ConnectAsync(new IPEndPoint(remote,443),ct); return new NetworkStream(s,true); }
                        catch { s.Dispose(); throw; }
                    }
                };
                using var client = new HttpClient(handler);
                using var response = await client.SendAsync(new(HttpMethod.Head,"https://"+Host+"/"),limit.Token);
                web = (int)response.StatusCode is >=200 and <400;
            }
        }
        catch(Exception e) when (e is SocketException or OperationCanceledException or HttpRequestException or IOException) { }
        token.ThrowIfCancellationRequested();
        return new(dns,web,ping,DateTimeOffset.UtcNow);
    }
}

