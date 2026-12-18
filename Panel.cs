using System;
using System.Runtime.InteropServices;
using System.Threading;

// Only use the single active physical monitor on a logical display with MSI's EDID ID.
// Never send writes to every display or to the first enumerated screen.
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

    internal static bool WithTarget(Func<IntPtr, bool> action)
    {
        bool ok = false;
        Exception error = null;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data) {
            try
            {
                MI info = new MI();
                info.size = Marshal.SizeOf(info);
                if (!GetMonitorInfo(monitor, ref info))
                    return true;
                DD d = new DD();
                d.cb = Marshal.SizeOf(d);
                int active = 0;
                bool match = false;
                for (int i = 0; EnumDisplayDevices(info.dev, i, ref d, 0); i++)
                {
                    if ((d.flags & 1) == 0)
                        continue;
                    active++;
                    if (d.ID.StartsWith(@"MONITOR\CND4DD3\", StringComparison.OrdinalIgnoreCase))
                        match = true;
                }
                uint count;
                if (active != 1 || !match || !GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out count) || count != 1)
                    return true;
                PM[] arr = new PM[1];
                if (!GetPhysicalMonitorsFromHMONITOR(monitor, 1, arr))
                    return true;
                try
                {
                    ok = action(arr[0].h);
                }
                finally
                {
                    DestroyPhysicalMonitor(arr[0].h);
                }
            }
            catch (Exception e)
            {
                error = e;
            }
            return false;
        }, IntPtr.Zero);
        if (error != null)
            throw error;
        return ok;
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
