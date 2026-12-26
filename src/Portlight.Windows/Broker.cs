// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Portlight.Core;

namespace Portlight.Windows;

public record Notice(Phase Phase, Guid? Adapter = null, bool Replug = false, Step? At = null,
    int? NativeError = null, Guid? Shared = null, int? Role = null)
{
    public static Notice? Parse(string line)
    {
        string[] s=line.Split(' ');
        if (s is ["Role",var id,"0" or "1"] && Guid.TryParseExact(id,"N",out var shared))
            return new(Phase.Initializing,Shared:shared,Role:s[2]=="0"?0:1);
        if(s is ["Step",var name] && Enum.TryParse<Step>(name,out var step) && Enum.IsDefined(step))
            return new(Phase.Initializing,At:step);
        if(s is ["Native",var number] && int.TryParse(number,out int error))
            return new(Phase.Initializing,NativeError:error);
        if(s[0]=="Replug") return new(Phase.Initializing,Replug:true,At:s.ElementAtOrDefault(1) switch {
            "Unplug"=>Step.Unplug, "CheckUsb"=>Step.CheckUsb, _=>Step.Replug });
        return Enum.TryParse<Phase>(s[0],out var state) && state is Phase.Initializing or Phase.Connecting or Phase.Sharing
            ? new(state,Guid.TryParse(s.ElementAtOrDefault(1),out var guid)?guid:null) : null;
    }
}

public sealed class Broker
{
    const string LockName = @"Global\Portlight.68ADEB66.Lease";
    public const string CloseName = @"Global\Portlight.68ADEB66.Close";
    readonly WindowsSharing sharing = new();
    readonly MachineLedger ledger = new();
    readonly Transaction tx;
    readonly Discovery hardware = new();
    readonly string device;
    readonly Guid source;
    readonly StreamWriter output;
    readonly bool switchAllowed;
    readonly bool stage;

    Broker(StreamWriter writer, string key, Guid uplink, string policy)
    {
        output=writer; device=key; source=uplink;
        switchAllowed = policy is "switch" or "stage";
        stage = policy=="stage";
        tx=new(sharing,ledger,new DeviceSettings());
    }

    void Send(string phase,Guid? id=null)
    {
        try { output.WriteLine(phase+" "+id); }
        catch(IOException) { throw new Fault(Code.WorkerLost); }
    }
    void Mark(Step step) => output.WriteLine("Step "+step);
    static void SendRoles(StreamWriter writer,IReadOnlyDictionary<Guid,int> roles)
    {
        foreach (var role in roles) writer.WriteLine($"Role {role.Key:N} {role.Value}");
    }
    Device? Match(Inventory i) => i.Devices.SingleOrDefault(x=>x.Key==device);
    void Validate(Inventory i)
    {
        if (i.Find(source)?.Routed!=true || i.IsDevice(source)) throw new Fault(Code.NoSource);
    }

    void Activate(Device d,int? index)
    {
        Mark(Step.OpenControl);
        using var control = Control.Open(d);
        Mark(Step.GetMode);
        AppleMode.Activate(control,()=>{
            if(index.HasValue) { Mark(Step.UsbSettings); tx.Arm(index.Value); }
            Mark(Step.SetMode);
        });
        Mark(Step.FindNcm);
    }

    (Device Phone, Link? Ready) Reconnect(Device previous,int muxIndex,bool staged)
    {
        Mark(Step.UsbSettings);
        if (staged) tx.Arm(muxIndex);
        else tx.Stage(muxIndex);
        var result=Replug(previous);
        Send("Initializing");
        Mark(Step.UsbSettings);
        if (result.Ready!=null) tx.ResetUsb();
        else tx.Disarm();
        return result;
    }

    static int? UniqueNcmIndex(Device d)
    {
        var configs = d.Configs.Where(c=>c.Interfaces.Any(f=>f.InterruptIn && c.Paired(f))).ToArray();
        return configs.Length == 1 ? configs[0].Index : null;
    }

