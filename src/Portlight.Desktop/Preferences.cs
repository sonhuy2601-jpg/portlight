// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Portlight.Core;

namespace Portlight.Desktop;

public partial class Shell
{
    void History()
    {
        var query=new TextBox {Text=search};
        AutomationProperties.SetName(query,"Search local history");
        var view=Stack();
        void Results()
        {
            view.Children.Clear();
            var rows=history.Where(h=>($"{h.Device} {h.Source} {h.Reason} {Fault.Describe(h.Reason??Code.Unknown)}").Contains(search,StringComparison.CurrentCultureIgnoreCase)).ToList();
            view.Children.Add(Inset(Text($"{rows.Count} sessions    •    {Bytes(rows.Sum(x=>(double)x.Rx+x.Tx))} transferred",13,"Muted"),M(1,12,0,16)));
            foreach(var row in rows)
                view.Children.Add(PanelBox(Stack(Dock(CardTitle(row.Device),Chip(Duration(row.Duration))),Hint(row.Source),
                    Field("Started",row.Start.ToLocalTime().ToString("g")),Field("Ended",row.End?.ToLocalTime().ToString("g")??"Unknown"),
                    Field("Received / sent",Bytes(row.Rx)+"  /  "+Bytes(row.Tx)),Field("Outcome",row.Outcome))));
            if(rows.Count==0) view.Children.Add(PanelBox(Stack(CardTitle("No matching sessions"),Hint("Completed sharing attempts appear here. Only the last 500 are kept."))));
        }
        query.TextChanged+=(_,_)=>{search=query.Text;Results();};
        var clear=ActionButton("Clear history",()=>{
            if(Ask("Permanently clear local session history?"))
            {
                history.Clear();storage.Save("history.json",history);
                if(!session.Busy) storage.ClearCurrent();
                Results();
            }
        });
        clear.IsEnabled=!session.Busy && history.Count>0;
        Body.Children.Add(Dock(Inset(query,M(right:10)),clear));
        Body.Children.Add(view);Results();
    }
    CheckBox Option(string title,bool initial,Action<bool> change)
    {
        var check=new CheckBox{Content=title,IsChecked=initial};
        check.Click+=(_,_)=>change(check.IsChecked==true);
        return check;
    }
    Profile? draft;
    void Settings()
    {
        var p=draft??profile;
        var name=new TextBox{Text=p.Name,MaxLength=50};
        AutomationProperties.SetName(name,"Profile name");
        var auto=Option("Auto-connect this device and source when a working NCM link appears",p.Auto,_=>{});
        var tests=Option("Check the source every minute using its DNS, gateway and Microsoft HTTPS",p.Probes,_=>{});
        var retry=new Slider{Minimum=0,Maximum=4,Value=p.Retries,TickFrequency=1,IsSnapToTickEnabled=true,Width=135};
        AutomationProperties.SetName(retry,"Automatic reconnect attempts");
        var count=Text(p.Retries.ToString(),14,"Accent",true);
        retry.ValueChanged+=(_,_)=>count.Text=retry.Value.ToString("0");
        var mode=Option("Allow a USB mode request over an existing compatible driver",p.Policy!="existing",_=>{});
        var stage=Option("Allow temporary Apple filter and USB configuration changes",p.Policy=="stage",_=>{});
        stage.IsEnabled=mode.IsChecked==true;
        mode.Click+=(_,_)=>{stage.IsEnabled=mode.IsChecked==true;if(!stage.IsEnabled)stage.IsChecked=false;};
        void KeepDraft() => draft=new(name.Text,profile.Device,profile.Source,auto.IsChecked==true,(int)retry.Value,
            tests.IsChecked==true,mode.IsChecked!=true?"existing":stage.IsChecked==true?"stage":"switch");
        name.TextChanged+=(_,_)=>KeepDraft();
        retry.ValueChanged+=(_,_)=>KeepDraft();
        foreach(var box in new[]{mode,stage,auto,tests}) box.Click+=(_,_)=>KeepDraft();
        var save=ActionButton("Save profile",()=>{
            if(string.IsNullOrWhiteSpace(name.Text)) {Info("Enter a profile name.");return;}
            if(auto.IsChecked==true && (Selected==null || Source==null)){Info("Select a device and available network before enabling automatic sharing.");return;}
            if(stage.IsChecked==true && !Ask("This option allows temporary changes to AppleLowerFilter, CDC grouping and the device configuration index. Close sync and backup software first. Reconnect when asked and after stopping."))return;
            var updated=new Profile(name.Text.Trim(),Selected?.Key,auto.IsChecked==true?Source?.Id:profile.Source,auto.IsChecked==true,
                (int)retry.Value,tests.IsChecked==true,mode.IsChecked!=true?"existing":stage.IsChecked==true?"stage":"switch");
            var changes=prefs with {Profiles=[updated,..(prefs.Profiles??[]).Where(x=>!x.Name.Equals(updated.Name,StringComparison.OrdinalIgnoreCase))]};
            if(!storage.Save("settings.json",changes)) { Info(Fault.Describe(Code.SettingsIo));return; }
            profile=updated; prefs=changes; draft=null;
            Draw();QueueRefresh();Info("Profile saved. Return to Dashboard to start sharing.");
        },true);
        var editor=Stack(CardTitle("Connection profile"),Hint("Save the current device and network selection. Automatic starts pin both and still require UAC."),
            Inset(name,M(top:13)),Field("Device",Selected?.Name??"No device selected"),Field("Internet source",profile.Source==null?"Automatic":Source?.Name??"Pinned source offline"),
            Field("DNS","Windows ICS proxy · existing upstream DNS preserved"),auto,tests,
            Inset(Dock(Text("Reconnect attempts"),Row(retry,Inset(count,M(left:10)))),M(top:10)),Line(),CardTitle("Advanced USB initialization"),
            Hint("These options can interrupt USB sync. The second option requires separate approval at start."),mode,stage,
            Inset(Dock(Text("Changes apply when you save.",13,"Muted"),save),M(top:16)));
        editor.IsEnabled=!session.Busy;
        Body.Children.Add(PanelBox(editor));
        if(prefs.Profiles is {Length:>0} profiles)
        {
            var saved=Stack(CardTitle("Saved profiles"));
            foreach(var savedProfile in profiles)
            {
                var select=ActionButton("Use",()=>{draft=null;profile=savedProfile;if(savedProfile.Device!=null && inventory.Devices.Any(d=>d.Key==savedProfile.Device))chosen=savedProfile.Device; Draw();});
                var delete=ActionButton("Remove",()=>{
                    draft=null;
                    prefs=prefs with{Profiles=profiles.Where(x=>x!=savedProfile).ToArray()};
                    if(profile.Name==savedProfile.Name) profile=new("Default",null,null,false,2,false,"existing");
                    Save();Draw();
                });
                saved.Children.Add(Inset(Dock(Text(savedProfile.Name+(savedProfile.Auto?"   ·   Auto":"")),Row(select,Inset(delete,M(left:8)))),M(top:11)));
            }
            saved.IsEnabled=!session.Busy;
            Body.Children.Add(PanelBox(saved));
        }
        Body.Children.Add(PanelBox(Stack(CardTitle("Desktop"),
            Option("Dark theme",prefs.Theme=="Dark",on=>{prefs=prefs with{Theme=on?"Dark":"Light"};Save();SetTheme();Navigate(page);}),
            Option("Minimize to the system tray",prefs.Tray,on=>{prefs=prefs with{Tray=on};Save();}),
            Option("Notify me about USB arrivals and removals",prefs.Notifications,on=>{prefs=prefs with{Notifications=on};Save();}))));
    }
    void About()
    {
        Body.Children.Add(PanelBox(Stack(Dock(Stack(CardTitle("Portlight 0.9.5"),Hint("Windows desktop preview   •   MIT license")),Chip("Preview"),Inset(Tile("\uE71B"),M(right:14))),
            Line(),Text("Portlight shares a Windows IPv4 route with one compatible Apple USB Ethernet interface. Device and OS compatibility depend on the USB configuration and the installed drivers."),
            Field("Runtime",System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription),
            Field("Windows",Environment.OSVersion.Version.ToString()+"   ·   "+System.Runtime.InteropServices.RuntimeInformation.OSArchitecture),
            Field("Privacy","Local history and settings. No telemetry."),
            Field("Shortcuts","F5 refreshes devices. Ctrl + Enter starts or stops sharing."))));
        Body.Children.Add(PanelBox(Stack(CardTitle("Compatibility and safety"),Hint("Start with an existing CDC-NCM link. USB initialization is experimental. No iPhone, iPad or OS combination has been certified for this build."),
            Line(),Text("Based on research by Florian Le Minoux, the usbmuxd project and Baksa’s original Windows experiment."))));
    }
}
