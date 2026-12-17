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

    private static Element Hovered(GameController gc) => gc.IngameState.UIHover is { Address: not 0 } h ? h : gc.IngameState.UIHoverElement;

    /// <summary>The game's own tooltip. Nothing can be drawn below it, so whatever lies there has to make room. Null: none.</summary>
    public static RectangleF? GameTooltip(GameController gc) =>
        Hovered(gc) is { Address: not 0 } hover && hover.Tooltip is { Address: not 0, IsVisible: true } tip &&
        tip.GetClientRectCache is { Width: > 40, Height: > 20 } r && r.Width < ScreenSize(gc).X * 0.7f ? r : null;

    /// <summary>Box next to the game's own tooltip, or next to the mouse if there is none. It does not cover what is under the mouse.</summary>
    /// <param name="onButton">The mouse is on one of our buttons: rather no box than one on top of the button</param>
    public static void DrawNoteBox(GameController gc, string id, float opacity, Action content, bool onButton = false)
    {
        var (mouse, screen) = (Input.MousePosition, ScreenSize(gc));
        var atMouse = new RectangleF(mouse.X - 10, mouse.Y - 10, 40, 40);
        var keepFree = Hovered(gc) is { Address: not 0 } hover && hover.GetClientRectCache is { Width: > 10 and < 500, Height: > 10 and < 600 } r && r.Contains(mouse) ? r : atMouse;
        NoteBox.Box(id, GameTooltip(gc) ?? atMouse, screen, opacity, content, keepFree, onButton);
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

/// <summary>Loads the font in the first frame. It counts as safe after a few frames, or when the plugin is closed in an orderly way.</summary>
public class FontLoader(string configFolder)
{
    private int _frames;

    private string MarkerFile => Path.Join(configFolder, "font-loading.txt");

    public void Frame(bool ownFont)
    {
        if (_frames > 60) return;
        _frames++;
        if (_frames == 1) Style.LoadFont(ownFont, MarkerFile);
        if (_frames == 60) Closed();
    }

    /// <summary>Call when the plugin is closed or reloaded, e.g. after an update. Whoever gets here has not crashed.</summary>
    public void Closed()
    {
        if (Style.OwnFont) FontMarker.Done(MarkerFile);
    }
}
