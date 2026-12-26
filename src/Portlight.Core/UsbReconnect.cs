// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

namespace Portlight.Core;

// Never treat a failed descriptor read as a physical unplug. Check the present
// instance list first, then wait for the same parent and its children to settle.
public sealed class UsbReconnect(Device previous)
{
    public Step Phase { get; private set; } = Step.Unplug;
    public Code Failure { get; private set; } = Code.UnplugTimeout;

    public void ObservePresence(bool present)
    {
        if (Phase != Step.Unplug || present) return;
        Phase = Step.Replug;
        Failure = Code.ReplugTimeout;
    }

    public (Device Phone, Link? Ready)? Inspect(Inventory snapshot)
    {
        if (Phase == Step.Unplug) return null;
        var phone = snapshot.Devices.SingleOrDefault(d => d.Key == previous.Key);
        if (phone == null)
        {
            Phase = Step.Replug;
            Failure = Code.ReplugTimeout;
            return null;
        }
        Phase = Step.CheckUsb;
        if (!SameDriver(previous,phone)) Failure = Code.BindingChanged;
        else if (!phone.Started || phone.Problem != 0) Failure = Code.UsbNotReady;
        else if (phone.Current == null) Failure = Code.UsbLayout;
        else if (Selection.Target(phone,snapshot.Links) is Link ready) return (phone,ready);
        else if (phone.ExposesNcm) Failure = MissingLink(phone);
        else if (phone.AppleFilter) Failure = Code.FilterActive;
        else if (!phone.CanTryMode) Failure = Code.Control;
        else return (phone,null);
        return null;
    }

    public static bool SameDriver(Device baseline,Device next) =>
        baseline.Driver.Equals(next.Driver,StringComparison.OrdinalIgnoreCase) &&
        baseline.Inf.Equals(next.Inf,StringComparison.OrdinalIgnoreCase);

    // The initial mode can already be accessible with the installed driver.
    // In that case a mode request doesn't need a staged replug first.
    public static bool CanUseCurrentMux(Device phone) =>
        phone.CanTryMode && phone.MuxReady && !phone.ExposesNcm;

    public static Code MissingLink(Device? phone)
    {
        if (phone == null) return Code.Unavailable;
        if (!phone.Started || phone.Problem != 0) return Code.UsbNotReady;
        if (phone.Current == null) return Code.UsbLayout;
        if (!phone.ExposesNcm) return Code.NoNcmDescriptor;
        if (!phone.Current.Interfaces.Any(f => f.Ncm)) return Code.InactiveNcm;
        return phone.Children.Any(c => c.Started && c.Problem == 0 && c.NetworkId != null &&
            phone.Current.Interfaces.Any(f => f.Ncm && f.InterruptIn && f.Number == c.Number))
            ? Code.NcmLink : Code.NcmDriver;
    }
}
