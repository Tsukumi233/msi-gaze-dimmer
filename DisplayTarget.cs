using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

// The device path identifies a monitor connection, unlike the transient DISPLAY number.
internal sealed class DisplayTarget
{
    internal readonly string Id, Label;
    internal readonly IntPtr Monitor;
    internal readonly bool Auto, Legacy;

    internal DisplayTarget(IntPtr monitor, string path, string model, string display)
    {
        Monitor = monitor;
        string normalized = path.ToUpperInvariant();
        using (var sha = SHA256.Create())
            Id = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(normalized))).Replace("-", "");
        Label = display + " · " + model;
        string name = model.Trim().ToUpperInvariant();
        Auto = normalized.StartsWith(@"\\?\DISPLAY#MSI", StringComparison.Ordinal) || name.StartsWith("MSI ") ||
               name.StartsWith("MPG ") || name.StartsWith("MAG ") || name.StartsWith("MEG ") ||
               name.StartsWith("OPTIX ");
        // Only used to safely recover old restore.txt files that lack a connection ID.
        Legacy = normalized.Contains("#CND4DD3#");
    }

    internal static DisplayTarget Pick(IEnumerable<DisplayTarget> targets, string requested)
    {
        DisplayTarget result = null;
        foreach (var t in targets)
        {
            bool match = requested == "" ? t.Auto :
                         requested == "legacy" ? t.Legacy : t.Id == requested;
            if (!match) continue;
            if (result != null) return null;
            result = t;
        }
        return result;
    }
}
