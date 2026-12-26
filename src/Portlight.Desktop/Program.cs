// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Windows;
using System.Windows.Threading;
using Portlight.Windows;
using Portlight.Core;

namespace Portlight.Desktop;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length!=0) return Broker.Run(args);
        using var mutex=new Mutex(true,@"Local\Portlight.68ADEB66.UI",out var first);
        using var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Portlight.68ADEB66.Wake");
        if(!first) { wake.Set(); return 0; }
        using var close=new EventWaitHandle(false,EventResetMode.ManualReset,Broker.CloseName);
        var app=new Application();
        var store=new Storage(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Portlight"));
        var window=new Shell(new Discovery(),new Elevation(),store);
        var activate=ThreadPool.RegisterWaitForSingleObject(wake,(_,_)=>window.Dispatcher.BeginInvoke(window.Reveal),null,-1,false);
        var shutdown=ThreadPool.RegisterWaitForSingleObject(close,(_,_)=>window.Dispatcher.BeginInvoke(window.Close),null,-1,true);
        try { return app.Run(window); }
        finally { activate.Unregister(null); shutdown.Unregister(null); mutex.ReleaseMutex(); }
    }
}

