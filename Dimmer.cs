using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Windows.Devices.Sensors;

internal sealed class Dimmer
{
    internal static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MsiGazeDimmer");
    static readonly string Pending = Path.Combine(Folder, "restore.txt");
    static readonly string Settings = Path.Combine(Folder, "settings.txt");
    static readonly string Selection = Path.Combine(Folder, "display.txt");
    internal string Selected { get; private set; }
    string restoreId;
    internal int Target = 15, Delay = 2;
    internal string State = "启动中";
    internal int Saved = -1, Applied = -1;
    internal bool Paused;
    bool recovery, armed = true;
    HumanPresenceSensor sensor;
    readonly Stopwatch time = Stopwatch.StartNew();
    long away = -1, retry = 0, nextSensor = 0, lastGood = -1;
    long firstLook = -1;
    internal static void Log(string message)
    {
        // Diagnostics contain only brightness actions and errors. No image or gaze history.
        try
        {
            string path = Path.Combine(Folder, "status.log");
            if (File.Exists(path) && new FileInfo(path).Length > 65536)
                File.WriteAllText(path, "");
            File.AppendAllText(path,
                               DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine);
        }
        catch
        {
        }
    }
    static bool Pair(string file, out int a, out int b, out string id)
    {
        id = "";
        a = b = 0;
        if (!File.Exists(file))
            return false;
        string[] p = File.ReadAllText(file).Trim().Split(' ');
        if (p.Length == 3) id = p[2];
        return (p.Length == 2 || p.Length == 3) && int.TryParse(p[0], out a) && int.TryParse(p[1], out b);
    }
    static void Write(string path, string text)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        if (File.Exists(path))
            File.Replace(tmp, path, null);
        else
            File.Move(tmp, path);
    }
    internal Dimmer()
    {
        Directory.CreateDirectory(Folder);
        Selected = File.Exists(Selection) ? File.ReadAllText(Selection).Trim() : "";
        int a, b;
        string id;
        if (Pair(Settings, out a, out b, out id) && a >= 1 && a <= 100 && b >= 0 && b <= 120)
        {
            Target = a;
            Delay = b;
        }
        if (Pair(Pending, out a, out b, out id) && a <= 100 && a > b && b >= 1)
        {
            restoreId = id.Length == 0 ? "legacy" : id;
            Saved = a;
            Applied = b;
            recovery = true;
        }
    }
    internal bool SelectDisplay(string id)
    {
        if (!Restore()) return false;
        Write(Selection, id);
        Selected = id;
        Reset();
        return true;
    }
    internal void Configure(int level, int seconds)
    {
        Write(Settings, level + " " + seconds);
        Target = level;
        Delay = seconds;
        Reset();
    }
    void Forget()
    {
        if (File.Exists(Pending))
            File.Delete(Pending);
        Saved = Applied = -1;
        recovery = false;
    }
    // Recheck attention after the DDC query, before the single brightness write.
    bool Dim(Func<bool> stillAway)
    {
        return Panel.WithTarget(Selected, delegate(IntPtr h, string id) {
            int value = Panel.Get(h);
            if (value < 0)
                return false;
            if (value <= Target)
            {
                armed = false;
                State = "已低于调暗目标";
                return true;
            }
            if (!stillAway())
            {
                away = -1;
                State = "已取消调暗";
                return true;
            }
            Write(Pending, value + " " + Target + " " + id);
            restoreId = id;
            Saved = value;
            Applied = Target;
            if (!Panel.Set(h, Applied))
            {
                recovery = true;
                Log("Dim not confirmed, checking original brightness");
                return false;
            }
            Log("Dim " + Saved + " -> " + Applied + " verified; elapsed ms=" + (time.ElapsedMilliseconds - away));
            State = "已调暗至 " + Applied + "%";
            return true;
        });
    }
    internal bool Restore()
    {
        if (Saved < 0)
            return true;
        recovery = true;
        bool done = Panel.WithTarget(restoreId, delegate(IntPtr h, string id) {
            int now = Panel.Get(h);
            if (now < 0)
                return false;
            // If the user or a different utility adjusted the brightness, respect that change.
            if (now != Applied)
            {
                Log("Preserve current brightness " + now);
                Forget();
                return true;
            }
            if (!Panel.Set(h, Saved))
                return false;
            Log("Restore " + Applied + " -> " + Saved + " verified");
            Forget();
            return true;
        });
        if (!done)
        {
            State = "等待显示器恢复连接";
            retry = time.ElapsedMilliseconds + 3000;
        }
        return done;
    }
    internal void Reset()
    {
        firstLook = -1;
        sensor = null;
        nextSensor = 0;
        away = -1;
        retry = 0;
        armed = true;
        lastGood = -1;
        Restore();
    }
    internal void Close()
    {
        for (int i = 0; i < 3 && Saved >= 0; i++)
        {
            try
            {
                if (Restore())
                    break;
            }
            catch (Exception e)
            {
                Log("Restore " + e.Message);
            }
            Thread.Sleep(160);
        }
    }
    // 1 = engaged, 0 = looking away or absent, -1 = invalid or disconnected.
    int ReadSensor(long now)
    {
        if (sensor == null && now >= nextSensor)
        {
            nextSensor = now + 4000;
            var s = HumanPresenceSensor.GetDefault();
            if (s != null && s.IsPresenceSupported && s.IsEngagementSupported)
            {
                sensor = s;
                lastGood = now;
            }
        }
        if (sensor == null)
            return -1;
        var r = sensor.GetCurrentReading();
        if (r != null && Math.Abs((DateTimeOffset.Now - r.Timestamp).TotalSeconds) < 1.5)
        {
            if (r.Presence == HumanPresence.NotPresent ||
                (r.Presence == HumanPresence.Present && r.Engagement == HumanEngagement.Unengaged))
                return 0;
            if (r.Presence == HumanPresence.Present && r.Engagement == HumanEngagement.Engaged)
                return 1;
        }
        if (now - lastGood >= 3500)
        {
            sensor = null;
            nextSensor = now + 2000;
        }
        return -1;
    }
    internal void Tick()
    {
        long now = time.ElapsedMilliseconds;
        if (recovery)
        {
            if (now >= retry && Restore())
            {
                away = -1;
                armed = true;
            }
            return;
        }
        if (Paused)
        {
            State = "已暂停";
            return;
        }
        int sight;
        try
        {
            sight = ReadSensor(now);
        }
        catch
        {
            sensor = null;
            nextSensor = now + 4000;
            sight = -1;
        }
        if (sight < 0)
        {
            away = -1;
            State = "等待支持注意力检测的传感器";
            if (Saved >= 0 && now - lastGood > 2000)
                Restore();
            return;
        }
        lastGood = now;
        Observe(sight == 1, now, delegate { return ReadSensor(time.ElapsedMilliseconds) == 0; });
    }
    internal void Observe(bool looking, long now, Func<bool> stillAway)
    {
        if (looking)
        {
            if (firstLook < 0) firstLook = now;
            // Ignore an isolated "engaged" report between two away frames.
            if (now - firstLook < 120 && (away >= 0 || Saved >= 0)) return;
            away = -1;
            armed = true;
            retry = 0;
            if (Restore())
                State = "正在注视 · 正常亮度";
            return;
        }
        firstLook = -1;
        if (Saved >= 0 || !armed)
            return;
        if (away < 0)
            away = now;
        if (now - away < Delay * 1000)
        {
            State = "等待调暗";
            return;
        }
        if (now >= retry && !Dim(stillAway))
        {
            State = "请检查目标显示器和 DDC/CI";
            retry = now + 5000;
        }
    }
}
