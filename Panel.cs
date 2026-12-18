using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

// List unambiguous physical displays. Do not probe brightness until a target is chosen.
internal static class Panel
{

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PM
    {
        public IntPtr h;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string nm;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MI
    {
        public int size;
        public int a, b, c, d, e, f, g, h, i;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dev;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetMonitorInfo(IntPtr h, ref MI info);
    delegate bool EnumProc(IntPtr mon, IntPtr hdc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, EnumProc ep, IntPtr data);
    [DllImport("dxva2.dll")]
    static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PM[] data);
    [DllImport("dxva2.dll")]
    static extern bool DestroyPhysicalMonitor(IntPtr h);
    [DllImport("dxva2.dll")]
    static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr m, byte code, IntPtr type, out uint value, out uint max);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool SetMonitorBrightness(IntPtr m, uint value);
    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint curr, out uint max);

    [DllImport("dxva2.dll")]
    static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out uint n);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DD
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Desc;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string ID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Key;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string dev, int index, ref DD dd, int f);
    static int Read(IntPtr h)
    {
        uint v, max;
        return GetVCPFeatureAndVCPFeatureReply(h, 0x10, IntPtr.Zero, out v, out max) && max == 100 ? (int)v : -1;
    }

    static string Model(string path, string fallback)
    {
        string[] parts = path.Split('#');
        if (parts.Length < 4) return fallback;
        string key = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\DISPLAY\" +
                     parts[1] + @"\" + parts[2] + @"\Device Parameters";
        try
        {
            byte[] bytes = Registry.GetValue(key, "EDID", null) as byte[];
            if (bytes != null && bytes.Length >= 128)
                for (int offset = 54; offset <= 108; offset += 18)
                    if (bytes[offset] == 0 && bytes[offset+1] == 0 && bytes[offset+3] == 0xfc)
                        return Encoding.ASCII.GetString(bytes, offset + 5, 13).Trim('\0',' ','\n','\r');
        }
        catch (UnauthorizedAccessException) {}
        catch (System.Security.SecurityException) {}
        return fallback + " (" + parts[1] + ")";
    }

    internal static List<DisplayTarget> ListTargets()
    {
        var targets = new List<DisplayTarget>();
        Exception error = null;
        bool completed = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data) {
            try
            {
                MI info = new MI();
                info.size = Marshal.SizeOf(info);
                if (!GetMonitorInfo(monitor, ref info))
                    return true;
                DD d = new DD();
                d.cb = Marshal.SizeOf(d);
                int active = 0;
                string path = null, description = null;
                // EDD_GET_DEVICE_INTERFACE_NAME gives a connection-specific interface path.
                for (int i = 0; EnumDisplayDevices(info.dev, i, ref d, 1); i++)
                {
                    if ((d.flags & 1) == 0)
                        continue;
                    active++;
                    path = d.ID;
                    description = d.Desc;
                }
                uint count;
                if (active != 1 || String.IsNullOrEmpty(path) ||
                    !GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out count) || count != 1)
                    return true;
                targets.Add(new DisplayTarget(monitor, path, Model(path, description), info.dev.Replace(@"\\.\", "")));
                return true;
            }
            catch (Exception e)
            {
                error = e;
            }
            return false;
        }, IntPtr.Zero);
        if (error != null)
            throw error;
        if (!completed) targets.Clear();
        return targets;
    }

    internal static bool WithTarget(string id, Func<IntPtr, string, bool> action)
    {
        DisplayTarget target = DisplayTarget.Pick(ListTargets(), id);
        if (target == null) return false;
        PM[] arr = new PM[1];
        if (!GetPhysicalMonitorsFromHMONITOR(target.Monitor, 1, arr)) return false;
        try { return action(arr[0].h, target.Id); }
        finally { DestroyPhysicalMonitor(arr[0].h); }
    }
    internal static int Get(IntPtr h)
    {
        uint min, value, max;
        if (!GetMonitorBrightness(h, out min, out value, out max) || min != 0 || max != 100 || value > 100)
            return -1;
        return (int)value;
    }
    internal static bool Set(IntPtr h, int value)
    {
        if (value < 1 || value > 100)
            return false;
        SetMonitorBrightness(h, (uint)value);
        Thread.Sleep(70);
        if (Read(h) == value)
            return true;
        Thread.Sleep(210);
        return Read(h) == value;
    }
}
