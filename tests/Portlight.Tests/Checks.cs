// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Text.Json;
using Portlight.Core;
using Portlight.Windows;

internal static class Checks
{
    static int pass;
    static readonly Guid source=Guid.NewGuid(), target=Guid.NewGuid(), other=Guid.NewGuid();
    static readonly Link wired=new(source,15,"Office","Intel","Ethernet",true,[new("10.0.0.5",23)],[],["10.0.0.1"],["10.0.0.1"],25,true,100,100,60,60);
    static readonly Link ncm=wired with {Id=target,Name="renamed adapter", Metric=int.MaxValue, V4=[],Gateways=[]};
    static readonly Link second=wired with {Id=other,Name="Other"};
    static readonly Child Good=new("USB\\VID_05AC&PID_FFFF&CDC_0D&MI_02\\private","UsbNcm",2,target,true,0,true);
    static readonly Child Bad=new("USB\\VID_05AC&PID_FFFF&CDC_0D&MI_04\\private","UsbNcm",4,other,false,10,true);
    static Device Phone(params Child[] children) => new("USB\\VID_05AC&PID_FAFA\\secret","iPad","USB","drv","oem.inf",0,true,true,false,false,null,[],children);
    static void Assert(bool ok) {if(!ok) throw new InvalidOperationException("Assertion failed");}
    static void Check(string title,Action run)
    {
        try {run(); Console.WriteLine("PASS "+title); pass++; }
        catch(Exception e) {throw new Exception("FAILED "+title,e);}
    }
    static void Throws<T>(Action action) where T:Exception
    {
        try {action();} catch(T) {return;}
        throw new Exception("Expected "+typeof(T).Name);
    }
    static void FaultIs(Code c,Action action)
    {
        try {action();} catch(Fault f) when(f.Code==c){return;}
        throw new Exception("Expected "+c);
    }
    static byte[] Descriptor(byte number=2)
    {
        byte[] data=[9,2,0,0,2,11,0,128,40,
            9,4,number,0,1,2,13,0,0, 5,36,6,number,13, 6,36,26,0,1,1, 7,5,132,3,8,0,4,
            9,4,13,0,0,10,0,1,0, 9,4,13,1,2,10,0,1,0, 7,5,2,2,64,0,0,7,5,131,2,64,0,0];
        data[2]=(byte)data.Length; return data;
    }

