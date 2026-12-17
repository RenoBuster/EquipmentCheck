using System;
using System.IO;

namespace PluginShared;

/// <summary>
/// Loading fonts happens in native code and could take the whole tool down. A file counts the attempts that never came to an end.
/// After two in a row the plugin stops trying, so nobody is locked out. A single one may just as well be a tool closed at the wrong moment.
/// </summary>
public static class FontMarker
{
    private const int Allowed = 2;

    /// <summary>Call right before loading. False: better not.</summary>
    public static bool Begin(string file)
    {
        var failed = Failed(file);
        if (failed >= Allowed) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"{failed + 1}\nSo often in a row the tool ended while the fonts of this plugin were being loaded. After {Allowed} times the font of the tool is used. Delete this file to try again.");
        return true;
    }

    /// <summary>Loading went well.</summary>
    public static void Done(string file)
    {
        if (File.Exists(file)) File.Delete(file);
    }

    // Older versions wrote no number and gave up after the first time: try again once
    private static int Failed(string file) => !File.Exists(file) ? 0 : int.TryParse(File.ReadAllText(file).Split('\n')[0].Trim(), out var n) ? Math.Max(0, n) : 1;
}
