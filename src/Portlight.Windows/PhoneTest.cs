// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Security.Cryptography;
using Portlight.Core;

namespace Portlight.Windows;

// Bound only for the duration of a user-initiated test. No HTTP.sys registration or firewall rule.
public static class PhoneTest
{
    public static async Task<bool> Run(Address usb, Action<string> display, CancellationToken cancellation)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        var ct=deadline.Token;
        using var listener=new TcpListener(IPAddress.Parse(usb.Ip),0);
        listener.ExclusiveAddressUse=true;
        listener.Start(4);
        string authority=listener.LocalEndpoint.ToString()!;
        display("http://"+authority+"/");
        string token=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        string? visitor=null;
        while(!ct.IsCancellationRequested)
        {
            using var client=await listener.AcceptTcpClientAsync(ct);
            string peer=((IPEndPoint)client.Client.RemoteEndPoint!).Address.ToString();
            if (peer==usb.Ip || !usb.Overlaps(new(peer,32))) continue;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(3000);
            try
            {
                var stream=client.GetStream();
                var buf=new byte[4096];
                int length=0;
                string headers;
                do
                {
                    int count=await stream.ReadAsync(buf.AsMemory(length),timeout.Token);
                    if (count==0) break;
                    length+=count;
                    headers=Encoding.ASCII.GetString(buf,0,length);
                } while(!headers.Contains("\r\n\r\n") && length<buf.Length);
                var lines=Encoding.ASCII.GetString(buf,0,length).Split("\r\n");
                if (!lines.Contains("Host: "+authority,StringComparer.OrdinalIgnoreCase)) continue;
                bool ok=lines[0]=="GET /"+token+" HTTP/1.1" && peer==visitor;
                if (!ok && lines[0]!="GET / HTTP/1.1") continue;
                visitor=peer;
                string page=ok?"<h2>Internet check passed</h2>Return to Portlight.":
                    "<meta name=viewport content='width=device-width,initial-scale=1'><title>Portlight</title>"+
                    "<body style='font:18px system-ui;padding:8%'><h2>Portlight</h2><p>Checking internet access…</p>"+
                    "<script>let i=new Image();i.onload=()=>location.replace('/"+token+"');"+
                    "i.onerror=()=>document.querySelector('p').textContent='External image failed. Check DNS and sharing.';"+
                    "i.src='https://www.microsoft.com/favicon.ico?check='+Date.now()</script>";
                var bytes=Encoding.UTF8.GetBytes(page);
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\n"+
                    "Referrer-Policy: no-referrer\r\nCache-Control: no-store\r\nConnection: close\r\nContent-Length: "+bytes.Length+"\r\n\r\n"),timeout.Token);
                await stream.WriteAsync(bytes,timeout.Token);
                if(ok) return true;
            }
            catch(Exception e) when (e is IOException or OperationCanceledException) { }
        }
        return false;
    }
}
