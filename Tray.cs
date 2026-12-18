using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;
[assembly:System.Reflection.AssemblyTitle("微星视线调光")]
[assembly:System.Reflection.AssemblyProduct("MSI Gaze Dimmer")]
[assembly:System.Reflection.AssemblyVersion("1.2.1.0")]

internal sealed class Tray : Form
{
    // Keep the existing mutex and stop event so 1.1.x and 1.2.x cannot run together.
    const string Key = @"Local\MsiGazeDimmer-CND4DD3";
    [DllImport("user32.dll")]
    static extern IntPtr RegisterPowerSettingNotification(IntPtr hwnd, ref Guid id, uint flags);
    [DllImport("user32.dll")]
    static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    readonly Dimmer device = new Dimmer();
    readonly Timer timer = new Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly ToolStripMenuItem status = new ToolStripMenuItem();
    readonly ToolStripMenuItem pause = new ToolStripMenuItem();
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    readonly EventWaitHandle stop;
    IntPtr subscription;
    Icon normal, paused;
    bool off, locked, suspended, ending;
    int ticks;
    static Icon DrawIcon(Color color)
    {
        using (var bitmap = new Bitmap(64, 64)) using (var g = Graphics.FromImage(bitmap)) using (
            var outline = new Pen(
                Color.FromArgb(20, 35, 60),
                11)) using (var line = new Pen(color, 6)) using (var iris =
                                                                     new SolidBrush(
                                                                         color)) using (var eye = new GraphicsPath())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            eye.AddBezier(5, 32, 20, 7, 44, 7, 59, 32);
            eye.AddBezier(59, 32, 44, 57, 20, 57, 5, 32);
            eye.CloseFigure();
            g.DrawPath(outline, eye);
            g.DrawPath(line, eye);
            g.FillEllipse(Brushes.MidnightBlue, 20, 20, 24, 24);
            g.FillEllipse(iris, 24, 24, 16, 16);
            IntPtr h = bitmap.GetHicon();
            try
            {
                using (var orig = Icon.FromHandle(h)) return (Icon)orig.Clone();
            }
            finally
            {
                DestroyIcon(h);
            }
        }
    }
    Tray(EventWaitHandle signal)
    {
        stop = signal;
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None;
        normal = DrawIcon(Color.FromArgb(62, 224, 218));
        paused = DrawIcon(Color.Silver);
        tray.Icon = normal;
        tray.Text = "微星视线调光";
        tray.ContextMenuStrip = menu;
        status.Enabled = false;
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        pause.Text = "暂停并恢复亮度";
        pause.Click += delegate
        {
            Pause();
        };
        menu.Items.Add(pause);
        var displays = new ToolStripMenuItem("目标显示器");
        displays.DropDownItems.Add("正在检测显示器…").Enabled = false;
        displays.DropDownOpening += delegate {
            while (displays.DropDownItems.Count > 0)
            {
                var old = displays.DropDownItems[0];
                displays.DropDownItems.RemoveAt(0);
                old.Dispose();
            }
            AddDisplay(displays, "自动识别单台微星显示器", "");
            Guard(delegate {
                var targets = Panel.ListTargets();
                foreach (var target in targets)
                    AddDisplay(displays, target.Label.Replace("&", "&&"), target.Id);
                if (DisplayTarget.Pick(targets, device.Selected) == null)
                    displays.DropDownItems.Add(device.Selected == "" ? "请手动选择目标屏幕" : "已选屏幕未连接").Enabled = false;
            });
        };
        menu.Items.Add(displays);
        menu.Items.Add(Options(true, new int[] { 5, 10, 15, 20, 25, 30, 40 }));
        menu.Items.Add(Options(false, new int[] { 0, 1, 2, 3, 5, 8, 10, 15, 30 }));
        menu.Items.Add(new ToolStripSeparator());
        var startup = new ToolStripMenuItem("开机自启动");
        menu.Items.Add(startup);
        menu.Items.Add("退出并恢复亮度", null, delegate { Close(); });
        tray.DoubleClick += delegate
        {
            Pause();
        };
        tray.Visible = true;
        Action<Exception> startupError = delegate(Exception e) {
            Dimmer.Log("Startup shortcut: " + e.Message);
            tray.ShowBalloonTip(4000, "开机自启动设置失败", e.Message, ToolTipIcon.Warning);
        };
        try
        {
            var shortcut = new StartupShortcut(
                Environment.GetFolderPath(Environment.SpecialFolder.Startup, Environment.SpecialFolderOption.Create),
                Dimmer.Folder, Application.ExecutablePath);
            shortcut.Bind(startup, startupError);
        }
        catch (Exception e) { startup.Enabled = false; startupError(e); }
        Guid id = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        subscription = RegisterPowerSettingNotification(Handle, ref id, 0);
        SystemEvents.SessionSwitch += Session;
        timer.Interval = 125;
        timer.Tick += Step;
        timer.Start();
        Dimmer.Log("Started. Target=" + device.Target + " delay=" + device.Delay);
    }
    void AddDisplay(ToolStripMenuItem menuItem, string label, string id)
    {
        var item = new ToolStripMenuItem(label);
        item.Checked = device.Selected == id;
        item.Click += delegate {
            Guard(delegate {
                if (!device.SelectDisplay(id))
                    tray.ShowBalloonTip(4000, "暂时无法切换", "请先连接原显示器，以便恢复亮度。", ToolTipIcon.Info);
            });
        };
        menuItem.DropDownItems.Add(item);
    }
    ToolStripMenuItem Options(bool brightness, int[] values)
    {
        var sub = new ToolStripMenuItem(brightness ? "调暗亮度" : "移开视线后等待");
        foreach (int v in values)
        {
            int n = v;
            string label = brightness ? n + "%" : (n == 0 ? "立即" : n + " 秒");
            var item = new ToolStripMenuItem(label);
            item.Tag = n;
            item.Click += delegate
            {
                Guard(delegate { device.Configure(brightness ? n : device.Target, brightness ? device.Delay : n); });
            };
            sub.DropDownItems.Add(item);
        }
        sub.DropDownOpening += delegate
        {
            foreach (ToolStripMenuItem i in sub.DropDownItems)
                i.Checked = (int)i.Tag == (brightness ? device.Target : device.Delay);
        };
        return sub;
    }
    void Pause()
    {
        device.Paused = !device.Paused;
        pause.Text = device.Paused ? "继续自动调光" : "暂停并恢复亮度";
        tray.Icon = device.Paused ? paused : normal;
        Guard(device.Reset);
    }
    void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Dimmer.Log(e.Message);
            device.State = "暂时无法调光";
            device.Close();
        }
    }
    void Step(object sender, EventArgs e)
    {
        if (stop.WaitOne(0))
        {
            Close();
            return;
        }
        if (off || locked || suspended || ending)
            return;
        Guard(device.Tick);
        string label = "微星视线调光 · " + device.State;
        if (tray.Text != label)
        {
            tray.Text = label;
            status.Text = label;
        }
        if (++ticks == 5)
            Dimmer.Log("Ready: " + device.State);
    }
    void Session(object sender, SessionSwitchEventArgs e)
    {
        if (ending || !IsHandleCreated)
            return;
        if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.SessionUnlock)
            BeginInvoke(new Action(delegate {
                locked = e.Reason == SessionSwitchReason.SessionLock;
                if (!off)
                    Guard(device.Reset);
            }));
    }
    protected override void SetVisibleCore(bool value)
    {
        base.SetVisibleCore(false);
    }
    protected override void WndProc(ref Message m)
    {
        if (!ending && m.Msg == 0x218)
        {
            int code = m.WParam.ToInt32();
            if (code == 0x8013 && m.LParam != IntPtr.Zero && Marshal.ReadInt32(m.LParam, 16) >= 4)
            {
                int state = Marshal.ReadInt32(m.LParam, 20);
                bool wasOff = off;
                off = state == 0;
                // Don't send DDC traffic to a sleeping monitor. Recover the saved brightness at wake.
                if (wasOff && !off)
                    Guard(device.Reset);
            }
            else if (code == 4)
            {
                suspended = true;
                if (!off)
                    Guard(device.Reset);
            }
            else if (code == 18 || code == 7)
            {
                suspended = false;
                if (!off)
                    Guard(device.Reset);
            }
        }
        if (m.Msg == 0x7e && !ending && !off)
            Guard(device.Reset);
        base.WndProc(ref m);
    }
    void End()
    {
        if (ending)
            return;
        ending = true;
        timer.Stop();
        SystemEvents.SessionSwitch -= Session;
        if (subscription != IntPtr.Zero)
            UnregisterPowerSettingNotification(subscription);
        device.Close();
        tray.Visible = false;
        tray.Dispose();
        menu.Dispose();
        normal.Dispose();
        paused.Dispose();
        timer.Dispose();
        Dimmer.Log("Stopped");
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        End();
        base.OnFormClosing(e);
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--stop")
        {
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(Key + "-stop")) ev.Set();
            }
            catch (WaitHandleCannotBeOpenedException)
            {
            }
            return 0;
        }
        bool first;
        using (var mutex = new Mutex(true, Key, out first))
        {
            if (!first)
                return 0;
            try
            {
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                using (var ev = new EventWaitHandle(false, EventResetMode.AutoReset, Key + "-stop")) using (
                    var form = new Tray(ev))
                {
                    try
                    {
                        Application.Run(form);
                    }
                    finally
                    {
                        form.End();
                    }
                }
            }
            catch (Exception e)
            {
                Dimmer.Log(e.ToString());
                return 1;
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
        return 0;
    }
}