    public static void Run()
    {
        var root=Directory.CreateTempSubdirectory("Portlight-Tests-").FullName;
        try
        {
            var d=Phone(Bad,Good);
            var cfg=Configuration.Parse(6,Descriptor(0x0a));
            Check("Variable NCM index, value, union and bulk alternate",()=>Assert(cfg.Index==6 && cfg.Value==11 && cfg.Paired(cfg.Interfaces[0]) && cfg.Interfaces[0].NcmFunctional));
            Check("Truncated descriptor rejected",()=>Throws<InvalidDataException>(()=>Configuration.Parse(0,Descriptor()[..^1])));
            Check("Zero descriptor length never loops",()=>{var b=Descriptor();b[9]=0;Throws<InvalidDataException>(()=>Configuration.Parse(0,b));});
            Check("Invalid interface count",()=>{var b=Descriptor();b[4]=3;Throws<InvalidDataException>(()=>Configuration.Parse(0,b));});
            Check("#3 MI_04 failed start and absent, MI_02 operational",()=>Assert(Selection.Target(d,[second with{Up=false},ncm])==ncm));
            Check("#3 reversed numbers and stale Up state",()=>Assert(Selection.Target(Phone(Bad with{Number=2},Good with{Number=4}),[second,ncm])==ncm));
            Check("Arbitrary MI and changed adapter alias",()=>Assert(Selection.Target(Phone(Good with{Number=10}) with{Configs=[cfg],Active=11},[ncm])==ncm));
            Check("Active descriptors contradict PnP",()=>Assert(Selection.Target(d with{Configs=[cfg],Active=11},[ncm])==null));
            Check("Auxiliary without notification endpoint",()=>{
                var b=Descriptor();b[32]=2;
                Assert(Selection.Target(d with{Configs=[Configuration.Parse(1,b)],Active=11},[ncm])==null);
            });
            Check("Different parent with identically named link excluded",()=>Assert(Selection.Target(Phone(Good),[second with{Name=ncm.Name}])==null));
            Check("Two working links ambiguous",()=>Assert(Selection.Target(Phone(Good,Bad with{Problem=0,Started=true}),[ncm,second])==null));
            Check("Parent driver failure excludes device",()=>Assert(Selection.Target(d with{Problem=10},[ncm])==null));
            Check("USB reset drops link",()=>Assert(Selection.Target(d,[ncm with{Up=false}])==null));
            Check("No NCM means no sharing",()=>Assert(!Phone().ExposesNcm && Selection.Target(Phone(),[ncm])==null));
            UsbRecovery();
            Check("Protocol request sequence and initial guard",()=>{
                using var p=new Pipe([3,3,3,0],[0]);AppleMode.Activate(p);
                Assert(p.calls.SequenceEqual(new[]{"69:0:4:1000","82:3:1:2000"}));
                using var p2=new Pipe([4,4,3,4],[0]);AppleMode.Activate(p2);
                Assert(p2.calls.SequenceEqual(new[]{"69:0:4:1000","82:3:1:2000"}));
            });
            Check("Apple MUX1 path normalization and 0x002200A0 framing",()=>{
                Assert(AppleMode.MuxPath(@"\\?\usb#test#{guid}")==@"\\?\usb#test#{guid}\MUX1");
                Assert(AppleMode.MuxPath(@"\\?\usb#test#{guid}\") == @"\\?\usb#test#{guid}\MUX1");
                Assert(AppleMode.MuxPath(@"\\?\usb#test#{guid}\mux1") == @"\\?\usb#test#{guid}\mux1");
                var getBuf=AppleMode.MuxControlBuffer(0x45,0,4);
                Assert(getBuf.SequenceEqual(new byte[]{0xC0,0x45,0,0,0,0,4,0,0,0,0,0}));
                var setBuf=AppleMode.MuxControlBuffer(0x52,3,1);
                Assert(setBuf.SequenceEqual(new byte[]{0xC0,0x52,0,0,3,0,1,0,0}));
                var reply=AppleMode.MuxControlReply(0x45,4,[0xC0,0x45,0,0,0,0,4,0,3,3,3,0],12);
                Assert(reply.SequenceEqual(new byte[]{3,3,3,0}));
                FaultIs(Code.ModeRead,()=>AppleMode.MuxControlReply(0x45,4,getBuf,11));
                FaultIs(Code.ModeWrite,()=>AppleMode.MuxControlReply(0x52,1,setBuf,8));
            });
            Check("Unknown mode never sends switch",()=>{
                using var p=new Pipe([8,3,3,0],[0]);
                try { AppleMode.Activate(p); throw new Exception("Expected Fault"); }
                catch(Fault f) { Assert(f.Code==Code.UnknownMode && f.NativeError==0x08030300); }
                Assert(p.calls.Count==1);
            });
            Check("Device rejects transition",()=>FaultIs(Code.Rejected,()=>AppleMode.Activate(new Pipe([3,3,3,0],[1]))));
            var map=new Dictionary<Guid,Probe>();
            var times=new Dictionary<Guid,DateTimeOffset>();
            var inventory=new Inventory([Phone(Good)],[wired,ncm with{Metric=1},second with{Metric=40}]);
            Check("Physical or virtual route by metric, exclude destination",()=>Assert(Selection.Source(inventory,null,map,times)==wired));
            map[other]=new(true,true,true,DateTimeOffset.Now);
            Check("Fresh HTTPS beats untested route",()=>Assert(Selection.Source(inventory,null,map,times)?.Id==other));
            Check("Manual source never silently fails over",()=>Assert(Selection.Source(inventory,source,map,times)==wired && Selection.Source(inventory with{Links=[second]},source,map,times)==null));
            Check("Subnet containment across prefix lengths",()=>Assert(new Address("10.4.8.1",23).Overlaps(new("10.4.9.2",24)) && !new Address("10.4.8.1",24).Overlaps(new("10.4.9.2",24))));
            Check("Bad DNS response discarded",()=>Throws<InvalidDataException>(()=>Network.ParseAnswer([1],[])));
            Check("DNS A record validated",()=>{
                byte[] q=[2,3,1,0,0,1,0,0,0,0,0,0,0,0,1,0,1];
                byte[] a=[2,3,129,128,0,1,0,1,0,0,0,0,..q[12..],192,12,0,1,0,1,0,0,0,50,0,4,10,1,2,3];
                Assert(Network.ParseAnswer(a,q).ToString()=="10.1.2.3");
            });
            Check("Bounded exponential recovery",()=>Assert(Retry.Delay(Code.Unavailable,1,4)?.TotalSeconds==6 && Retry.Delay(Code.NoSource,4,100)==null && Retry.Delay(Code.Restore,0,3)==null));
            Check("Counters tolerate driver reset",()=>{ var meter=new Meter();meter.Add(wired,0);meter.Add(wired with{Rx=200},2);meter.Add(wired,3);Assert(meter.Rx==100 && meter.Graph.First().Receive==50);});
            Check("Default export has no device, IP, GUID or network name",()=>{
                var text=JsonSerializer.Serialize(Storage.Report(inventory,map,Phase.Detected,Code.Ok,false));
                foreach(var secret in new[]{"secret","private","Office","10.0.0.5","10.0.0.1","iPad",target.ToString()}) Assert(!text.Contains(secret));
            });
            Check("Atomic settings replace and corruption isolation",()=>{
                var store=new Storage(root);
                store.Save("config.json",new Preferences());store.Save("config.json",new Preferences("Dark"));
                Assert(store.Read("config.json",new Preferences()).Theme=="Dark");
                File.WriteAllText(Path.Combine(root,"config.json"),"{");
                Assert(store.Read("config.json",new Preferences()).Theme=="Light" && store.Damaged);
            });
            Check("Automatic source restores the saved USB profile for this phone",()=>{
                var p=new Profile("Default",d.Key,null,false,2,false,"switch");
                var prefs=new Preferences(Profiles:[p]);
                Assert(prefs.ForDevice(d.Key,inventory)==p && prefs.ForDevice("other",inventory)==null);
            });
            Check("No implicit auto-connect with an unpinned source",()=>{
                var p=new Profile("Test",d.Key,null,true,1,false,"existing");
                Assert(new Preferences(Profiles:[p]).ForDevice(d.Key,inventory)==null);
            });
            Check("Sharing conflict carries the exact source and destination, no writes",()=>{
                var m=new Machine();
                m.roles[source]=0;m.roles[other]=1;
                var tx=m.Tx();
                FaultIs(Code.SharingBusy,()=>tx.Begin(m.Device,source));
                tx.Restore();
                Assert(tx.Conflict?.Count==2 && tx.Conflict[source]==0 && tx.Conflict[other]==1);
                Assert(m.Read()==null && m.roles.Count==2 && m.Device.Settings.All(s=>m.Values[s.Name]==s));
            });
            Check("Sharing activated concurrently before enable blocks both writes",()=>{
                var m=new Machine();var tx=m.Tx();
                tx.Begin(m.Device,source);m.roles[other]=0;
                FaultIs(Code.SharingBusy,()=>tx.Enable(target));tx.Restore();
                Assert(tx.Conflict?[other]==0 && m.Read()==null && m.roles.Count==1 && m.roles[other]==0);
            });
            Check("Read-only sharing notices validate roles and keep USB target separate",()=>{
                var msg=Notice.Parse($"Role {source:N} 0");
                Assert(msg?.Role==0 && msg.Shared==source && msg.Adapter==null && Notice.Parse($"Role {source:N} 2")==null);
                Assert(Notice.Parse("Role not-a-guid 1")==null && Notice.Parse("Inspected")==null);
            });
            Check("New history reads 0.9.0 SharingBusy sessions",()=>{
                var old=JsonSerializer.Deserialize<Session>("{\"Start\":\"2026-01-01T10:10:00Z\",\"Device\":\"iPhone\",\"Source\":\"Ethernet\",\"Reason\":10}");
                Assert(old?.Reason==Code.SharingBusy && old.Outcome.Contains("SharingBusy"));
            });
            Check("Error step and Win32 code survive reporting without names",()=>{
                var s=new Session(DateTimeOffset.Now,"Sensitive name","Private WiFi",Reason:Code.ModeRead,LastStep:Step.GetMode,NativeError:5);
                var report=JsonSerializer.Serialize(Storage.Report(inventory,map,Phase.Error,Code.ModeRead,false,s));
                Assert(report.Contains("GetMode") && !report.Contains("Sensitive name") && !report.Contains("Private WiFi") && s.Outcome.Contains("0x00000005"));
            });
            Transactions();
            Check("Browser challenge over two loopback addresses",()=>Integration.PhoneCallback().GetAwaiter().GetResult());
            Check("Recovery after USB disappearance and adapter rename",()=>Integration.Reconnect(inventory,d,wired,root).GetAwaiter().GetResult());
            Check("Session states and stop cancellation",()=>{
                var stub=new SimLease();
                var coordinator=new Coordinator(stub,()=>inventory,new Storage(root));
                var states=new List<Phase>();
                coordinator.Changed+=()=>states.Add(coordinator.State);
                var run=coordinator.Run(d,wired,new("Test",null,null,false,0,false,"existing"));
                Assert(coordinator.State==Phase.Sharing && coordinator.Verified==null);
                coordinator.Confirm();coordinator.Stop();run.GetAwaiter().GetResult();
                Assert(states.SequenceEqual(new[]{Phase.Initializing,Phase.Connecting,Phase.Sharing,Phase.Connected,Phase.Stopping,Phase.Disconnected}));
            });
            DoctorChecks();
            Console.WriteLine($"{pass} checks passed");
        }
        finally { Directory.Delete(root,true); }
    }

    static void DoctorChecks()
    {
        var inv=new Inventory([Phone(Good)],[wired,ncm]);
        Check("Doctor detects stale RegIP on Apple NCM only",()=>{
            var issues=Doctor.Diagnose(inv,new Dictionary<Guid,int>(),null,
                id=>id==target?new(true,["192.168.137.1"],[],""):new(true,["192.168.137.1"],[],""),"192.168.137.1");
            Assert(issues.Length==1 && issues[0].Kind==IssueKind.StaleIp && issues[0].Adapter==target && issues[0].Fixable);
        });
        Check("Doctor detects orphan private ICS but protects active public share",()=>{
            var orphan=Doctor.Diagnose(inv,new Dictionary<Guid,int>{[target]=1},null,_=>null,"192.168.137.1");
            Assert(orphan.Length==1 && orphan[0].Kind==IssueKind.OrphanIcs && orphan[0].Adapter==target && orphan[0].Fixable);
            var active=Doctor.Diagnose(inv,new Dictionary<Guid,int>{[source]=0,[target]=1},null,_=>null,"192.168.137.1");
            Assert(active.Length==0);
        });
        Check("Doctor detects orphan journal and ClearOrphanJournal guards preconditions",()=>{
            var m=new Machine();
            var j=new Journal(1,DateTimeOffset.UtcNow,m.Device,new(),source,other,new(true,[],[],""),new("192.168.137.1",24),null,true,true,null);
            m.Commit(j);
            var issues=Doctor.Diagnose(inv,new Dictionary<Guid,int>(),m.Read(),_=>null,"192.168.137.1");
            Assert(issues.Length==1 && issues[0].Kind==IssueKind.OrphanJournal && issues[0].Fixable);
            // Must refuse when target is present or ICS is active.
            FaultIs(Code.Restore,()=>m.Tx().ClearOrphanJournal(_=>true,(_,_)=>{}));
            m.roles[source]=0;
            FaultIs(Code.Restore,()=>m.Tx().ClearOrphanJournal(_=>false,(_,_)=>{}));
            m.roles.Clear();
            bool reset=false;
            m.Tx().ClearOrphanJournal(_=>false,(id,b)=>{Assert(id==other && b.Dhcp);reset=true;});
            Assert(reset && m.Read()==null);
        });
        Check("Issue wire serialization, allowlist, UnknownMode formatting and neighbor states",()=>{
            var item=new Issue(IssueKind.StaleIp,target,true,"Stale IP (192.168.137.1) on Ethernet 2.");
            Assert(Issue.Parse(item.Wire)==item);
            Assert(Issue.Parse("Issue StaleIp bad 1 text")==null);
            Assert(Doctor.IsAllowedFixKey("orphan-journal") && Doctor.IsAllowedFixKey(item.Key) && !Doctor.IsAllowedFixKey("rm -rf"));
            Assert(Session.Describe(Code.UnknownMode,Step.GetMode,0x04040304).Contains("4:4:3:4"));
            Assert(Network.IsActiveNeighborState(4) && Network.IsActiveNeighborState(5) && !Network.IsActiveNeighborState(0) && !Network.IsActiveNeighborState(6));
        });
    }

    static void UsbRecovery()
    {
        var mux=new Configuration(2,3,[new(0,0,6,1,1),new(1,0,255,254,2)]);
        var mobile=Phone(new Child("child","WINUSB",1,null,true,0,false)) with
            { Name="iPhone", Active=3, Configs=[mux], WinUsb=true, Filter=false };
        var extended=Configuration.Parse(4,Descriptor());
        var network=mobile with {Active=11,Configs=[mux,extended],Children=[Good,Bad]};
        Check("Active configuration 3 with WinUSB needs no preliminary replug",()=>{
            Assert(UsbReconnect.CanUseCurrentMux(mobile) && UsbReconnect.CanUseCurrentMux(mobile with{AppleFilter=true}));
            Assert(!UsbReconnect.CanUseCurrentMux(mobile with{Active=1}) &&
                !UsbReconnect.CanUseCurrentMux(mobile with{Children=[]}) && !UsbReconnect.CanUseCurrentMux(network));
        });
        Check("Active configuration 4 with WinUSB or USBAAPL64 reuses current mux",()=>{
            var cfg1=new Configuration(0,1,[new(0,0,6,1,1)]);
            var cfg4=new Configuration(3,4,[new(0,0,6,1,1),new(1,0,255,254,2),new(2,0,255,253,1)]);
            var on4=mobile with { Active=4, Configs=[cfg1,mux,cfg4] };
            Assert(UsbReconnect.CanUseCurrentMux(on4));
            Assert(UsbReconnect.CanUseCurrentMux(on4 with { Children=[new Child("child","USBAAPL64",1,null,true,0,false)] }));
            Assert(!UsbReconnect.CanUseCurrentMux(on4 with { Active=1 }));
            Assert(network.CanStage);
        });
        Check("An unreadable descriptor is not evidence of unplugging",()=>{
            var state=new UsbReconnect(mobile);
            state.ObservePresence(true);
            Assert(state.Inspect(Inventory.Empty)==null && state.Phase==Step.Unplug && state.Failure==Code.UnplugTimeout);
        });
        Check("A different phone on the same port cannot complete the reconnect",()=>{
            var state=new UsbReconnect(mobile);
            state.ObservePresence(false);
            Assert(state.Inspect(new([network with{Instance="other"}],[ncm]))==null &&
                state.Phase==Step.Replug && state.Failure==Code.ReplugTimeout);
        });
        Check("Working NCM on return skips a redundant USB mode request",()=>{
            var state=new UsbReconnect(mobile);state.ObservePresence(false);
            var ready=state.Inspect(new([network],[ncm,second]));
            Assert(ready?.Phone.Key==mobile.Key && ready?.Ready==ncm);
        });
        Check("Driver changes and partial USB starts cannot authorize a switch",()=>{
            var state=new UsbReconnect(mobile);state.ObservePresence(false);
            Assert(state.Inspect(new([network with{Driver="foreign"}],[ncm]))==null && state.Failure==Code.BindingChanged);
            Assert(state.Inspect(new([mobile with{Problem=10}],[]))==null && state.Failure==Code.UsbNotReady);
            Assert(state.Inspect(new([mobile with{Active=null}],[]))==null && state.Failure==Code.UsbLayout);
            Assert(state.Inspect(new([mobile with{AppleFilter=true}],[]))==null && state.Failure==Code.FilterActive);
        });
        Check("WinUSB starting late after replug can recover in the same attempt",()=>{
            var state=new UsbReconnect(mobile);state.ObservePresence(false);
            Assert(state.Inspect(new([mobile with{WinUsb=false}],[]))==null && state.Phase==Step.CheckUsb && state.Failure==Code.Control);
            var found=state.Inspect(new([mobile],[]));
            Assert(found.HasValue && found.Value.Phone==mobile && found.Value.Ready==null);
        });
        Check("No descriptor, inactive configuration and failed NCM driver are distinct",()=>{
            Assert(UsbReconnect.MissingLink(mobile)==Code.NoNcmDescriptor);
            Assert(UsbReconnect.MissingLink(network with{Active=3})==Code.InactiveNcm);
            Assert(UsbReconnect.MissingLink(network with{Children=[Bad]})==Code.NcmDriver);
            Assert(UsbReconnect.MissingLink(null)==Code.Unavailable);
        });
        Check("Offline USB network waits for its own link without another mode request",()=>{
            var state=new UsbReconnect(mobile);state.ObservePresence(false);
            Assert(state.Inspect(new([network],[ncm with{Up=false},second]))==null && state.Failure==Code.NcmLink);
            Assert(state.Inspect(new([network],[ncm]))?.Ready==ncm);
        });
        Check("USB prompts and failure stage survive broker communication",()=>{
            foreach(var step in new[]{Step.Unplug,Step.Replug,Step.CheckUsb})
                Assert(Notice.Parse("Replug "+step+" ") is { Replug:true } prompt && prompt.At==step);
            Assert(Notice.Parse("Step FindNcm")?.At==Step.FindNcm);
            Assert(Session.Describe(Code.NcmDriver,Step.FindNcm,null).Contains("FindNcm / NcmDriver"));
        });
    }

    static void Transactions()
    {
        Check("#1 missing DWORD restored as missing, ordered filters retained",()=>{
            var m=new Machine();var tx=m.Tx();
            tx.Begin(m.Device,source);tx.Stage(3);
            Assert(m.Values["LowerFilters"].Data=="[\"First\",\"Last\"]");
            m.Tx().Restore();Assert(m.Pristine);
        });
        Check("#1 existing nonzero DWORD and binary restored across crash",()=>{
            var m=new Machine(7);var tx=m.Tx();
            tx.Begin(m.Device,source);tx.Stage(2);tx.Disarm();tx.Arm(9);m.Tx().Restore();Assert(m.Pristine);
        });
        Check("Filter changed by a third party is preserved",()=>{
            var m=new Machine();var tx=m.Tx();tx.Begin(m.Device,source);tx.Stage(2);
            m.Values["LowerFilters"]=new("LowerFilters",7,"[\"Other\"]");
            FaultIs(Code.Restore,tx.Restore);Assert(m.Read()!=null && m.Values["LowerFilters"].Data!.Contains("Other"));
        });
        Check("Pre-existing sharing remains untouched",()=>{
            var m=new Machine();m.roles[other]=0;FaultIs(Code.SharingBusy,()=>m.Tx().Begin(m.Device,source));Assert(m.roles[other]==0 && m.Read()==null);
        });
        Check("#1 interrupted private enable rolls public back",()=>{
            var m=new Machine{FailTarget=true};var tx=m.Tx();tx.Begin(m.Device,source);
            FaultIs(Code.IcsUnavailable,()=>tx.Enable(target));m.Tx().Restore();Assert(m.Pristine);
        });
        Check("Private IP and both roles restored twice",()=>{
            var m=new Machine();
            for(int n=0;n<2;n++){
                var tx=m.Tx();tx.Begin(m.Device,source);tx.Enable(target);tx.Verify(source,target);
                m.Tx().Restore();m.Tx().Restore();Assert(m.Pristine);
            }
        });
        Check("Concurrent role drift blocks destructive restoration",()=>{
            var m=new Machine();var tx=m.Tx();tx.Begin(m.Device,source);tx.Enable(target);m.roles[other]=1;
            FaultIs(Code.Restore,tx.Restore);Assert(m.roles.Count==3 && m.Read()!=null);
        });
        Check("Custom DNS is protected",()=>{
            var m=new Machine{Custom=true};var tx=m.Tx();tx.Begin(m.Device,source);
            FaultIs(Code.StaticIp,()=>tx.Enable(target));tx.Restore();Assert(m.Pristine);
        });
        Check("Failed USB write can be recovered",()=>{
            var m=new Machine{BreakWrite=true};var tx=m.Tx();tx.Begin(m.Device,source);
            Throws<IOException>(()=>tx.Stage(3));m.Tx().Restore();Assert(m.Pristine);
        });
        Check("Scope conflict stops before enabling",()=>{
            var m=new Machine{Conflict=true};var tx=m.Tx();tx.Begin(m.Device,source);
            FaultIs(Code.Conflict,()=>tx.Enable(target));tx.Restore();Assert(m.Pristine);
        });
        Check("AppleLowerFilter updating OriginalConfigurationValue before staging still arms and restores",()=>{
            var m=new Machine(2);var tx=m.Tx();tx.Begin(m.Device,source);
            m.Values["OriginalConfigurationValue"]=new("OriginalConfigurationValue",4,"0");
            tx.Stage(2);m.Tx().Restore();Assert(m.Pristine);
        });
        Check("Unexpected OriginalConfigurationValue drift without AppleLowerFilter still blocks arm",()=>{
            var m=new Machine(2);
            m.Values["LowerFilters"]=new("LowerFilters",7,"[\"First\"]");
            var noApple=m.Device with { Settings=m.Device.Settings.Select(s=>s.Name=="LowerFilters"?m.Values["LowerFilters"]:s).ToArray() };
            var tx=m.Tx();tx.Begin(noApple,source);
            m.Values["OriginalConfigurationValue"]=new("OriginalConfigurationValue",4,"0");
            FaultIs(Code.Control,()=>tx.Arm(2));tx.Restore();
        });
    }

    sealed class Pipe(byte[] first,byte[] second):IControl
    {
        public readonly List<string> calls=[];
        public byte[] VendorIn(byte request,ushort index,ushort length,int timeout)
        {calls.Add($"{request}:{index}:{length}:{timeout}");return calls.Count==1?first:second;}
        public void Dispose(){}
    }
    sealed class SimLease:ILease
    {
        public async Task<Code> Share(string device,Guid src,string policy,Action<Notice> update,CancellationToken token)
        {
            update(new(Phase.Connecting,target));update(new(Phase.Sharing,target));
            await Task.Delay(Timeout.Infinite,token);return Code.Ok;
        }
    }
    sealed class Machine : ILedger,ISharing,IUsbSettings
    {
        public Binding Device {get;}
        public Dictionary<string,Setting> Values;
        public readonly Dictionary<Guid,int> roles=[];
        public bool FailTarget,Custom,Conflict,BreakWrite;
        bool altered;
        string? json;
        public Machine(int? index=null)
        {
            Device=new("id","driver","inf",[new("OriginalConfigurationValue",index!=null?4:-1,index?.ToString()),
                new("EnumeratorClass",3,"\"AAEB\""),new("LowerFilters",7,"[\"First\",\"AppleLowerFilter\",\"Last\"]"),
                new("UpperFilters",7,"[\"ThirdParty\"]")],[]);
            Values=Device.Settings.ToDictionary(x=>x.Name);
        }
        public bool Pristine=> Device.Settings.All(x=>x==Values[x.Name]) && roles.Count==0 && json==null && !altered;
        public Transaction Tx()=>new(this,this,this);
        public Journal? Read()=>json==null?null:JsonSerializer.Deserialize<Journal>(json);
        public void Commit(Journal j)=>json=JsonSerializer.Serialize(j);
        public void Clear()=>json=null;
        public Setting Read(Binding b,string name)=>Values[name];
        public void Write(Binding b,Setting value)
        {
            Values[value.Name]=value;
            if(BreakWrite){ BreakWrite=false;throw new IOException(); }
        }
        public Dictionary<Guid,int> Roles()=>new(roles);
        public void Set(Guid id,int? role)
        {
            if(role==1 && FailTarget) throw new Fault(Code.IcsUnavailable);
            if(role==1) altered=true;
            if(role.HasValue) roles[id]=role.Value;else roles.Remove(id);
        }
        public Address Scope(Guid id)=>Conflict?throw new Fault(Code.Conflict):new("10.33.42.1",24);
        public Baseline Inspect(Guid id)=>new(true,[],[],Custom?"custom":"");
        public void RestoreIp(Guid id,Baseline b,Address scope)=>altered=false;
    }
}
