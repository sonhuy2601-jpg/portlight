// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using Portlight.Core;

namespace Portlight.Windows;

// All callbacks are delivered on the caller's synchronization context.
public sealed class Coordinator(ILease lease,Func<Inventory> snapshot,Storage storage)
{
    public Dictionary<Guid,int> SharedRoles { get; } = [];
    public Step LastStep {get;private set;}
    public int? NativeError {get;private set;}
    public Phase State {get;private set;}=Phase.Disconnected;
    public Code Error {get;private set;}
    public Guid? Target {get;private set;}
    public bool Replug {get;private set;}
    public bool Busy => stop!=null;
    public Meter Traffic {get;private set;}=new();
    public Session? Current {get;private set;}
    public DateTimeOffset? Verified {get;private set;}
    public string? DeviceKey {get;private set;}
    public Guid? Source {get;private set;}
    public event Action? Changed;
    public event Action<Session>? Finished;
    CancellationTokenSource? stop;

    void Move(Phase state, Code error=Code.Ok)
    {
        if(State==state && error==Error) return;
        State=state; Error=error;
        storage.Log("session",state,error);
        Changed?.Invoke();
    }
    public void Confirm()
    {
        if (State!=Phase.Sharing) return;
        Verified=DateTimeOffset.UtcNow;
        Move(Phase.Connected);
    }
    public void Stop()
    {
        if (stop==null) return;
        stop.Cancel();
        Move(Phase.Stopping);
    }
    public async Task Run(Device device,Link source,Profile profile)
    {
        if(Busy) return;
        using var cts = new CancellationTokenSource();
        stop=cts; DeviceKey=device.Key; Source=source.Id;
        SharedRoles.Clear(); LastStep=Step.Start; NativeError=null;
        Traffic=new();
        Current=new(DateTimeOffset.UtcNow, device.Name, source.Name);
        Code result=Code.Unknown;
        try
        {
            if (!storage.Save("current.json",Current)) throw new Fault(Code.Unknown);
            for(int pass=0; ;pass++)
            {
                cts.Token.ThrowIfCancellationRequested();
                var inventory=snapshot();
                if (!inventory.Devices.Any(x=>x.Key==device.Key)) result=Code.Unavailable;
                else if(inventory.Find(source.Id)?.Routed!=true) result=Code.NoSource;
                else
                {
                    LastStep=Step.Elevation;
                    Move(Phase.Initializing);
                    result=await lease.Share(device.Key,source.Id,profile.Policy,notice=>
                    {
                        if(cts.IsCancellationRequested) return;
                        if(notice.Shared is Guid adapter && notice.Role is int role){SharedRoles[adapter]=role; return;}
                        if(notice.NativeError is int native){NativeError=native;return;}
                        if(notice.At is Step step)
                        {
                            bool changed=LastStep!=step;
                            LastStep=step;
                            if(!notice.Replug)
                            {
                                if (changed && step==Step.FindNcm) Changed?.Invoke();
                                return;
                            }
                            if (changed && Replug) Changed?.Invoke();
                        }
                        Target=notice.Adapter;
                        if (Replug!=notice.Replug) { Replug=notice.Replug; Changed?.Invoke(); }
                        if (Verified.HasValue && DateTimeOffset.UtcNow-Verified.Value>TimeSpan.FromMinutes(2)) Verified=null;
                        Move(notice.Phase==Phase.Sharing && Verified!=null ? Phase.Connected : notice.Phase);
                    },cts.Token);
                }
                Target=null; Verified=null; Replug=false; Traffic.Pause();
                if (cts.IsCancellationRequested && result!=Code.Restore) result=Code.Cancelled;
                var delay=Retry.Delay(result,pass,profile.Retries);
                if(delay==null || profile.Policy!="existing" && Selection.Target(device,inventory.Links)==null) break;
                Move(Phase.Recovering,result);
                await Task.Delay(delay.Value,cts.Token);
            }
        }
        catch (OperationCanceledException) { result=Code.Cancelled; }
        catch (Fault f) { result=f.Code; }
        catch { result=Code.Unknown; }
        finally
        {
            if(result==Code.Restore) LastStep=Step.Rollback;
            var ended=Current with {LastStep=LastStep,NativeError=NativeError,End=DateTimeOffset.UtcNow,Reason=result,Rx=Traffic.Rx,Tx=Traffic.Tx};
            Current=null; stop=null; Target=null; DeviceKey=null; Source=null; Verified=null; Replug=false;
            Finished?.Invoke(ended);
            Move(result is Code.Cancelled or Code.Ok ? Phase.Disconnected : Phase.Error,result);
        }
    }
}
