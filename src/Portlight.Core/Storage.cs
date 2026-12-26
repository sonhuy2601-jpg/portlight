// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Text.Json;

namespace Portlight.Core;

public sealed record Profile(string Name, string? Device, Guid? Source, bool Auto, int Retries, bool Probes, string Policy);
public sealed record Preferences(string Theme="Light", bool Tray=true, bool Notifications=true, Profile[]? Profiles=null)
{
    public Profile? ForDevice(string? key,Inventory inventory) => key==null?null:Profiles?.FirstOrDefault(p=>
        p.Device==key && (p.Source==null && !p.Auto || inventory.Find(p.Source)?.Routed==true));
}
public record Session(DateTimeOffset Start,string Device,string Source,long Rx=0,long Tx=0,DateTimeOffset? End=null,Code? Reason=null,Step? LastStep=null,int? NativeError=null)
{
    public string Outcome => Describe(Reason??Code.Unknown,LastStep,NativeError);
    public static string Describe(Code code, Step? step,int? native) =>
        code is Code.Cancelled or Code.Ok ? Fault.Describe(code) :
        $"{step?.ToString()??"Session"} / {code}"+
        (native.HasValue ? (code==Code.UnknownMode ? $" ({Doctor.FormatMode(native.Value)} / 0x{native:X8})" : $" (0x{native:X8})") : "")+
        " · "+Fault.Describe(code);
    public TimeSpan Duration => (End ?? DateTimeOffset.UtcNow)-Start;
}

public sealed class Storage(string root)
{
    static readonly JsonSerializerOptions Pretty = new(){WriteIndented=true};
    public static void Atomic(string file,object value)
    {
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try
        {
            using (var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,value,Pretty);
                stream.Flush(true);
            }
            File.Move(temp,file,true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public bool Damaged {get;private set;}
    public T Read<T>(string file,T fallback)
    {
        string path=Path.Combine(root,file);
        if (!File.Exists(path)) return fallback;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? fallback; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            Damaged=true;
            try { File.Move(path,path+"."+DateTime.UtcNow.Ticks+".bad"); }
            catch(Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return fallback;
        }
    }
    public bool Save(string file,object value)
    {
        try { Atomic(Path.Combine(root,file),value); return true; }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException) { Damaged=true; return false; }
    }
    public void ClearCurrent()
    {
        try { File.Delete(Path.Combine(root,"current.json")); }
        catch (Exception e) when(e is IOException or UnauthorizedAccessException) { Damaged=true; }
    }
    public void Log(string area, Phase phase, Code code = Code.Ok)
    {
        try
        {
            Directory.CreateDirectory(root);
            string log=Path.Combine(root,"events.jsonl");
            if (File.Exists(log) && new FileInfo(log).Length>512000) File.Move(log,log+".1",true);
            File.AppendAllText(log,JsonSerializer.Serialize(new {at=DateTimeOffset.UtcNow,area,
                level=code is Code.Ok or Code.Cancelled?"Information":"Warning",phase=phase.ToString(),code=code.ToString()})+Environment.NewLine);
        }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException) { Damaged=true; }
    }
    public static object Report(Inventory i, IReadOnlyDictionary<Guid,Probe> results, Phase state,Code reason,bool pending, Session? last=null) => new
    {
        schema=2, previous=last==null?null:new {step=last.LastStep?.ToString(), code=last.Reason?.ToString(), last.NativeError},
        os=Environment.OSVersion.Version.ToString(), arch=System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
        state=state.ToString(), error=reason.ToString(), recoveryPending=pending,
        usb=i.Devices.Select(d=>new {
            d.Started,d.Problem,d.Active,d.Filter,d.AppleFilter,d.WinUsb,d.Configs,hasNcm=d.ExposesNcm,
            interfaces=d.Children.Select(c=>new { c.Number,c.Started,c.Problem,c.NcmId,mapped=c.NetworkId!=null }),
            target=Selection.Target(d,i.Links)!=null
        }),
        networks=i.Links.Select(l=>new {l.Kind,l.Up,l.Routed,l.Dhcp,ipv4=l.V4.Length,ipv6=l.V6.Length,
            gateway=l.Gateways.Length,dns=l.Dns.Length,device=i.IsDevice(l.Id),
            test=results.TryGetValue(l.Id,out var p)?new {p.Dns,p.Https,p.Gateway,p.Fresh}:null})
    };
}

public record Sample(double Receive,double Send);
public sealed class Meter
{
    public long Rx {get; private set;}
    public long Tx {get; private set;}
    public Queue<Sample> Graph {get;} = new();
    (long Rx,long Tx,double Time)? last;
    public void Add(Link link, double seconds)
    {
        if (last is {} l && seconds>l.Time)
        {
            long rx=Math.Max(0,link.Rx-l.Rx),tx=Math.Max(0,link.Tx-l.Tx);
            Rx+=rx; Tx+=tx;
            Graph.Enqueue(new(rx/(seconds-l.Time),tx/(seconds-l.Time)));
            while(Graph.Count>60) Graph.Dequeue();
        }
        last=(link.Rx,link.Tx,seconds);
    }
    public void Pause()=> last=null;
}
public static class Retry
{
    public static TimeSpan? Delay(Code code,int attempt,int limit) =>
        attempt>=0 && attempt<Math.Clamp(limit,0,4) && code is Code.Unavailable or Code.NoSource or Code.NoPeer
        ? TimeSpan.FromSeconds(3*(1<<attempt)) : null;
}
