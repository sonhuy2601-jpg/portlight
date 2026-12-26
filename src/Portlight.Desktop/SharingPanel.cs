// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Diagnostics;
using System.Windows.Controls;
using Portlight.Core;
using Portlight.Windows;

namespace Portlight.Desktop;

public partial class Shell
{
    bool checkingSharing;
    Code? sharingCheck;
    readonly Dictionary<Guid,int> checkedRoles=[];

    Border SharingPanel()
    {
        var result=sharingCheck ?? (session.Error==Code.SharingBusy ? Code.SharingBusy : (Code?)null);
        var roles=sharingCheck.HasValue?checkedRoles:session.SharedRoles;
        bool previous=history.FirstOrDefault()?.Reason==Code.SharingBusy;
        var inspect=ActionButton(checkingSharing?"Checking…":"Check sharing",CheckSharing,true);
        inspect.IsEnabled=!checkingSharing;
        string title=checkingSharing?"Checking Windows sharing…":result switch
        {
            Code.SharingBusy=>"Windows Internet Connection Sharing is in use",
            Code.Ok=>"No active Windows sharing detected",
            null when previous=>"Windows sharing blocked the last attempt",
            _=>"Windows Internet Connection Sharing"
        };
        var box=Stack(Dock(Inset(CardTitle(title),M(right:10)),inspect));
        if(!checkingSharing && result==Code.Ok)
            box.Children.Add(Hint("No changes made. Return to Dashboard and start sharing when ready."));
        else if(!checkingSharing && result is not (null or Code.SharingBusy))
            box.Children.Add(Hint(Fault.Describe(result.Value)));
        else
        {
            box.Children.Add(Hint("Check sharing requests administrator access to read the current Windows sharing roles. It makes no changes."));
            if (!checkingSharing && result==Code.SharingBusy)
            {
                foreach(var pair in roles.OrderBy(x=>x.Value))
                {
                    var name=inventory.Find(pair.Key)?.Name??"Adapter unavailable in current inventory";
                    box.Children.Add(Field(pair.Value==0?"Shared source":"Shared with",name));
                }
            }
            if (!checkingSharing && (result==Code.SharingBusy || previous))
            {
                box.Children.Add(Hint("If no one needs the current share, turn off Mobile hotspot. If it is already off, review the shared source under Properties → Sharing. Then check again."));
                box.Children.Add(Inset(Row(ActionButton("Mobile hotspot",()=>OpenSharingSettings(true)),
                    Inset(ActionButton("Network connections",()=>OpenSharingSettings(false)),M(left:10))),M(top:14)));
            }
        }
        return PanelBox(box,17);
    }

    async void CheckSharing()
    {
        if (session.Busy || checkingSharing || closing || pending) return;
        checkingSharing=true;
        checkedRoles.Clear();
        Draw();
        try
        {
            sharingCheck=await Elevation.InspectSharing(n=>{
                if(n.Shared is Guid id && n.Role is int role) checkedRoles[id]=role;
            },lifetime.Token);
        }
        catch { sharingCheck=Code.WorkerLost; }
        finally
        {
            checkingSharing=false;
            if(!closing) Draw();
        }
    }

    void OpenSharingSettings(bool hotspot)
    {
        try
        {
            var link=hotspot?"ms-settings:network-mobilehotspot":Path.Combine(Environment.SystemDirectory,"ncpa.cpl");
            using var process=Process.Start(new ProcessStartInfo(link){UseShellExecute=true});
        }
        catch { Info("Open Network & internet in Windows Settings or press Win + R and enter ncpa.cpl."); }
    }
}
