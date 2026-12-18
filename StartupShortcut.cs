using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// One per-user shortcut. The first-run marker keeps a removal sticky across launches.
internal sealed class StartupShortcut
{
    readonly string link, marker, executable;

    internal StartupShortcut(string startupFolder, string appFolder, string exe)
    {
        if (String.IsNullOrWhiteSpace(startupFolder))
            throw new DirectoryNotFoundException("未找到当前用户的启动文件夹。");
        link = Path.Combine(startupFolder, "MsiGazeDimmer.lnk");
        marker = Path.Combine(appFolder, "startup.txt");
        executable = Path.GetFullPath(exe);
    }

    static bool Same(string a, string b)
    {
        return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    string Target(bool create)
    {
        if (!create && !File.Exists(link)) return "";
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        try
        {
            dynamic shortcut = shell.CreateShortcut(link);
            try
            {
                if (create)
                {
                    shortcut.TargetPath = executable;
                    shortcut.WorkingDirectory = Path.GetDirectoryName(executable);
                    shortcut.Arguments = "";
                    shortcut.Description = "微星视线调光";
                    shortcut.Save();
                }
                string target = shortcut.TargetPath;
                string arguments = shortcut.Arguments;
                if (String.IsNullOrWhiteSpace(target) || !String.IsNullOrEmpty(arguments))
                    throw new IOException("启动文件夹内已有其他同名快捷方式。");
                return target;
            }
            finally { Marshal.FinalReleaseComObject(shortcut); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    internal bool Enabled { get { return Same(Target(false), executable); } }

    internal void Initialize()
    {
        string current = Target(false);
        if (!File.Exists(marker))
        {
            Set(true);
            return;
        }
        // If an enabled installation was moved, retarget only its own previous link.
        if (current != "" && !Same(current, executable) && Same(current, File.ReadAllText(marker)))
            Set(true);
    }

    void Set(bool enable)
    {
        string current = Target(false);
        bool owned = Same(current, executable) || (File.Exists(marker) && Same(current, File.ReadAllText(marker)));
        if (current != "" && !owned)
            throw new IOException("启动文件夹中存在其他同名快捷方式，已保留原文件。");
        if (enable)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link));
            if (!Same(current, executable)) Target(true);
            if (!Enabled) throw new IOException("无法验证启动快捷方式。");
        }
        else if (owned && current != "")
            File.Delete(link);
        File.WriteAllText(marker, enable ? executable : "off");
    }

    internal void Bind(ToolStripMenuItem item, Action<Exception> report)
    {
        try { Initialize(); }
        catch (Exception e) { report(e); }
        Action refresh = delegate {
            try { item.Checked = Enabled; }
            catch (Exception e) { item.Checked = false; report(e); }
        };
        refresh();
        item.Click += delegate {
            try { Set(!Enabled); }
            catch (Exception e) { report(e); }
            refresh();
        };
        var menu = item.Owner as ContextMenuStrip;
        if (menu != null) menu.Opening += delegate { refresh(); };
    }
}
