using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using ExileCore2;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.Elements;
using RectangleF = ExileCore2.Shared.RectangleF;

namespace PluginShared;

/// <summary>Small helpers for drawing on top of the game. Use with "using static PluginShared.Hud".</summary>
public static class Hud
{
    public static bool IsUnderMouse(RectangleF r) => r.Width > 1 && r.Contains(Input.MousePosition);
    public static bool IsOpen(Element e) => e is { Address: not 0, IsVisible: true };
    public static Vector2 ScreenSize(GameController gc) => gc.Window.GetWindowRectangleTimeCache.Size;

    private static Element Hovered(GameController gc) => gc.IngameState.UIHover is { Address: not 0 } h ? h : gc.IngameState.UIHoverElement;

    private static readonly Stopwatch Missing = new();
    private static int _reported;

    /// <summary>The game's own tooltip. Nothing can be drawn below it, so whatever lies there has to make room. Null: none.</summary>
    public static RectangleF? GameTooltip(GameController gc)
    {
        // Which of these ways works has changed with updates of the game and of the tool. The first visible one counts
        foreach (var (_, find) in WaysToTooltip)
        {
            if (Try(() => find(gc)) is not { Address: not 0 } tip || !Try(() => tip.IsVisible)) continue;
            var r = Try(tip.GetClientRect);
            if (IsPlausible(r, ScreenSize(gc))) return r;
        }

        return null;
    }

    /// <summary>Tooltip of an element that certainly shows one. In the passive tree the game reports it as hidden although it is there.</summary>
    public static RectangleF? TooltipOf(Element e, GameController gc) =>
        Try(() => e?.Tooltip) is { Address: not 0 } tip && Try(tip.GetClientRect) is var r && IsPlausible(r, ScreenSize(gc)) ? r : null;

    /// <summary>
    /// The area our drawings have to leave out in this frame. If there must be a tooltip but none is found, that is everything:
    /// rather nothing for a moment than something on top of the text the player wants to read.
    /// </summary>
    /// <param name="overItem">The mouse is on an item in an open window, so the game shows a tooltip</param>
    /// <param name="log">Gets a description of what was found, a few times at most</param>
    public static RectangleF? KeepFree(GameController gc, bool overItem, Action<string> log)
    {
        var found = GameTooltip(gc);
        if (found != null || !overItem)
        {
            Missing.Reset();
            return found;
        }

        Missing.Start();
        // The tooltip appears a little after the mouse arrives. Only what stays missing is worth a line
        if (Missing.ElapsedMilliseconds > 700 && _reported < 3)
        {
            _reported++;
            Missing.Restart();
            log("The tooltip of the game was not found: " + DescribeWays(gc));
        }

        var screen = ScreenSize(gc);
        return new RectangleF(0, 0, screen.X, screen.Y);
    }

    /// <summary>What each way to the tooltip leads to right now. For the log, when something has to be repaired.</summary>
    public static string DescribeWays(GameController gc) => string.Join("; ", WaysToTooltip.Select(w => w.Name + " " + Describe(Try(() => w.Find(gc)))));

    private static readonly (string Name, Func<GameController, Element> Find)[] WaysToTooltip =
    [
        ("UIHover.Tooltip", gc => gc.IngameState.UIHover?.Tooltip),
        ("UIHoverElement.Tooltip", gc => gc.IngameState.UIHoverElement?.Tooltip),
        ("item.Tooltip", gc => Hovered(gc)?.AsObject<HoverItemIcon>()?.Tooltip),
        ("item.ItemFrame", gc => Hovered(gc)?.AsObject<HoverItemIcon>()?.ItemFrame),
        ("parent.Tooltip", gc => Hovered(gc)?.Parent?.Tooltip)
    ];

    // Larger than a speck, not the whole screen, and somewhere on it
    private static bool IsPlausible(RectangleF r, Vector2 screen) => r.Width > 40 && r.Height > 20 && r.Width < screen.X * 0.95f && r.Height < screen.Y * 1.1f
        && r.Right > 0 && r.Bottom > 0 && r.Left < screen.X && r.Top < screen.Y;

    private static string Describe(Element e)
    {
        if (e is not { Address: not 0 }) return "none";
        var r = Try(e.GetClientRect);
        return $"{(Try(() => e.IsVisible) ? "visible" : Try(() => e.IsVisibleLocal) ? "only itself visible" : "hidden")} at {r.X:0},{r.Y:0} size {r.Width:0}x{r.Height:0}";
    }

    private static T Try<T>(Func<T> read)
    {
        try { return read(); }
        catch (Exception) { return default; }
    }

    /// <summary>Box next to the game's own tooltip, or next to the mouse if there is none. It does not cover what is under the mouse.</summary>
    /// <param name="onButton">The mouse is on one of our buttons: rather no box than one on top of the button</param>
    public static void DrawNoteBox(GameController gc, string id, float opacity, Action content, bool onButton = false)
    {
        var (mouse, screen) = (Input.MousePosition, ScreenSize(gc));
        var atMouse = new RectangleF(mouse.X - 10, mouse.Y - 10, 40, 40);
        var keepFree = Hovered(gc) is { Address: not 0 } hover && hover.GetClientRectCache is { Width: > 10 and < 500, Height: > 10 and < 600 } r && r.Contains(mouse) ? r : atMouse;
        var tooltip = GameTooltip(gc) ?? (Style.GameTooltip is { } known && IsPlausible(known, screen) ? known : null);
        NoteBox.Box(id, tooltip ?? atMouse, screen, opacity, content, keepFree, onButton);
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
