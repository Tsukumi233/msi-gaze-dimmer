using System;
using System.IO;
using System.Collections.Generic;

// Compiled with Dimmer.cs only. Keep the simulated monitor and profile isolated
// from the installed application, even if it is running during tests.
internal static class Environment
{
    internal enum SpecialFolder { LocalApplicationData }
    internal static readonly string Root = Path.Combine(Path.GetTempPath(), "MsiGazeDimmer-" + Guid.NewGuid().ToString("N"));
    internal static string GetFolderPath(SpecialFolder folder) { return Root; }
    internal static string NewLine { get { return System.Environment.NewLine; } }
}

internal static class Panel
{
    internal static int Brightness = 70;
    internal static readonly List<int> Writes = new List<int>();
    internal static bool WithTarget(Func<IntPtr, bool> action) { return action(IntPtr.Zero); }
    internal static int Get(IntPtr h) { return Brightness; }
    internal static bool Set(IntPtr h, int value)
    {
        Writes.Add(value);
        Brightness = value;
        return true;
    }
}

internal static class DimmerTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    static void Run()
    {
        var app = new Dimmer();
        Func<bool> away = () => true;
        app.Observe(false, 0, away);
        app.Observe(false, 999, away);
        Check(Panel.Writes.Count == 0, "Wait a full second");
        app.Observe(false, 1000, () => false);
        Check(Panel.Writes.Count == 0, "Cancel if attention returns during the DDC query");

        app.Observe(false, 2100, away);
        app.Observe(false, 3100, away);
        app.Observe(false, 3600, away);
        Check(Panel.Writes.Count == 1 && Panel.Writes[0] == 15, "One direct write to 15");
        app.Observe(true, 3800, away);
        app.Observe(true, 3925, away);
        Check(Panel.Writes.Count == 2 && Panel.Writes[1] == 70, "Restore the previous value");

        app.Observe(false, 5000, away);
        app.Observe(true, 5500, away);
        app.Observe(false, 5625, away);
        app.Observe(false, 6000, away);
        Check(Panel.Brightness == 15, "Ignore an isolated noisy frame");
        Panel.Brightness = 38;
        app.Observe(true, 7100, away);
        app.Observe(true, 7225, away);
        Check(Panel.Brightness == 38, "Keep manual changes made while dimmed");

        app.Observe(false, 8000, away);
        app.Observe(false, 9000, away);
        Check(Panel.Brightness == 15, "Dim again after a manual change");
        app = new Dimmer();
        app.Tick();
        Check(Panel.Brightness == 38, "Recover the saved brightness on restart");

        Panel.Brightness = 7;
        app.Observe(false, 11000, away);
        app.Observe(false, 12000, away);
        Check(Panel.Brightness == 7, "Never brighten an already dark screen");

        app.Paused = true;
        app.Reset();
        app.Configure(25, 3);
        app = new Dimmer();
        Check(app.Target == 25 && app.Delay == 3, "Persist custom settings");
    }

    static int Main()
    {
        try { Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            if (Directory.Exists(Environment.Root))
                Directory.Delete(Environment.Root, true);
        }
    }
}
