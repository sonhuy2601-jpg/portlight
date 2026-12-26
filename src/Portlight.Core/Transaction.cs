// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

namespace Portlight.Core;

public record Setting(string Name, int Type, string? Data);
public record Binding(string Instance, string Driver, string Inf, Setting[] Settings, string[] Services);
public record Baseline(bool Dhcp, string[] Addresses, string[] Gateways, string Dns);
public record Journal(int Version, DateTimeOffset Started, Binding Device, Dictionary<Guid,int> Sharing,
    Guid Source, Guid Target, Baseline? Network = null, Address? Scope = null, int? ArmedIndex = null,
    bool PublicIntent = false, bool PrivateIntent = false, Setting[]? Changes = null);

public interface ISharing
{
    Dictionary<Guid,int> Roles();
    void Set(Guid id, int? role);
    Baseline Inspect(Guid id);
    void RestoreIp(Guid id, Baseline before, Address scope);
    Address Scope(Guid target);
}

public interface ILedger
{
    Journal? Read();
    void Commit(Journal journal);
    void Clear();
}

public interface IUsbSettings
{
    Setting Read(Binding binding, string name);
    void Write(Binding binding, Setting value);
}

// There is one machine-wide ICS owner. A journal is durable before a side effect can occur.
public sealed class Transaction(ISharing sharing, ILedger ledger, IUsbSettings usb)
{
    public IReadOnlyDictionary<Guid,int>? Conflict {get;private set;}
    Dictionary<Guid,int> RequireIdle()
    {
        var roles=sharing.Roles();
        if(roles.Count==0) return roles;
        Conflict=new Dictionary<Guid,int>(roles);
        throw new Fault(Code.SharingBusy);
    }
    public void Begin(Binding binding, Guid source)
    {
        if (ledger.Read() != null) throw new Fault(Code.Restore);
        var before = RequireIdle();
        ledger.Commit(new(1, DateTimeOffset.UtcNow, binding,before,source,Guid.Empty));
    }

    static Setting Armed(int index) => new("OriginalConfigurationValue",4,index.ToString(System.Globalization.CultureInfo.InvariantCulture));

    void Change(Setting value)
    {
        var j = ledger.Read() ?? throw new Fault(Code.Restore);
        var previous = j.Device.Settings.Single(x=>x.Name==value.Name);
        if (j.PublicIntent || usb.Read(j.Device,value.Name)!=previous || previous.Type!=-1 && previous.Type!=value.Type)
            throw new Fault(Code.Control);
        if (previous==value) return;
        ledger.Commit(j with { Changes=[..j.Changes??[],value] });
        usb.Write(j.Device,value);
        if (usb.Read(j.Device,value.Name)!=value) throw new Fault(Code.Verify);
    }

    public void Stage(int initialIndex)
    {
        if (initialIndex is <0 or >31) throw new Fault(Code.Control);
        var j=ledger.Read() ?? throw new Fault(Code.Restore);
        var lower=j.Device.Settings.Single(x=>x.Name=="LowerFilters");
        if (lower is {Type:7,Data:not null})
        {
            var list=System.Text.Json.JsonSerializer.Deserialize<string[]>(lower.Data)!;
            var retained=list.Where(x=>!x.Equals("AppleLowerFilter",StringComparison.OrdinalIgnoreCase)).ToArray();
            if(retained.Length!=list.Length)
                Change(new("LowerFilters",7,System.Text.Json.JsonSerializer.Serialize(retained)));
        }
        else if(lower.Type!=-1) throw new Fault(Code.Control);
        Change(new("EnumeratorClass",3,System.Text.Json.JsonSerializer.Serialize(new byte[]{2,0,0})));
        Arm(initialIndex);
    }

    public void Arm(int index)
    {
        var j = ledger.Read() ?? throw new Fault(Code.Restore);
        if (index is < 0 or > 31 || j.ArmedIndex != null || j.PublicIntent) throw new Fault(Code.Control);
        var original = j.Device.Settings.Single(x => x.Name == "OriginalConfigurationValue");
        var current = usb.Read(j.Device,"OriginalConfigurationValue");
        bool appleFilter = j.Device.Settings.SingleOrDefault(x => x.Name == "LowerFilters") is { Type: 7, Data: string lf }
            && lf.Contains("AppleLowerFilter",StringComparison.OrdinalIgnoreCase);
        if (original.Type is not (4 or -1) || current.Type is not (4 or -1) || (current != original && !appleFilter))
            throw new Fault(Code.Control);
        ledger.Commit(j with { ArmedIndex = index });
        usb.Write(j.Device,Armed(index));
        if (usb.Read(j.Device,"OriginalConfigurationValue") != Armed(index)) throw new Fault(Code.Verify);
    }

