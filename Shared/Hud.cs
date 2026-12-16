using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using ExileCore2;
using ExileCore2.PoEMemory;
using RectangleF = ExileCore2.Shared.RectangleF;

namespace PluginShared;

/// <summary>Small helpers for drawing on top of the game. Use with "using static PluginShared.Hud".</summary>
public static class Hud
{
    public static bool IsUnderMouse(RectangleF r) => r.Width > 1 && r.Contains(Input.MousePosition);
    public static bool IsOpen(Element e) => e is { Address: not 0, IsVisible: true };
    public static Vector2 ScreenSize(GameController gc) => gc.Window.GetWindowRectangleTimeCache.Size;

    /// <summary>Box next to the game's own tooltip, or next to the mouse if there is none.</summary>
    public static void DrawNoteBox(GameController gc, string id, float opacity, Action content)
    {
        var (mouse, screen) = (Input.MousePosition, ScreenSize(gc));
        var avoid = new RectangleF(mouse.X - 10, mouse.Y - 10, 40, 40);
        var hover = gc.IngameState.UIHover is { Address: not 0 } h ? h : gc.IngameState.UIHoverElement;
        if (hover is { Address: not 0 } && hover.Tooltip is { Address: not 0, IsVisible: true } tip &&
            tip.GetClientRectCache is { Width: > 40, Height: > 20 } r && r.Width < screen.X * 0.7f) avoid = r;
        NoteBox.Box(id, avoid, screen, opacity, content);
    }
}

/// <summary>Runs each part of the plugin on its own, so one failure never takes the others down.</summary>
public class SafeRunner(Action<string> log)
{
    private readonly Dictionary<string, DateTime> _errorTimes = [];

    public void Run(string area, Action action)
    {
        try { action(); }
        catch (Exception ex) { Report(area, ex); }
    }

    // The same error at most once a minute, otherwise the log fills up
    public void Report(string area, Exception ex)
    {
        if (_errorTimes.TryGetValue(area, out var time) && DateTime.UtcNow - time < TimeSpan.FromMinutes(1)) return;
        _errorTimes[area] = DateTime.UtcNow;
        log($"{area}: {ex}");
    }
}

/// <summary>Loads the font in the first frame and confirms it after 200 frames without a crash.</summary>
public class FontLoader(string configFolder)
{
    private int _frames;

    public void Frame(bool ownFont)
    {
        if (_frames > 200) return;
        _frames++;
        var markerFile = Path.Join(configFolder, "font-loading.txt");
        if (_frames == 1) Style.LoadFont(ownFont, markerFile);
        if (_frames == 200) Style.FontConfirmed(markerFile);
    }
}
