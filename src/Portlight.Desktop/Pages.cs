// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using Portlight.Core;
using Portlight.Windows;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;

namespace Portlight.Desktop;

public partial class Shell
{
    string Status => session.Replug ? session.LastStep switch
    {
        Step.Unplug=>"Unplug the USB cable now",
        Step.CheckUsb=>"Device detected · checking USB",
        _=>"Reconnect the same device now"
    } : State switch
    {
        Phase.Inspecting=>"Looking for devices…",
        Phase.Disconnected=>inventory.Devices.Length>1 ? "Choose a USB device" : "Waiting for a device",
        Phase.Detected=>(Selected!.CanTryMode || Selected.CanStage) && !Selected.ExposesNcm?"USB initialization needs review":"USB device detected",
        Phase.Compatible=>Source!=null?"Ready to share":"Select an internet source",
        Phase.Initializing when session.LastStep==Step.FindNcm=>"Waiting for the USB network adapter",
        Phase.Initializing=>"Inspecting USB networking…",
        Phase.Connecting=>"Configuring Windows sharing…",
        Phase.Sharing=>"Sharing active",
        Phase.Connected=>"Device check passed",
        Phase.Recovering=>"Waiting to reconnect…",
        Phase.Stopping=>"Restoring network settings…",
        _=>"Sharing needs attention"
    };
    string Detail => session.Replug ? session.LastStep switch
    {
        Step.Unplug=>"Keep the cable unplugged until this message changes. Complete both steps within one minute.",
        Step.CheckUsb=>"Leave the device connected and unlocked while Windows starts its drivers.",
        _=>"Removal detected. Unlock the device and plug it back into the same USB port now."
    } : State switch
    {
        Phase.Disconnected=>inventory.Devices.Length>1?"Open Devices and select one destination.":"Connect an unlocked iPhone or iPad with a USB data cable.",
        Phase.Detected=>Selected!.Assessment(inventory.Links)+((Selected.CanTryMode || Selected.CanStage) && !CanStart?" · Review advanced USB options in Settings.":""),
        Phase.Compatible=>Source!=null?"The USB Ethernet link is up. Start sharing to configure Windows.":"Choose an available IPv4 source in Network connections.",
        Phase.Initializing when session.LastStep==Step.FindNcm=>"Keep the cable connected. Windows can take up to 40 seconds to bring up NCM.",
        Phase.Sharing=>"Windows sharing is configured. Verify internet access on the device in Diagnostics.",
        Phase.Connected=>"The browser on the USB link loaded an external image. Check other routes are off.",
        Phase.Error or Phase.Recovering=>Session.Describe(session.Error,session.LastStep,session.NativeError),
        Phase.Stopping=>"Waiting for Windows to confirm cleanup.",
        _=>"Keep the device connected while Portlight checks the link."
    };
    Button StartButton()
    {
        var b=ActionButton(session.Busy?"Stop sharing":"Start sharing",()=>Toggle(),true);
        b.IsEnabled=session.Busy && State!=Phase.Stopping || !session.Busy && CanStart;
        b.MinWidth=142; b.Padding=new Thickness(18,12,18,12);
        return b;
    }

