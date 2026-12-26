// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using Portlight.Windows;

public static class Live
{
    public static void Run(bool probe)
    {
        var d = new Discovery().Read();
        Console.WriteLine($"Host {Environment.OSVersion.Version}, {d.Devices.Length} Apple USB candidates, {d.Links.Length} interfaces");
        foreach (var l in d.Links)
        {
            if(l.Routed) Console.WriteLine($"{l.Kind} · up={l.Up}, routed={l.Routed}, metric={l.Metric}, neighbor={Network.Peer(l)!=null}");
            if (probe && l.Routed)
                Console.WriteLine(Network.Check(l, CancellationToken.None).GetAwaiter().GetResult());
        }
        try { Console.WriteLine($"Pending={MachineLedger.Pending}, shared roles={new WindowsSharing().Roles().Count}"); } catch (Portlight.Core.Fault ex) when (ex.Code==Portlight.Core.Code.IcsUnavailable) { Console.WriteLine("SKIP privileged role inventory · ICS unavailable to this token"); }
    }
}

