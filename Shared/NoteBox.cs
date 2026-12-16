using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.RegularExpressions;
using RectangleF = ExileCore2.Shared.RectangleF;

namespace PluginShared;

/// <summary>Draws notes in colour and with line breaks, in a window or as a box next to the game tooltip.</summary>
public static partial class NoteBox
{
    /// <summary>Own prefix per plugin: all plugins share one ImGui context, equal window names would merge.</summary>
    public static string Prefix = "plugin";

    public static readonly Vector4 Gold = Style.Gold, Green = Style.Green, Red = Style.Red, Grey = Style.Ash, White = Style.Bone, Blue = Style.Sand;

    private static readonly Dictionary<string, List<List<Piece>>> Parsed = [];
    private static readonly Dictionary<string, Vector2> Sizes = [];

    // Deliberately TextUnformatted: ImGui.Text would read "%" in notes ("+19% damage") as a format character
    public static void Text(string text, Vector4 colour)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, colour);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    public static void Note(string note, float width, Vector4? baseColour = null)
    {
        if (string.IsNullOrWhiteSpace(note)) return;
        if (!Parsed.TryGetValue(note, out var lines))
        {
            if (Parsed.Count > 2000) Parsed.Clear();
            Parsed[note] = lines = Markup.Lines(note);
        }

        foreach (var line in lines)
        {
            if (line.Count == 0)
            {
                ImGui.Dummy(new Vector2(1, ImGui.GetTextLineHeight() * 0.4f));
                continue;
            }

            var x = 0f;
            foreach (var piece in line)
            foreach (Match m in WordRegex().Matches(piece.Text))
            {
                var word = m.Value;
                var w = ImGui.CalcTextSize(word).X;
                if (x > 0 && x + w > width)
                {
                    x = 0;
                    if (string.IsNullOrWhiteSpace(word)) continue;
                }

                if (x > 0) ImGui.SameLine(0, 0);
                Text(word, piece.Colour ?? baseColour ?? White);
                x += w;
            }
        }
    }

    /// <summary>Box that ignores the mouse and does not cover the game tooltip. It lies above all other windows.</summary>
    /// <param name="keepFree">What should stay visible as well, e.g. the slot under the mouse</param>
    /// <param name="orNothing">If that is impossible, draw nothing at all</param>
    public static void Box(string id, RectangleF avoid, Vector2 screenSize, float opacity, Action content, RectangleF? keepFree = null, bool orNothing = false)
    {
        // Tooltip: ImGui draws such windows in a layer of their own. Otherwise whatever was clicked last would be on top
        const ImGuiWindowFlags flags = ImGuiWindowFlags.Tooltip | ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.AlwaysAutoResize |
                                       ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        var size = Sizes.GetValueOrDefault(id, new Vector2(380, 160));
        var place = Place(avoid, size, screenSize, keepFree);
        if (orNothing && keepFree is { } free && Overlap(new RectangleF(place.X, place.Y, size.X, size.Y), free)) return;
        ImGui.SetNextWindowPos(place, ImGuiCond.Always);
        using var style = Style.Window(opacity);
        using var font = Style.Text();
        try
        {
            if (!ImGui.Begin($"##{Prefix}_{id}", flags)) return;
            Style.InnerBorder();
            content();
            Sizes[id] = ImGui.GetWindowSize();
        }
        finally
        {
            ImGui.End();
        }
    }

    public static bool Overlap(RectangleF a, RectangleF b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    /// <summary>Right of the tooltip, otherwise left, below or above. Always on screen, and if possible not on top of what should stay visible.</summary>
    public static Vector2 Place(RectangleF avoid, Vector2 g, Vector2 screen, RectangleF? keepFree = null)
    {
        const float border = 8;
        float ClampX(float x) => Math.Clamp(x, border, Math.Max(border, screen.X - g.X - border));
        float ClampY(float y) => Math.Clamp(y, border, Math.Max(border, screen.Y - g.Y - border));

        var last = new Vector2(ClampX(avoid.Left), ClampY(avoid.Top - border - g.Y));
        (bool Fits, Vector2 Position)[] places =
        [
            (avoid.Right + border + g.X <= screen.X, new Vector2(avoid.Right + border, ClampY(avoid.Top))),
            (avoid.Left - border - g.X >= 0, new Vector2(avoid.Left - border - g.X, ClampY(avoid.Top))),
            (avoid.Bottom + border + g.Y <= screen.Y, new Vector2(ClampX(avoid.Left), avoid.Bottom + border)),
            (avoid.Bottom + border + g.Y <= screen.Y, new Vector2(ClampX(avoid.Right - g.X), avoid.Bottom + border)),
            (avoid.Top - border - g.Y >= 0, last),
            (avoid.Top - border - g.Y >= 0, new Vector2(ClampX(avoid.Right - g.X), avoid.Top - border - g.Y))
        ];
        foreach (var free in new[] { keepFree, null })
        foreach (var (fits, position) in places)
            if (fits && (free is not { } f || !Overlap(new RectangleF(position.X, position.Y, g.X, g.Y), f))) return position;
        return last;
    }

    [GeneratedRegex(@"\S+\s*|\s+")]
    private static partial Regex WordRegex();
}