    void Dashboard()
    {
        var title=Stack(Text(Status,21,"Ink",true),Hint(Detail));
        Body.Children.Add(PanelBox(Stack(
            Dock(Inset(title,M(right:14)),!CanStart && !session.Busy && Selected?.CanStage==true && profile.Policy!="stage"
                ?ActionButton("Review USB options",()=>Navigate(6),true):StartButton(),Inset(Tile(session.Busy?"\uE774":"\uE8EA",session.Busy,54),M(right:16))),
            Line(),Columns(
                RoutePart("Internet source",Source?.Name??"Unavailable",Source?.Ip?.Ip??"No active IPv4 route",2,"\uE968"),
                RoutePart("USB destination",Selected?.Name??"No device",Target?.Name??"No active NCM link",1,"\uE88E"))),23));
        Body.Children.Add(TrafficPanel(false));
        var details=Stack(Dock(CardTitle("Network details"),Chip(session.Busy?"USB link":"Windows source")),
            Inset(Columns(Pair("IPv4 address",(session.Busy?Target:Source)?.Ip?.ToString()??"—"),
                Pair("Gateway",Show(Source?.Gateways)),Pair("DNS servers",Show(Source?.Dns))),M(top:15)));
        Body.Children.Add(PanelBox(details));
    }
    Button RoutePart(string label,string name,string info,int destination,string glyph)
    {
        var b=ActionButton(label,()=>Navigate(destination));
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        b.Padding=M(10,9,12,9);b.Margin=destination==2?M(right:8):M(left:8);
        var nameBlock=Text(name,15,"Ink",true);
        nameBlock.TextTrimming=TextTrimming.CharacterEllipsis;nameBlock.TextWrapping=TextWrapping.NoWrap;
        b.Content=Dock(Stack(Text(label,12,"Muted"),Inset(nameBlock,M(top:2)),Inset(Text(info,12,"Muted"),M(top:3))),
            Glyph("\uE76C",12,"Muted"),Inset(Glyph(glyph,19),M(2,0,13)));
        return b;
    }
    TextBlock LiveText(Func<string> value,double size=15,string color="Ink")
    {
        var block=Text(value(),size,color,true);
        live.Add(()=>block.Text=value());
        return block;
    }
    Border TrafficPanel(bool expanded)
    {
        var meter=session.Traffic;
        StackPanel Metric(string tag,Func<string> value,string color="Ink") =>
            Stack(Text(tag,13,"Muted"),Inset(LiveText(value,expanded?19:16,color),M(top:4)));
        var metrics=Columns(
            Metric("↓  Received",()=>meter.Graph.Count==0?"—":Bytes(meter.Graph.Last().Receive)+"/s","Accent"),
            Metric("↑  Sent",()=>meter.Graph.Count==0?"—":Bytes(meter.Graph.Last().Send)+"/s","Green"),
            Metric("Total received",()=>Bytes(meter.Rx)),Metric("Total sent",()=>Bytes(meter.Tx)));
        graph=new(meter,B("Border"),B("Accent"),B("Green"),B("Muted")){Height=expanded?185:85,Margin=M(top:20)};
        var timer=Row(Inset(Glyph("\uE916",14,"Muted"),M(right:7)),LiveText(()=>session.Current is {} s?Duration(s.Duration):"00:00:00",13,"Muted"));
        return PanelBox(Stack(Dock(CardTitle("USB traffic"),timer),Inset(metrics,M(top:17)),graph));
    }

    void Devices()
    {
        if(inventory.Devices.Length==0)
        {
            Body.Children.Add(PanelBox(Dock(Stack(CardTitle("No Apple mobile device found"),Hint("Unlock the device and connect it directly with a data cable. Portlight listens for USB changes in the background.")),
                null,Inset(Tile("\uE8EA"),M(right:16)))));
            Body.Children.Add(PanelBox(Stack(CardTitle("What Portlight checks"),Field("USB parent","Present composite device and associated interfaces"),
                Field("CDC-NCM","Active configuration, control endpoints and data pairs"),
                Field("Windows","PnP problem code, driver binding and live network link"))));
            return;
        }
        foreach(var d in inventory.Devices)
        {
            var target=Selection.Target(d,inventory.Links);
            var select=ActionButton(d.Key==chosen?"Selected":"Select device",()=>{chosen=d.Key;Draw();});
            select.IsEnabled=!session.Busy && chosen!=d.Key;
            var panel=Stack(Dock(Stack(CardTitle(d.Name),Hint(d.Assessment(inventory.Links))),select,Inset(Tile("\uE8EA",target!=null),M(right:14))),
                Line(),Field("Hardware",d.Hardware+"   ·   "+d.Key[..8]),Field("Driver",d.Inf+"   ·   PnP "+d.Problem),
                Field("Last attached",arrivals.GetValueOrDefault(d.Key).ToString("g")),
                Field("Model and OS","Unavailable without a trusted metadata service"),
                Field("Control transport",d.Filter?"Existing libusb0 filter":d.WinUsb?"WinUSB candidate":"No compatible binding detected"),
                Field("Active configuration",d.Active?.ToString()??"Descriptor unavailable"),
                Field("Target",target?.Name??"No unambiguous working NCM link"));
            foreach(var c in d.Configs)
                panel.Children.Add(Field($"Configuration {c.Value} · #{c.Index}",Show(c.Interfaces.Select(i=>$"{i.Number:X2}.{i.Alternate}  "+
                    (i.Ncm?"NCM "+(i.InterruptIn?"interrupt IN":"no interrupt")+(c.Paired(i)?" / paired":""):i.Multiplexer?"usbmux":$"{i.Class:X2}/{i.Subclass:X2}/{i.Protocol:X2}")))));
            foreach(var c in d.Children)
                panel.Children.Add(Field($"MI_{c.Number:X2} · {(c.NcmId?"NCM":"USB")}",$"{(c.Service==""?"No driver":c.Service)}   ·   {(c.Started?"Started":"Stopped")}   ·   PnP {c.Problem}   {inventory.Find(c.NetworkId)?.Name}"));
            if(d.AppleFilter) panel.Children.Add(Hint("Apple's lower filter is present. It may limit configuration selection. Advanced changes require consent."));
            Body.Children.Add(PanelBox(panel));
        }
    }

