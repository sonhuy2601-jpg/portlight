// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Input;
using Microsoft.Win32;
using Portlight.Core;
using Portlight.Windows;
using Forms=System.Windows.Forms;

namespace Portlight.Desktop;

public partial class Shell : Window
{
    readonly IDiscovery discovery;
    readonly Storage storage;
    readonly Coordinator session;
    readonly DispatcherTimer tick=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly DispatcherTimer debounce=new(){Interval=TimeSpan.FromMilliseconds(650)};
    readonly CancellationTokenSource lifetime=new();
    readonly Dictionary<Guid,Probe> probes=[];
    readonly Dictionary<Guid,DateTimeOffset> stable=[];
    readonly Dictionary<string,DateTimeOffset> arrivals=[];
    readonly HashSet<string> attempted=[];
    readonly Forms.NotifyIcon tray=new();
    readonly Forms.ToolStripMenuItem trayAction=new("Start sharing");
    readonly List<Button> nav=[];
    readonly List<Session> history;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly string[] names=["Dashboard","Devices","Network connections","Connection monitor","Diagnostics","Connection history","Settings","About"];
    readonly string[] icons=["\uE80F","\uE8EA","\uE968","\uE9D9","\uE9CE","\uE81C","\uE713","\uE946"];
    readonly string[] descriptions=[
        "Share your Windows internet connection over USB.",
        "Inspect USB capabilities and choose a device for sharing.",
        "Choose which Windows connection to share. Selections follow the adapter GUID.",
        "Live throughput and independent checks for each part of the connection.",
        "Review compatibility, test connectivity and recover an interrupted session.",
        "Search local sessions by device, source or outcome.",
        "Manage sharing profiles, recovery and desktop behavior.",
        "USB internet sharing for iPhone and iPad."];
    Inventory inventory=Inventory.Empty;
    Preferences prefs;
    Profile profile=new("Default",null,null,false,2,false,"existing");
    int page,seconds;
    bool refreshing,queued,closing,probing,ready,failed,pending;
    string? chosen;
    string? phoneMessage;
    CancellationTokenSource? phone;
    string search="";
    Chart? graph;
    readonly List<Action> live=[];

    Device? Selected => inventory.Devices.FirstOrDefault(d=>d.Key==(session.DeviceKey??chosen));
    Link? Source => session.Busy ? inventory.Find(session.Source) : Selection.Source(inventory,profile.Source,probes,stable);
    Link? Target => session.Target!=null ? inventory.Find(session.Target) : Selected is {} d?Selection.Target(d,inventory.Links):null;
    bool CanStart => !checkingSharing && ready && !failed && !pending && !storage.Damaged && Source!=null && Selected!=null &&
        (Target!=null || profile.Policy=="stage" && Selected.CanStage || profile.Policy!="existing" && Selected.CanTryMode && !Selected.ExposesNcm);
    Phase State => session.Busy || session.State==Phase.Error && !(session.Error==Code.SharingBusy && sharingCheck==Code.Ok) ? session.State : !ready ? Phase.Inspecting :
        Selected==null ? Phase.Disconnected : Target!=null ? Phase.Compatible : Phase.Detected;

