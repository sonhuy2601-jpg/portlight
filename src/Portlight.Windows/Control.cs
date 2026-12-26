// SPDX-License-Identifier: MIT
// Copyright (c) 2026 sonhuy2601-jpg

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text;
using Portlight.Core;

namespace Portlight.Windows;

internal static class Control
{
    internal static IControl Open(Device device)
    {
        if (!device.CanTryMode) throw new Fault(Code.Control);
        Fault? failure=null;
        if (device.MuxReady)
        {
            foreach (var child in device.Children.Where(device.IsMux))
            foreach (var path in Cm.WinPaths(child.Instance))
            {
                try { return WinControl.Open(path); }
                catch(Fault f) { failure=f; }
            }
        }
        if (failure!=null) throw failure;
        if (device.Filter) return FilterControl.Open(device);
        throw new Fault(Code.Control);
    }
}

internal sealed class WinControl(SafeFileHandle fd, nint usb) : IControl
{
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_Initialize(SafeFileHandle fd, out nint usb);
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_ControlTransfer(nint usb, ulong setup, [Out] byte[] data, uint n, out uint read, nint overlapped);
    [DllImport("winusb.dll",SetLastError=true)] static extern bool WinUsb_Free(nint usb);

    internal static IControl Open(string path)
    {
        var fd = UsbIo.CreateFileW(path,0xC0000000,3,0,3,0x40000000,0);
        if (!fd.IsInvalid && WinUsb_Initialize(fd,out var usb)) return new WinControl(fd,usb);
        int error=Marshal.GetLastWin32Error();
        bool openFailed=fd.IsInvalid;
        fd.Dispose();
        // AppleUsbFilter.dll (WUDFRd upper filter on AppleUsbMux) rejects bare paths without \MUX1
        // and rejects WinUsb_Initialize IOCTLs with ERROR_NOT_SUPPORTED (50), exposing EP0 via \MUX1 + 0x002200A0.
        if (error is 50 or 1) return AppleMuxControl.Open(AppleMode.MuxPath(path));
        var reason=error is 5 or 32 or 33?Code.UsbBusy:openFailed?Code.WinUsbOpen:Code.WinUsbInit;
        throw new Fault(reason,error);
    }

    public byte[] VendorIn(byte request,ushort index,ushort length,int timeout)
    {
        ulong setup = 0xc0UL | ((ulong)request<<8) | ((ulong)index<<32) | ((ulong)length<<48);
        var data = new byte[length];
        // Use WinUSB's built-in control pipe deadline. Bulk/interrupt policy support
        // is not a precondition for endpoint zero transfers.
        var failure=request==0x45?Code.ModeRead:Code.ModeWrite;
        if (!WinUsb_ControlTransfer(usb,setup,data,length,out uint read,0))
            throw new Fault(failure,Marshal.GetLastWin32Error());
        if (read!=length) throw new Fault(failure);
        return data;
    }
    public void Dispose() { WinUsb_Free(usb); fd.Dispose(); }
}

internal sealed class AppleMuxControl(SafeFileHandle fd) : IControl
{
    internal static AppleMuxControl Open(string muxPath)
    {
        var fd = UsbIo.CreateFileW(muxPath,0xC0000000,3,0,3,0,0);
        if (!fd.IsInvalid) return new(fd);
        int error=Marshal.GetLastWin32Error();
        var reason=error is 5 or 32 or 33?Code.UsbBusy:Code.WinUsbOpen;
        fd.Dispose();
        throw new Fault(reason,error);
    }

    public byte[] VendorIn(byte request,ushort index,ushort length,int timeout)
    {
        var buffer=AppleMode.MuxControlBuffer(request,index,length);
        var failure=request==0x45?Code.ModeRead:Code.ModeWrite;
        if (!UsbIo.DeviceIoControl(fd,AppleMode.MuxControlIoctl,buffer,buffer.Length,buffer,buffer.Length,out int read,0))
            throw new Fault(failure,Marshal.GetLastWin32Error());
        return AppleMode.MuxControlReply(request,length,buffer,read);
    }
    public void Dispose() => fd.Dispose();
}

// A pre-existing per-device filter is optional. Query its PnP key before any vendor transfer.
// Only the GET_OBJECT_NAME and VENDOR_READ operations of the libusb-win32 ABI are used.
internal sealed class FilterControl(SafeFileHandle handle) : IControl
{
    internal static FilterControl Open(Device device)
    {
        for (int i=1;i<256;i++)
        {
            var fd = UsbIo.CreateFileW($@"\\.\libusb0-{i:D4}",0,0,0,3,0,0);
            if (fd.IsInvalid) { fd.Dispose(); continue; }
            var name = new byte[1024];
            if (UsbIo.DeviceIoControl(fd,0x2223FC,new byte[24],24,name,name.Length,out int read,0) && read>0)
            {
                string key = Encoding.ASCII.GetString(name,0,read).TrimEnd('\0','\\');
                string suffix = @"\Enum\" + device.Instance;
                if (key.EndsWith(suffix,StringComparison.OrdinalIgnoreCase) ||
                    key.EndsWith(suffix+@"\Device Parameters",StringComparison.OrdinalIgnoreCase)) return new(fd);
            }
            fd.Dispose();
        }
        throw new Fault(Code.Control);
    }
    public byte[] VendorIn(byte request,ushort index,ushort length,int timeout)
    {
        byte[] fields = new byte[24];
        Buffer.BlockCopy(new int[]{ timeout,2,0,request,0,index },0,fields,0,24);
        var output = new byte[length];
        if (!UsbIo.DeviceIoControl(handle,0x222034,fields,fields.Length,output,length,out var read,0) || read!=length)
            throw new Fault(Code.Control);
        return output;
    }
    public void Dispose() => handle.Dispose();
}