    string ProbeLabel(Link l) => probes.TryGetValue(l.Id,out var p) ? (p.Https?"HTTPS reached":"HTTPS failed")+(p.Fresh?"":" · stale"):"Untested";
    void Connections()
    {
        var automatic=new CheckBox{Content="Automatically select the best available internet connection",IsChecked=profile.Source==null,IsEnabled=!session.Busy};
        automatic.Click+=(_,_)=>{
            profile=profile with {Source=automatic.IsChecked==true?null:Source?.Id,Auto=false};Draw();
        };
        Body.Children.Add(PanelBox(Stack(automatic,Hint("Active sessions stay on the chosen adapter. Changing source requires a new start.")),15));
        if(profile.Source!=null && Source==null) Body.Children.Add(PanelBox(Text("Your pinned adapter has no route. Choose another source or turn on automatic selection.",14,"Warning")));
        var list=inventory.Links.OrderByDescending(l=>l.Id==Source?.Id).ThenByDescending(l=>l.Routed).ThenByDescending(l=>l.Up).ThenBy(l=>l.Name);
        var more=Stack();
        foreach(var l in list)
        {
            bool active=Source?.Id==l.Id;
            var select=ActionButton(active && profile.Source!=null?"Pinned":"Use source",()=>{profile=profile with{Source=l.Id,Auto=false};Draw();},!active);
            select.IsEnabled=!session.Busy && l.Routed && !inventory.IsDevice(l.Id) && profile.Source!=l.Id;
            var test=ActionButton(probing?"Testing…":"Test",()=>_=Test(l));
            test.IsEnabled=l.Routed && !probing && !inventory.IsDevice(l.Id);
            var panel=Stack(Dock(Stack(CardTitle(l.Name),Hint(l.Description)),Row(Inset(test,M(right:8)),select)),
                Inset(Row(Chip(active?"Selected":l.Up?"Up":"Offline",l.Up),Inset(Chip(l.Kind),M(left:6)),Inset(Chip(ProbeLabel(l)),M(left:6))),M(top:12)),
                Field("IPv4",Show(l.V4.Select(a=>a.ToString()))),Field("IPv6",Show(l.V6)),Field("Gateway",Show(l.Gateways)),Field("DNS",Show(l.Dns)),
                Field("Default route",l.Routed?$"IPv4 metric {l.Metric}":"No active IPv4 route"));
            (l.Routed?Body:more).Children.Add(PanelBox(panel));
        }
        if(more.Children.Count>0) Body.Children.Add(new Expander{Header=$"Other interfaces ({more.Children.Count})",Foreground=B("Ink"),Content=Inset(more,M(top:12))});
    }