    public void Disarm()
    {
        var j = ledger.Read() ?? throw new Fault(Code.Restore);
        if (j.ArmedIndex is not int index) return;
        var original = j.Device.Settings.Single(x => x.Name == "OriginalConfigurationValue");
        var now = usb.Read(j.Device,"OriginalConfigurationValue");
        if (now != original)
        {
            if (now != Armed(index)) throw new Fault(Code.Restore);
            usb.Write(j.Device,original);
            if (usb.Read(j.Device,"OriginalConfigurationValue") != original) throw new Fault(Code.Restore);
        }
        ledger.Commit(j with { ArmedIndex = null });
    }

    public void ResetUsb()
    {
        var j=ledger.Read() ?? throw new Fault(Code.Restore);
        bool failed=false;
        try { Disarm(); } catch { failed=true; }
        foreach (var change in (j.Changes??[]).Reverse())
        {
            try
            {
                var original=j.Device.Settings.Single(x=>x.Name==change.Name);
                var current=usb.Read(j.Device,change.Name);
                if(current==original) continue;
                if(current!=change) throw new Fault(Code.Restore);
                usb.Write(j.Device,original);
                if(usb.Read(j.Device,change.Name)!=original) failed=true;
            }
            catch { failed=true; }
        }
        if(failed) throw new Fault(Code.Restore);
        ledger.Commit(j with {ArmedIndex=null,Changes=null});
    }

    public void Enable(Guid target)
    {
        var j = ledger.Read() ?? throw new Fault(Code.Restore);
        if (j.ArmedIndex != null || j.Changes != null || target == Guid.Empty || target == j.Source || j.PublicIntent)
            throw new Fault(Code.WrongTarget);
        var before = sharing.Inspect(target);
        if (!before.Dhcp || before.Dns.Length > 0 || before.Gateways.Length > 0 || before.Addresses.Length > 0)
            throw new Fault(Code.StaticIp);
        var scope = sharing.Scope(target);
        RequireIdle();
        j = j with { Target=target, Network=before, Scope=scope, PublicIntent=true };
        ledger.Commit(j);
        sharing.Set(j.Source,0);
        var roles = sharing.Roles();
        if (roles.Count != 1 || roles.GetValueOrDefault(j.Source,-1) != 0) throw new Fault(Code.Verify);
        ledger.Commit(j with {PrivateIntent=true});
        sharing.Set(target,1);
        Verify(j.Source,target);
    }

    public void Verify(Guid source,Guid target)
    {
        var roles = sharing.Roles();
        if (roles.Count != 2 || roles.GetValueOrDefault(source,-1) != 0 || roles.GetValueOrDefault(target,-1) != 1)
            throw new Fault(Code.Verify);
    }

    public bool CanClearOrphanJournal(Func<Guid, bool> targetPresent) =>
        ledger.Read() is { Version: 1, Sharing.Count: 0, ArmedIndex: null, Changes: null } j &&
        j.Target != Guid.Empty &&
        sharing.Roles().Count == 0 &&
        !targetPresent(j.Target);

    public void ClearOrphanJournal(Func<Guid, bool> targetPresent, Action<Guid, Baseline> resetBaseline)
    {
        var j = ledger.Read() ?? throw new Fault(Code.Restore);
        if (j.Version != 1 || j.Sharing.Count != 0 || j.ArmedIndex != null || j.Changes != null ||
            j.Target == Guid.Empty || sharing.Roles().Count != 0 || targetPresent(j.Target))
            throw new Fault(Code.Restore);
        if (j.PrivateIntent && j.Network != null) resetBaseline(j.Target, j.Network);
        ledger.Clear();
        if (ledger.Read() != null) throw new Fault(Code.Restore);
    }

    public void Restore()
    {
        var j = ledger.Read();
        if (j == null) return;
        if (j.Version != 1 || j.Sharing.Count != 0) throw new Fault(Code.Restore);
        if (j.ArmedIndex != null || j.Changes != null) ResetUsb();
        if (j.PublicIntent)
        {
            var roles = sharing.Roles();
            if (roles.Any(x=> !(x.Key == j.Source && x.Value == 0 || j.PrivateIntent && x.Key == j.Target && x.Value == 1)))
                throw new Fault(Code.Restore);
            if (roles.ContainsKey(j.Target)) sharing.Set(j.Target,null);
            if (sharing.Roles().GetValueOrDefault(j.Source,-1) == 0) sharing.Set(j.Source,null);
            if (sharing.Roles().Count != 0) throw new Fault(Code.Restore);
            if (j.PrivateIntent) sharing.RestoreIp(j.Target,j.Network!,j.Scope!);
        }
        ledger.Clear();
        if (ledger.Read() != null) throw new Fault(Code.Restore);
    }
}
