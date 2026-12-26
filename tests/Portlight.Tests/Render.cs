// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Portlight.Core;
using Portlight.Windows;
using Portlight.Desktop;

public static class Render
{
    public static void Run(string folder,bool conflict=false)
    {
        Directory.CreateDirectory(folder);
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        foreach(string mode in new[]{"Light","Dark"})
        {
            var store=new Storage(Path.Combine(folder,"temp"));
            store.Save("settings.json",new Preferences(mode,false,false));
            if(conflict)
            {
                var now=DateTimeOffset.Now;
                store.Save("history.json",new[]{new Session(now,"iPhone","Ethernet",End:now,Reason:Code.SharingBusy)});
            }
            var shell=new Shell(conflict?new EmptyDiscovery():new Discovery(),new NoLease(),store) {ShowInTaskbar=false,ShowActivated=false,Left=-1900,Top=-1900,
                WindowStartupLocation=WindowStartupLocation.Manual,Width=mode=="Dark"?930:1130,Height=775};
            shell.Show();
            Pump(1400);
            for(int i=0;i<8;i++)
            {
                shell.Navigate(i);
                Pump(220);
                var item=(FrameworkElement)shell.Content;
                item.UpdateLayout();
                if(conflict && i is 0 or 4 or 5 && !HasButton(item,"Check sharing"))
                    throw new Exception("Missing sharing conflict check on page "+i);
                var image=new RenderTargetBitmap((int)item.ActualWidth,(int)item.ActualHeight,96,96,PixelFormats.Pbgra32);
                image.Render(item);
                var enc=new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(image));
                using var output=File.Create(Path.Combine(folder,mode+i+".png"));
                enc.Save(output);
            }
            shell.Close();
        }
        if(conflict) CheckUsbDashboard(folder);
        app.Shutdown();
        Console.WriteLine("PASS 16 WPF page renders");
    }
    static void CheckUsbDashboard(string folder)
    {
        var store=new Storage(Path.Combine(folder,"usb-temp"));
        store.Save("settings.json",new Preferences("Light",false,false));
        var fixture=new UsbFixture();
        var shell=new Shell(fixture,fixture,store) {ShowInTaskbar=false,ShowActivated=false,Left=-1900,Top=-1900,
            WindowStartupLocation=WindowStartupLocation.Manual,Width=940,Height=775};
        shell.Show();
        Pump(450);
        // Drive the real coordinator with synthetic worker messages, without a UAC launch.
        var session=(Coordinator)typeof(Shell).GetField("session",System.Reflection.BindingFlags.Instance|
            System.Reflection.BindingFlags.NonPublic)!.GetValue(shell)!;
        var run=session.Run(fixture.Phone,fixture.Wired,new("USB test",null,null,false,0,false,"stage"));
        void Expect(string text)
        {
            Pump(70);
            var item=(FrameworkElement)shell.Content;
            item.UpdateLayout();
            if(!ContainsText(item,text)) throw new Exception("Missing dashboard status "+text);
        }
        fixture.Update(Notice.Parse("Step FindNcm")!);
        Expect("Waiting for the USB network adapter");
        fixture.Update(Notice.Parse("Replug Unplug ")!);
        Expect("Unplug the USB cable now");
        fixture.Update(Notice.Parse("Replug Replug ")!);
        Expect("Reconnect the same device now");
        fixture.Update(Notice.Parse("Replug CheckUsb ")!);
        Expect("Device detected · checking USB");
        fixture.Update(Notice.Parse("Initializing ")!);
        fixture.Update(Notice.Parse("Step FindNcm")!);
        Expect("Waiting for the USB network adapter");
        fixture.Done.SetResult(Code.NcmDriver);
        Expect("FindNcm / NcmDriver");
        if(!run.IsCompletedSuccessfully) throw new Exception("USB simulation did not finish");
        shell.Navigate(5);
        Expect("FindNcm / NcmDriver");
        shell.Close();
        Console.WriteLine("PASS USB dashboard prompts and history");
    }
    static bool ContainsText(DependencyObject element,string text)
    {
        if(element is System.Windows.Controls.TextBlock block && block.Text.Contains(text)) return true;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++)
            if(ContainsText(VisualTreeHelper.GetChild(element,i),text)) return true;
        return false;
    }
    sealed class UsbFixture : IDiscovery,ILease
    {
        public readonly Device Phone=new("fixture","iPhone","USB","drv","oem.inf",0,true,false,false,false,null,[],[]);
        public readonly Link Wired=new(Guid.NewGuid(),3,"Ethernet","Fixture","Ethernet",true,[new("192.0.2.3",24)],[],[],[],1,true,0,0,0,0);
        public readonly TaskCompletionSource<Code> Done=new();
        public Action<Notice> Update=delegate {throw new Exception("Missing test lease");};
        public Inventory Read()=>new([Phone],[Wired]);
        public Task<Code> Share(string device,Guid source,string policy,Action<Notice> update,CancellationToken cancel)
        {
            Update=update;
            return Done.Task;
        }
    }
    static void Pump(int milliseconds)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(milliseconds)};
        timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
        timer.Start();Dispatcher.PushFrame(frame);
    }
    static bool HasButton(DependencyObject element,string label)
    {
        if(element is System.Windows.Controls.Button b && b.Content as string==label) return true;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++)
            if(HasButton(VisualTreeHelper.GetChild(element,i),label)) return true;
        return false;
    }
    sealed class EmptyDiscovery:IDiscovery {public Inventory Read()=>Inventory.Empty;}
    sealed class NoLease:ILease
    {
        public Task<Code> Share(string device,Guid source,string policy,Action<Notice> update,CancellationToken cancel) =>
            throw new InvalidOperationException("UI render cannot invoke elevation.");
    }
}