    // Learn the extended layout before arming an NCM index. No automatic device restarts.
    (Device,Link) Prepare(Device initial)
    {
        var link = Selection.Target(initial,hardware.Read().Links);
        if (link != null) return (initial,link);
        if (!switchAllowed || (!stage && initial.ExposesNcm)) throw new Fault(Code.WrongTarget);
        if (stage && !initial.CanStage) throw new Fault(Code.Control);
        var muxIndex=initial.InitialMux?.Index;
        int? prelearned = stage && initial.ExposesNcm ? UniqueNcmIndex(initial) : null;
        bool staged=false;
        if (stage)
        {
            // Separate elevated confirmation. No profile or IPC parameter can bypass this.
            if (MessageBoxW(0,"Experimental USB initialization for "+initial.Hardware+" ("+initial.Key[..8]+").\n\n"+
                "If needed, this temporarily removes AppleLowerFilter from this device’s filter list, enables CDC grouping and changes its configuration index. "+
                "Sync, photo import and backups can be interrupted. Close Apple software first. You may need to unplug and reconnect twice. "+
                "Portlight will restore the recorded registry values. Replug after stopping to reload drivers. Driver changes carry a risk of system instability.\n\nContinue?",
                "Portlight · USB driver configuration",0x134)!=6) throw new Fault(Code.Cancelled);
            Send("Initializing");
            if (!UsbReconnect.CanUseCurrentMux(initial))
            {
                var result=Reconnect(initial,muxIndex!.Value,false);
                if (result.Ready!=null) return (result.Phone,result.Ready);
                initial=result.Phone;
                staged=true;
            }
        }
        if (!initial.CanTryMode) throw new Fault(Code.Control);
        Send("Initializing");
        int? initialArm = staged ? prelearned : null;
        Activate(initial,initialArm);
        bool armed=initialArm.HasValue;
        Code failure=Code.NcmTimeout;
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed.TotalSeconds < 40)
        {
            Thread.Sleep(900);
            Send("Initializing");
            var now = hardware.Read();
            var d = Match(now);
            if (d == null) { failure=Code.Unavailable; continue; }
            if (!UsbReconnect.SameDriver(initial,d)) { failure=Code.BindingChanged; continue; }
            link = Selection.Target(d,now.Links);
            if (link != null) { tx.ResetUsb(); return (d,link); }
            failure=UsbReconnect.MissingLink(d);
            if (!stage || armed || (failure!=Code.InactiveNcm && (staged || failure!=Code.NcmDriver)) || timer.Elapsed.TotalSeconds<6) continue;
            var configs = d.Configs.Where(c=>c.Interfaces.Any(f=>f.InterruptIn && c.Paired(f))).ToArray();
            if (configs.Length!=1 || (failure==Code.InactiveNcm && configs[0].Value==d.Active)) continue;
            using var key = Cm.DeviceKey(d.Instance);
            if (!string.Equals((string?)key?.GetValue("Service"),"usbccgp",StringComparison.OrdinalIgnoreCase)) continue;
            if (staged)
            {
                using var sw = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Cm.ClassPath+d.Driver);
                if (d.AppleFilter || sw?.GetValue("EnumeratorClass") is not byte[] { Length:3 } cdc || !cdc.SequenceEqual(new byte[]{2,0,0})) continue;
            }
            var fresh = Reconnect(d,muxIndex!.Value,staged);
            if (fresh.Ready!=null) return (fresh.Phone,fresh.Ready);
            Activate(fresh.Phone,configs[0].Index);
            armed=true;
            timer.Restart();
        }
        throw new Fault(failure);
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int MessageBoxW(nint owner,string text,string title,uint flags);

    (Device Phone, Link? Ready) Replug(Device previous)
    {
        var watch=new UsbReconnect(previous);
        var clock=Stopwatch.StartNew();
        while(clock.Elapsed.TotalSeconds<60)
        {
            Send("Replug "+watch.Phase);
            Thread.Sleep(watch.Phase==Step.Unplug ? 180 : 400);
            if (watch.Phase==Step.Unplug)
            {
                bool present=Cm.UsbIds().Contains(previous.Instance,StringComparer.OrdinalIgnoreCase);
                watch.ObservePresence(present);
            }
            else if (watch.Inspect(hardware.Read()) is {} ready) return ready;
        }
        throw new Fault(watch.Failure);
    }

    void Session()
    {
        Send("Initializing");
        Mark(Step.Inventory);
        var inventory=hardware.Read();
        Validate(inventory);
        var d=Match(inventory) ?? throw new Fault(Code.Unavailable);
        Mark(Step.SharingCheck);
        tx.Begin(DeviceSettings.Snapshot(d),source);
        Mark(Step.VerifyTarget);
        var (_,link)=Prepare(d);
        Mark(Step.VerifyTarget);
        Send("Connecting",link.Id);
        var now=hardware.Read();
        Validate(now);
        if (Match(now) is not Device current || Selection.Target(current,now.Links)?.Id!=link.Id || link.Id==source)
            throw new Fault(Code.WrongTarget);
        if (link.Ip!=null || link.Gateways.Any(x=>!x.Contains(':')))
            throw new Fault(Code.StaticIp);
        Mark(Step.SharingSetup);
        tx.Enable(link.Id);
        Mark(Step.Monitor);
        var scope=ledger.Read()!.Scope;
        var watch=Stopwatch.StartNew();
        int count=0;
        while(true)
        {
            var network=Network.Read();
            var target=network.SingleOrDefault(l=>l.Id==link.Id);
            if (target?.Up!=true) throw new Fault(Code.Unavailable);
            if (!network.Any(l=>l.Id==source && l.Routed)) throw new Fault(Code.NoSource);
            if (count++%5==0)
            {
                tx.Verify(source,link.Id);
                var attached=Discovery.Devices().SingleOrDefault(x=>x.Key==device);
                if (attached==null || Selection.Target(attached,network)?.Id!=link.Id) throw new Fault(Code.Unavailable);
            }
            if (target.Ip!=null && target.Ip!=scope) throw new Fault(Code.Conflict);
            if (target.Ip!=null && count%10==1) sharing.Scope(link.Id);
            if (target.Ip==null && watch.Elapsed.TotalSeconds>30) throw new Fault(Code.Verify);
            Send(target.Ip==null?"Connecting":"Sharing",link.Id);
            Thread.Sleep(1000);
        }
    }

    static void SafeRestore(Transaction tx, WindowsSharing sharing, Discovery hardware)
    {
        try { tx.Restore(); }
        catch (Fault f) when (f.Code == Code.Restore)
        {
            var inv = hardware.Read();
            if (tx.CanClearOrphanJournal(id => inv.Find(id) != null))
                tx.ClearOrphanJournal(id => inv.Find(id) != null, WindowsSharing.ResetAdapterToBaseline);
            else
                throw;
        }
    }

    public static int Run(string[] args)
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return (int)Code.Denied;
            if (args is ["--uninstall"])
            {
                if (EventWaitHandle.TryOpenExisting(CloseName,out var stop))
                    using(stop) stop.Set();
            }
            using var mutex = new Mutex(false,LockName);
            try { if (!mutex.WaitOne(args is ["--uninstall"] ? 40000 : 0)) return (int)Code.Busy; }
            catch(AbandonedMutexException) { }
            try
            {
                if (args is ["--restore"] or ["--uninstall"])
                {
                    var s = new WindowsSharing();
                    var tx = new Transaction(s,new MachineLedger(),new DeviceSettings());
                    SafeRestore(tx,s,new Discovery());
                    return 0;
                }
                if (args is not (["--inspect-sharing",_] or ["--diagnose",_] or ["--fix",_,_] or ["--lease",_,_,_,_]) ||
                    !Guid.TryParseExact(args[1],"N",out _)) return (int)Code.Denied;
                var token=args[1];
                using var pipe = new NamedPipeClientStream(".","Portlight."+token,PipeDirection.Out,PipeOptions.None,TokenImpersonationLevel.Anonymous);
                pipe.Connect(5000);
                using var writer = new StreamWriter(pipe){AutoFlush=true};
                if(args[0]=="--inspect-sharing")
                {
                    var roles=new WindowsSharing().Roles();
                    SendRoles(writer,roles);
                    writer.WriteLine("Inspected");
                    return (int)(roles.Count==0 ? Code.Ok : Code.SharingBusy);
                }
                if(args[0]=="--diagnose")
                {
                    var diagSharing=new WindowsSharing();
                    var diagLedger=new MachineLedger();
                    var diagInv=new Discovery().Read();
                    var diagRoles=diagSharing.Roles();
                    var diagJournal=diagLedger.Read();
                    var issues=Doctor.Diagnose(diagInv,diagRoles,diagJournal,diagSharing.TryInspect,WindowsSharing.ScopeIp);
                    SendRoles(writer,diagRoles);
                    foreach(var issue in issues) writer.WriteLine(issue.Wire);
                    writer.WriteLine("Diagnosed");
                    return (int)Code.Ok;
                }
                if(args[0]=="--fix")
                {
                    var issueKey=args[2];
                    if(!Doctor.IsAllowedFixKey(issueKey)) return (int)Code.Denied;
                    var fixSharing=new WindowsSharing();
                    var fixLedger=new MachineLedger();
                    var fixInv=new Discovery().Read();
                    var fixRoles=fixSharing.Roles();
                    var fixJournal=fixLedger.Read();
                    var currentIssues=Doctor.Diagnose(fixInv,fixRoles,fixJournal,fixSharing.TryInspect,WindowsSharing.ScopeIp);
                    var match=currentIssues.FirstOrDefault(i=>i.Fixable && i.Key==issueKey) ?? throw new Fault(Code.WrongTarget);
                    switch(match.Kind)
                    {
                        case IssueKind.OrphanJournal:
                            new Transaction(fixSharing,fixLedger,new DeviceSettings())
                                .ClearOrphanJournal(id=>fixInv.Find(id)!=null,WindowsSharing.ResetAdapterToBaseline);
                            break;
                        case IssueKind.OrphanIcs when match.Adapter is Guid icsId:
                            fixSharing.Set(icsId,null);
                            break;
                        case IssueKind.StaleIp when match.Adapter is Guid ipId:
                            WindowsSharing.ResetAppleNcmStaleIp(ipId,fixInv.Devices);
                            break;
                        default:
                            return (int)Code.Denied;
                    }
                    writer.WriteLine("Fixed");
                    return (int)Code.Ok;
                }
                if(!Guid.TryParse(args[3],out var guid) || args[2].Length!=64 || !args[2].All(char.IsAsciiHexDigit)
                    || args[4] is not ("existing" or "stage" or "switch")) return (int)Code.Denied;
                var broker = new Broker(writer,args[2],guid,args[4]);
                if (broker.ledger.Read()!=null) return (int)Code.Restore;
                try { broker.Session(); }
                catch (Fault f)
                {
                    if (f.Code==Code.SharingBusy && broker.tx.Conflict!=null) SendRoles(writer,broker.tx.Conflict);
                    if (f.NativeError.HasValue) writer.WriteLine("Native "+f.NativeError.Value);
                    throw;
                }
                catch (COMException e)
                {
                    writer.WriteLine("Native "+e.HResult);
                    throw;
                }
                catch (IOException) { return (int)Code.JournalIo; }
                finally
                {
                    try { SafeRestore(broker.tx,broker.sharing,broker.hardware); }
                    catch { throw new Fault(Code.Restore); }
                }
                return 0;
            }
            finally { mutex.ReleaseMutex(); }
        }
        catch(Fault f) { return (int)f.Code; }
        catch(UnauthorizedAccessException) { return (int)Code.Denied; }
        catch(COMException) { return (int)Code.IcsUnavailable; }
        catch { return (int)Code.Unknown; }
    }
}

