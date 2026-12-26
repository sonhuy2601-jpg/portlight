// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Portlight.Windows;
using Portlight.Core;

internal static class Integration
{
    public static async Task PhoneCallback()
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var ready=new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        var test=PhoneTest.Run(new("127.0.0.1",8),url=>ready.SetResult(new Uri(url)),timeout.Token);
        var uri=await ready.Task.WaitAsync(timeout.Token);
        using var handler=new SocketsHttpHandler
        {
            UseProxy=false,ConnectCallback=async(_,ct)=>{
                var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
                socket.Bind(new IPEndPoint(IPAddress.Parse("127.0.0.2"),0));
                await socket.ConnectAsync(IPAddress.Loopback,uri.Port,ct);
                return new NetworkStream(socket,true);
            }
        };
        using var http=new HttpClient(handler);
        var body=await http.GetStringAsync(uri,timeout.Token);
        var nonce=Regex.Match(body,@"[A-F0-9]{32}").Value;
        if(nonce.Length!=32 || test.IsCompleted) throw new Exception("No nonce or premature confirmation");
        var reply=await http.GetStringAsync(new Uri(uri,nonce),timeout.Token);
        if(!reply.Contains("passed") || !await test) throw new Exception("No confirmation");
    }

    public static async Task Reconnect(Inventory snapshot, Device d,Link link,string root)
    {
        var backend=new Replug();
        var now=snapshot;
        var flow=new Coordinator(backend,()=>now,new Storage(root));
        int recovered=0;
        flow.Changed+=()=>{
            if(flow.State==Phase.Recovering)
            {
                recovered++;
                now=snapshot with {Links=[link with{Name="Renamed Wi-Fi"}]};
            }
        };
        await flow.Run(d,link,new("Reconnect",null,null,false,1,false,"existing"));
        if (recovered!=1 || backend.starts.Count!=2 || backend.starts.Any(id=>id!=link.Id) || flow.State!=Phase.Disconnected)
            throw new Exception("Retry did not preserve the endpoint");
    }
    sealed class Replug:ILease
    {
        internal readonly List<Guid> starts=[];
        public Task<Code> Share(string device,Guid src,string policy,Action<Notice> update,CancellationToken token)
        {
            starts.Add(src);
            if(starts.Count==1) return Task.FromResult(Code.Unavailable);
            update(new(Phase.Sharing,Guid.NewGuid()));
            return Task.FromResult(Code.Cancelled);
        }
    }
}
