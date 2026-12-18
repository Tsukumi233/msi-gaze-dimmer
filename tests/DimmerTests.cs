using System;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;

// Keep the simulated monitor, startup folder and profile isolated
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
    internal static string Connected = "display-a";
    internal static bool WithTarget(string id, Func<IntPtr, string, bool> action)
    {
        if (id != "" && id != Connected) return false;
        return action(IntPtr.Zero, Connected);
    }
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
        var a = new DisplayTarget(IntPtr.Zero, @"\\?\DISPLAY#CND4DD3#port1#test", "MPG 322U X24", "DISPLAY1");
        var b = new DisplayTarget(IntPtr.Zero, @"\\?\DISPLAY#MSI9999#port2#test", "Other", "DISPLAY2");
        var c = new DisplayTarget(IntPtr.Zero, @"\\?\DISPLAY#ABC1234#port3#test", "Generic PnP", "DISPLAY3");
        Check(DisplayTarget.Pick(new[] { a, c }, "") == a, "Find a single MSI screen by EDID name");
        Check(DisplayTarget.Pick(new[] { b }, "") == b, "Accept a different monitor ID");
        Check(DisplayTarget.Pick(new[] { c }, "") == null, "Never guess an unknown monitor");
        Check(DisplayTarget.Pick(new[] { b, a }, "") == null, "No automatic choice between two candidates");
        Check(DisplayTarget.Pick(new[] { a, b, c }, c.Id) == c, "Explicit choice works for an unfamiliar ID");
        Check(DisplayTarget.Pick(new[] { a, b }, c.Id) == null, "Do not redirect a disconnected choice");
        Check(DisplayTarget.Pick(new[] { b, a }, "legacy") == a, "Scope old recovery files to the original model");

        var app = new Dimmer();
        Func<bool> away = () => true;
        app.Observe(false, 0, away);
        app.Observe(false, 1999, away);
        Check(app.Delay == 2 && Panel.Writes.Count == 0, "Default waits two full seconds");
        app.Observe(false, 2000, () => false);
        Check(Panel.Writes.Count == 0, "Cancel if attention returns during the DDC query");

        app.Observe(false, 2100, away);
        app.Observe(false, 4100, away);
        Check(Panel.Brightness == 15, "Default dims at two seconds");
        app.Observe(false, 4200, away);
        Check(Panel.Writes.Count == 1 && Panel.Writes[0] == 15, "One direct write to 15");
        app.Observe(true, 4300, away);
        app.Observe(true, 4425, away);
        Check(Panel.Writes.Count == 2 && Panel.Writes[1] == 70, "Restore the previous value");

        app.Configure(15, 1);
        app = new Dimmer();
        Check(app.Delay == 1, "Keep a saved one-second delay after upgrade");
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
        Panel.Connected = "display-b";
        Check(!app.Restore() && Panel.Brightness == 15, "Do not restore a different monitor");
        Panel.Connected = "display-a";
        app = new Dimmer();
        app.Tick();
        Check(Panel.Brightness == 38, "Recover the saved brightness on restart");

        Panel.Brightness = 7;
        app.Observe(false, 11000, away);
        app.Observe(false, 12000, away);
        Check(Panel.Brightness == 7, "Never brighten an already dark screen");

        app.Configure(15, 0);
        app = new Dimmer();
        Check(app.Delay == 0, "Immediate survives restart");
        Panel.Brightness = 56;
        int count = Panel.Writes.Count;
        app.Observe(false, 13000, () => false);
        Check(Panel.Writes.Count == count, "Immediate still rechecks attention before writing");
        app.Observe(false, 13125, away);
        Check(Panel.Brightness == 15 && Panel.Writes.Count == count + 1, "Immediate dims on the first away sample");
        app.Observe(true, 13250, away);
        app.Observe(true, 13375, away);
        Check(Panel.Brightness == 56, "Immediate restores original brightness");
        app.Paused = true;
        app.Reset();
        app.Configure(25, 3);
        app = new Dimmer();
        Check(app.Target == 25 && app.Delay == 3, "Persist custom settings");
        app.SelectDisplay(c.Id);
        Check(new Dimmer().Selected == c.Id, "Persist explicit monitor selection");
    }

    static void TestStartupMenu()
    {
        string root = Environment.Root;
        string startup = Path.Combine(root, "模拟启动目录");
        string exe = Path.Combine(root, "Test Folder", "MsiGazeDimmer.exe");
        string link = Path.Combine(startup, "MsiGazeDimmer.lnk");
        var first = new StartupShortcut(startup, root, exe);
        using (var menu = new ContextMenuStrip())
        {
            var item = new ToolStripMenuItem("开机自启动");
            menu.Items.Add(item);
            first.Bind(item, delegate(Exception e) { throw e; });
            Check(item.Checked && File.Exists(link) && first.Enabled, "First launch creates and checks startup");
            item.PerformClick();
            Check(!item.Checked && !File.Exists(link), "Tray click disables startup");
            var restart = new StartupShortcut(startup, root, exe);
            restart.Initialize();
            Check(!restart.Enabled, "Restart preserves off");
            item.PerformClick();
            Check(item.Checked && restart.Enabled, "Tray click re-enables startup");
            restart.Initialize();
            Check(Directory.GetFiles(startup).Length == 1, "No duplicate shortcuts");
            var moved = new StartupShortcut(startup, root, Path.Combine(root, "new", "MsiGazeDimmer.exe"));
            moved.Initialize();
            Check(moved.Enabled && !restart.Enabled, "Move enabled shortcut with the application");
            File.Delete(link);
            moved.Initialize();
            Check(!moved.Enabled, "Respect manual shortcut removal");
        }
    }

    [STAThread]
    static int Main()
    {
        try { Run(); TestStartupMenu(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            if (Directory.Exists(Environment.Root))
                Directory.Delete(Environment.Root, true);
        }
    }
}