public interface ILease
{
    Task<Code> Share(string device,Guid source,string policy,Action<Notice> update,CancellationToken cancel);
}
public sealed class Elevation : ILease
{
    static Process Launch(params string[] arguments)
    {
        var info=new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute=true,Verb="runas",WorkingDirectory=AppContext.BaseDirectory };
        foreach(var argument in arguments) info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new Fault(Code.Denied);
    }
    public static async Task<Code> Restore()
    {
        try
        {
            using var process=await Task.Run(()=>Launch("--restore"));
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
            return (Code)process.ExitCode;
        }
        catch(System.ComponentModel.Win32Exception) { return Code.Denied; }
        catch { return Code.Restore; }
    }
    public Task<Code> Share(string device,Guid source,string policy,Action<Notice> update,CancellationToken cancel) =>
        Exchange(["--lease",device,source.ToString("D"),policy],update,null,cancel);
    public static Task<Code> InspectSharing(Action<Notice> update,CancellationToken cancel) =>
        Exchange(["--inspect-sharing"],update,null,cancel);
    public static Task<Code> Diagnose(Action<Notice> update,Action<Issue> onIssue,CancellationToken cancel) =>
        Exchange(["--diagnose"],update,onIssue,cancel);
    public static Task<Code> Fix(string issueKey,CancellationToken cancel) =>
        Doctor.IsAllowedFixKey(issueKey)
            ? Exchange(["--fix",issueKey],_=>{},null,cancel)
            : Task.FromResult(Code.Denied);
    static async Task<Code> Exchange(string[] command,Action<Notice> update,Action<Issue>? onIssue,CancellationToken cancel)
    {
        bool expectMarker = command[0] is "--inspect-sharing" or "--diagnose" or "--fix";
        string token=Guid.NewGuid().ToString("N");
        using var server=new NamedPipeServerStream("Portlight."+token,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
        var connect=server.WaitForConnectionAsync(cancel);
        var launchArgs=command[0] switch
        {
            "--lease"=>new[]{"--lease",token,command[1],command[2],command[3]},
            "--fix"=>new[]{"--fix",token,command[1]},
            _=>new[]{command[0],token}
        };
        Process process;
        try { process=await Task.Run(()=>Launch(launchArgs)); }
        catch(System.ComponentModel.Win32Exception) { return Code.Denied; }
        using(process)
        {
            bool confirmed=false;
            var done=process.WaitForExitAsync();
            try
            {
                await Task.WhenAny(done,connect).WaitAsync(TimeSpan.FromSeconds(15),cancel);
                if (!connect.IsCompleted && done.IsCompleted)
                    await Task.WhenAny(connect,Task.Delay(500,cancel));
                if (connect.IsCompletedSuccessfully)
                {
                    using var reader=new StreamReader(server);
                    while (await reader.ReadLineAsync(cancel).AsTask().WaitAsync(TimeSpan.FromSeconds(120),cancel) is string line)
                    {
                        if (line is "Inspected" or "Diagnosed" or "Fixed") confirmed=true;
                        else if (onIssue!=null && Issue.Parse(line) is {} issue) onIssue(issue);
                        else if (Notice.Parse(line) is {} notice) update(notice);
                    }
                }
            }
            catch(Exception e) when (e is TimeoutException or OperationCanceledException or IOException) { }
            finally { server.Dispose(); }
            try { await done.WaitAsync(TimeSpan.FromSeconds(40)); }
            catch(TimeoutException) { return Code.Restore; }
            if(expectMarker && process.ExitCode==0 && !confirmed) return Code.WorkerLost;
            return Enum.IsDefined((Code)process.ExitCode)?(Code)process.ExitCode:Code.WorkerLost;
        }
    }
}