    public Shell(IDiscovery hardware,ILease broker,Storage store)
    {
        discovery=hardware;
        storage=store;
        prefs=storage.Read("settings.json",new Preferences());
        history=storage.Read("history.json",new List<Session>());
        session=new(broker,()=>inventory,storage);
        if(storage.Read<Session?>("current.json",null) is { End:null } last && !history.Any(h=>h.Start==last.Start))
            Record(last with { End=DateTimeOffset.UtcNow,Reason=Code.Interrupted });
        InitializeComponent();
        session.Changed+=()=>{
            if(phone!=null && session.State!=Phase.Sharing) phone.Cancel();
            if(session.State==Phase.Sharing) QueueRefresh();
            if(!session.Busy) {pending=MachineLedger.Pending; QueueRefresh();}
            Draw();
        };
        session.Finished+=Record;
        Loaded+=(_,_)=>Start();
        Closing+=OnClosing;
        StateChanged+=(_,_)=>{if (prefs.Tray && WindowState==WindowState.Minimized) Hide();};
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.F5) { _=Refresh(); e.Handled=true; }
            if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control) {Toggle();e.Handled=true;}
        };
        SetTheme();
        Navigate(0);
    }
    void Record(Session s)
    {
        history.Insert(0,s);
        if(history.Count>500) history.RemoveRange(500,history.Count-500);
        if(storage.Save("history.json",history)) storage.ClearCurrent(); 
    }
    public void Reveal()
    {
        Show(); WindowState=WindowState.Normal; Activate();
    }
    void Start()
    {
        var source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        source?.AddHook(Message);
        NetworkChange.NetworkAddressChanged+=Changed;
        NetworkChange.NetworkAvailabilityChanged+=Available;
        SystemEvents.PowerModeChanged+=Power;
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application;
        tray.Text="Portlight";
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Open Portlight",null,(_,_)=>Reveal());
        menu.Items.Add(trayAction);
        trayAction.Click+=(_,_)=>Toggle();
        menu.Items.Add("Exit",null,(_,_)=>Close());
        tray.ContextMenuStrip=menu;
        tray.DoubleClick+=(_,_)=>Reveal();
        tray.Visible=true;
        tick.Tick+=Tick;
        debounce.Tick+=(_,_)=>{debounce.Stop();_=Refresh();};
        tick.Start();
        _=Refresh();
    }

    nint Message(nint hwnd,int msg,nint w,nint l,ref bool handled)
    {
        if(msg==0x219) QueueRefresh(); // WM_DEVICECHANGE / DBT_DEVNODES_CHANGED
        return 0;
    }
    void Changed(object? sender,EventArgs e)=>Dispatcher.BeginInvoke(QueueRefresh);
    void Available(object? sender,NetworkAvailabilityEventArgs e)=>Changed(sender,e);
    void Power(object sender,PowerModeChangedEventArgs e)
    {
        if(e.Mode==PowerModes.Resume) Changed(sender,e);
    }
    void QueueRefresh(){ if(!closing){debounce.Stop();debounce.Start();} }

    async void OnClosing(object? sender,CancelEventArgs e)
    {
        if(closing && session.Busy) {e.Cancel=true;return;}
        closing=true;
        tick.Stop(); debounce.Stop(); lifetime.Cancel(); phone?.Cancel();
        NetworkChange.NetworkAddressChanged-=Changed;
        NetworkChange.NetworkAvailabilityChanged-=Available;
        SystemEvents.PowerModeChanged-=Power;
        if(session.Busy)
        {
            e.Cancel=true;
            session.Stop();
            while(session.Busy) await Task.Delay(120);
            Close(); return;
        }
        tray.Visible=false; tray.Dispose();
    }

    async Task Refresh()
    {
        if(closing) return;
        if(refreshing){queued=true;return;}
        refreshing=true;
        try
        {
            var next=await Task.Run(discovery.Read).WaitAsync(TimeSpan.FromSeconds(12),lifetime.Token);
            if(closing)return;
            var time=DateTimeOffset.Now;
            foreach(var old in inventory.Devices.Where(d=>!next.Devices.Any(n=>n.Key==d.Key)))
            {
                Notify("USB device disconnected");
                if (!session.Busy) attempted.Remove(old.Key);
            }
            foreach(var added in next.Devices.Where(d=>!inventory.Devices.Any(n=>n.Key==d.Key)))
            {
                arrivals[added.Key]=time;
                if(ready) Notify("Apple USB device detected");
            }
            foreach(var link in next.Links)
            {
                if(link.Routed) stable.TryAdd(link.Id,time);
                else { stable.Remove(link.Id); probes.Remove(link.Id); }
                if(inventory.Find(link.Id)?.Ip!=link.Ip) probes.Remove(link.Id);
            }
            inventory=next; ready=true; failed=false;
            pending=!session.Busy && MachineLedger.Pending;
            if(!session.Busy && Selected==null)
            {
                chosen=next.Devices.Length==1 ? next.Devices[0].Key : null;
                if(chosen!=null)
                {
                    var match=prefs.ForDevice(chosen,next);
                    if(match!=null) profile=match;
                }
            }
            if(profile.Probes && Source is {} src && (!probes.TryGetValue(src.Id,out var p) || !p.Fresh)) _=Test(src);
            if(page is not (5 or 6) || !Body.IsKeyboardFocusWithin) Draw();
            if(CanStart && !session.Busy && !closing && profile.Auto && profile.Device==chosen && profile.Source==Source!.Id
                && Target!=null && attempted.Add(chosen!)) Toggle(true);
        }
        catch(OperationCanceledException) { }
        catch(Exception e)
        {
            failed=true;
            storage.Log("inventory",Phase.Error,e is Fault f?f.Code:Code.Unknown);
            Draw();
        }
        finally { refreshing=false; if(queued){queued=false;QueueRefresh();} }
    }
    bool reading;
    async void Tick(object? sender,EventArgs e)
    {
        seconds++;
        if(seconds%20==0 || failed && seconds%5==0) _=Refresh();
        if(session.Target is Guid id && !reading)
        {
            reading=true;
            try
            {
                var links=await Task.Run(Network.Read);
                if (session.Target==id && links.SingleOrDefault(l=>l.Id==id) is {} target)
                {
                    var before=Target?.Ip;
                    inventory=inventory with {Links=links};
                    session.Traffic.Add(target,clock.Elapsed.TotalSeconds);
                    if(seconds%10==0) peer=await Task.Run(()=>Network.Peer(target));
                    if(seconds%15==0 && session.Current!=null) storage.Save("current.json",session.Current with { Rx=session.Traffic.Rx, Tx=session.Traffic.Tx });
                    if(before!=target.Ip || (seconds%10==0 && page is 3 or 4)) Draw();
                }
            }
            catch { storage.Log("counter",Phase.Error,Code.Unavailable); }
            finally { reading=false; }
        }
        foreach(var update in live.ToArray()) update();
        graph?.InvalidateVisual();
    }
    string? peer;
    void Notify(string message)
    {
        if(prefs.Notifications && !closing) tray.ShowBalloonTip(2500,"Portlight",message,Forms.ToolTipIcon.Info);
    }
    void Toggle(bool automatic=false)
    {
        if(session.Busy){session.Stop();return;}
        if(!CanStart || Selected is not {} device || Source is not {} source) return;
        if(!automatic && !Ask($"Share {source.Name} with {device.Name}?\n\nWindows will set up NAT, DHCP and DNS on the USB adapter. Existing shares and manual USB IP settings block this operation. Stop sharing to restore your settings."+
            (Target==null?"\n\nThis experimental request can interrupt sync or a backup. Finish those first. USB mode can persist until you unplug.":"")+
            (profile.Policy=="stage"?"\n\nThis can temporarily detach AppleLowerFilter, enable CDC grouping and change the USB configuration index. Reconnect when prompted, then replug after stopping to reload normal drivers.":""))) return;
        sharingCheck=null; checkedRoles.Clear();
        attempted.Add(device.Key);
        peer=null; phoneMessage=null;
        _=session.Run(device,source,automatic ? profile with {Policy="existing"} : profile);
    }

    async Task Test(Link link)
    {
        if(probing || !link.Routed)return;
        probing=true; Draw();
        try
        {
            var p=await Network.Check(link,lifetime.Token);
            if (inventory.Find(link.Id)?.Ip==link.Ip) probes[link.Id]=p;
        }
        catch(OperationCanceledException){}
        catch {storage.Log("probe",Phase.Error,Code.NoSource);}
        finally {probing=false; if(!closing)Draw();}
    }

    bool Ask(string message)=>MessageBox.Show(this,message,"Portlight",MessageBoxButton.OKCancel,MessageBoxImage.Information,MessageBoxResult.Cancel)==MessageBoxResult.OK;
    void Info(string message)=>MessageBox.Show(this,message,"Portlight",MessageBoxButton.OK,MessageBoxImage.Information);
    void Save()=>storage.Save("settings.json",prefs);
    void SetTheme()
    {
        bool dark=prefs.Theme=="Dark";
        string[] keys=["CanvasBg","Panel","Ink","Muted","Border","Accent","BlueSoft","Green","GreenSoft","Warning"];
        string[] colors=dark?["111622","1A2232","F3F6FF","B0BDD0","303D53","9FB8FF","24365B","6DDAC3","183D3C","FFB372"]
            : ["F5F7FB","FFFFFF","162440","596980","DFE5EF","3455CB","EAF0FF","087D70","E3F6F0","AC4E19"];
        for(int i=0;i<keys.Length;i++) Resources[keys[i]]=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+colors[i]));
        Navigation.Children.Clear();
        nav.Clear();
        for(int i=0;i<names.Length;i++)
        {
            if(i==0 || i==4) Navigation.Children.Add(Inset(Section(i==0?"WORKSPACE":"MANAGEMENT"),M(12,i==0?0:26,0,10)));
            int index=i;
            var button=ActionButton(names[i],()=>Navigate(index));
            button.Padding=M(12,12,6,12); button.HorizontalContentAlignment=HorizontalAlignment.Left;
            button.Margin=M(bottom:4);button.BorderBrush=Brushes.Transparent;
            nav.Add(button); Navigation.Children.Add(button);
        }
        Actions.Children.Clear();
        Actions.Children.Add(Tool("\uE72C","Refresh devices and adapters  (F5)",()=>_=Refresh()));
        Actions.Children.Add(Tool(dark?"\uE706":"\uE708","Switch color theme",()=>{prefs=prefs with{Theme=dark?"Light":"Dark"}; Save();SetTheme();Navigate(page);}));
    }
    public void Navigate(int index)
    {
        page=index;
        Heading.Text=names[index]; Subtitle.Text=descriptions[index];
        for(int i=0;i<nav.Count;i++)
        {
            string color=i==index?"Accent":"Muted";
            nav[i].Background=i==index?B("BlueSoft"):Brushes.Transparent;
            nav[i].Content=Row(Inset(Glyph(icons[i],16,color),M(right:12)),Text(names[i],13.5,color,i==index));
        }
        Draw(); Scroller.ScrollToTop();
        if(SystemParameters.ClientAreaAnimation) Body.BeginAnimation(OpacityProperty,new DoubleAnimation(0.55,1,TimeSpan.FromMilliseconds(150)));
    }
    void Draw()
    {
        live.Clear();graph=null;
        Body.Children.Clear();
        trayAction.Text=session.Busy?"Stop sharing":"Start sharing";
        trayAction.Enabled=session.Busy||CanStart;
        if(tray.Visible) tray.Text="Portlight  •  "+State;
        ServiceState.Text=failed?"Discovery paused":session.Busy?State.ToString():inventory.Devices.Length==0?"Listening for devices":$"{inventory.Devices.Length} USB detected";
        ServiceDot.Fill=B(failed?"Warning":"Green");
        if(failed) Body.Children.Add(PanelBox(Text("Could not refresh devices. Showing the last snapshot. Retrying…",14,"Warning"),14));
        if(storage.Damaged) Body.Children.Add(PanelBox(Text("Local data could not be read or saved. Check folder access, then reopen Portlight.",14,"Warning"),14));
        if(!session.Busy && !pending && (page==4 || page is 0 or 1 or 3 or 5 &&
            (session.Error==Code.SharingBusy || sharingCheck==Code.SharingBusy || history.FirstOrDefault()?.Reason==Code.SharingBusy)))
            Body.Children.Add(SharingPanel());
        if(pending) Body.Children.Add(PanelBox(Dock(Text("An earlier session needs recovery.",14,"Warning"),ActionButton("Restore",Recover)),14));
        switch(page)
        {
            case 0: Dashboard();break;
            case 1: Devices();break;
            case 2: Connections();break;
            case 3: MonitorPage();break;
            case 4: Diagnostics();break;
            case 5: History();break;
            case 6: Settings();break;
            case 7: About();break;
        }
    }
}