    StackPanel Checks()
    {
        var p=Source==null?null:probes.GetValueOrDefault(Source.Id);
        string Result(bool? ok)=>ok==null?"Not tested":(ok.Value?"Passed":"No reply")+(p?.Fresh==true?"":" · stale");
        return Stack(CardTitle("Connection checks"),
            Field("USB device",Selected==null?"Not selected":Selected.Started?"Started":"Not started"),
            Field("NCM link",Target?.Name??"Unavailable"),
            Field("Private IPv4",Target?.Ip?.ToString()??"Not configured"),
            Field("DHCP",session.Target==null?"Inactive":peer==null?"No active peer yet · lease unconfirmed":"Peer "+peer+" active · lease unconfirmed"),
            Field("Source route",Source?.Routed==true?"Available":"No IPv4 default route"),
            Field("Gateway response",Result(p?.Gateway)),Field("Source DNS",Result(p?.Dns)),Field("Source HTTPS",Result(p?.Https)),
            Field("Device internet",session.Verified?.ToLocalTime().ToString("T")??"Unverified · run a device test"),
            Field("Packets in / out",Target==null?"—":$"{Target.PacketsIn:N0}  /  {Target.PacketsOut:N0}  ·  adapter totals"));
    }
    void MonitorPage()
    {
        Body.Children.Add(PanelBox(Dock(Stack(CardTitle(Status),Hint(Detail)),StartButton()),17));
        Body.Children.Add(TrafficPanel(true));
        Body.Children.Add(PanelBox(Checks()));
    }
    void Diagnostics()
    {
        var test=ActionButton(probing?"Testing…":"Test source",()=>{if(Source is {} l) _=Test(l);},true);
        test.IsEnabled=!probing && Source!=null;
        var deviceTest=ActionButton(phone==null?"Test device":"Cancel test",BeginTest);
        deviceTest.IsEnabled=session.State==Phase.Sharing;
        Body.Children.Add(DoctorPanel());
        Body.Children.Add(PanelBox(Stack(Dock(CardTitle("Connectivity tests"),Row(test,Inset(deviceTest,M(left:8)))),
            Hint("Source tests use the adapter’s DNS resolver, gateway and Microsoft HTTPS. Device tests require active sharing and Safari."),
            phoneMessage==null?new TextBlock {Visibility=Visibility.Collapsed}:Inset(Text(phoneMessage,15,"Accent",true),M(top:12)))));
        Body.Children.Add(PanelBox(Checks()));
        Body.Children.Add(PanelBox(Stack(Dock(CardTitle("System integrity"),ActionButton("Export report",Export)),
            Field("Windows sharing",WindowsSharing.Available?"COM registered · permissions checked on start":"Missing or disabled. Check SharedAccess."),
            Field("Recovery journal",session.Busy?"Session in progress":pending?"Recovery needed":"No pending changes"),
            Field("USB inspection",Selected?.Assessment(inventory.Links)??"Unlock and connect a device with a USB data cable."),
            Field("Latest session",history.Count==0?"None":history[0].Outcome),
            Hint("Reports omit serial numbers, device and adapter names, addresses, GUIDs and local history."))));
    }
    async void BeginTest()
    {
        if(phone!=null){phone.Cancel();return;}
        if(Target?.Ip is not {} ip || !Ask("Turn off Wi-Fi and cellular data on the device. Portlight will listen on the USB IP for two minutes. Safari will fetch a Microsoft icon. No firewall rule will be added.")) return;
        phone=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        try
        {
            if(await PhoneTest.Run(ip,url=>{phoneMessage="Open "+url+" in Safari on the USB device.";Draw();},phone.Token))
            {
                phoneMessage="Device browser check passed. Keep other routes off to isolate USB.";
                session.Confirm();
            }
        }
        catch(OperationCanceledException) { phoneMessage="Device test ended without confirmation."; }
        catch { phoneMessage="Could not open a listener. Check the USB address and firewall policy."; }
        finally {phone.Dispose();phone=null;Draw();}
    }
    void Export()
    {
        var dialog=new SaveFileDialog{Filter="JSON report|*.json",FileName="Portlight-diagnostics.json"};
        if(dialog.ShowDialog(this)!=true)return;
        try { Storage.Atomic(dialog.FileName,Storage.Report(inventory,probes,State,session.Error,pending,history.FirstOrDefault())); }
        catch { Info("The report could not be saved. Choose a writable folder."); }
    }
    async void Recover()
    {
        if(!Ask("Restore the recorded Windows session? Only changes matching the Portlight journal will be reverted."))return;
        var code=await Elevation.Restore();
        Info(code==Code.Ok?"Recovery complete.":Fault.Describe(code));
        await Refresh();
    }
}
