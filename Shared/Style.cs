using System;
using System.IO;
using System.Linq;
using System.Numerics;
using RectangleF = ExileCore2.Shared.RectangleF;

namespace PluginShared;

/// <summary>The look in one place: dark iron, bronze lines, colours, fonts and the recurring shapes.</summary>
public static class Style
{
    public static readonly Vector4 Iron = Rgb(0x17130e), IronLight = Rgb(0x2b2215), Deep = Rgb(0x14110d), Track = Rgb(0x3a3125);
    public static readonly Vector4 Bronze = Rgb(0x8a6a3a), BronzeLight = Rgb(0xa98245), BronzeDark = Rgb(0x3a2d19), Brass = Rgb(0xc79a55);
    public static readonly Vector4 Gold = Rgb(0xf0cd7c), Bone = Rgb(0xece3d0), Ash = Rgb(0xb9ac92), Sand = Rgb(0xd9c08c);
    public static readonly Vector4 Green = Rgb(0x8fe0a2), GreenDark = Rgb(0x1f5a33), GreenBorder = Rgb(0x7fd796), Red = Rgb(0xff9b8a);
    public static readonly Vector4 Fire = Rgb(0xff7a45), Cold = Rgb(0x6db7ff), Lightning = Rgb(0xffe066), Chaos = Rgb(0xd08bff);

    // The colour tiers: 1 green, 2 yellow, 3 blue, 4 red, 5 purple, 6 rainbow
    private static readonly Vector4[] Tiers = [Ash, Rgb(0x49dd6c), Rgb(0xffd93b), Rgb(0x4b9bff), Rgb(0xff5050), Rgb(0xc770ff)];

    public static Vector4 Rgb(int hex, float a = 1) => new((hex >> 16 & 255) / 255f, (hex >> 8 & 255) / 255f, (hex & 255) / 255f, a);
    public static uint Colour(Vector4 f) => ImGui.ColorConvertFloat4ToU32(f);
    public static Vector4 From(System.Drawing.Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);
    public static Vector4 Tier(int tier) => tier >= 6 ? Rainbow(0) : Tiers[Math.Max(0, tier)];
    public static Vector4 Element(string e) => e switch { "fire" => Fire, "cold" => Cold, "lightning" => Lightning, _ => Chaos };

    /// <summary>Moving rainbow colour. Offset 0 to 1 runs through all colours once.</summary>
    public static Vector4 Rainbow(float offset)
    {
        var h = (Environment.TickCount64 % 3000 / 3000f + offset) % 1f * 6;
        var x = 1 - Math.Abs(h % 2 - 1);
        var (r, g, b) = (int)h switch { 0 => (1f, x, 0f), 1 => (x, 1f, 0f), 2 => (0f, 1f, x), 3 => (0f, x, 1f), 4 => (x, 0f, 1f), _ => (1f, 0f, x) };
        return new Vector4(0.25f + 0.75f * r, 0.25f + 0.75f * g, 0.25f + 0.75f * b, 1);
    }

    #region Font

    private static ImFontPtr _text, _bold, _title;
    private static bool _attempted;

    /// <summary>Base size in pixels, from the settings.</summary>
    public static float Size = 18;
    public static bool OwnFont { get; private set; }

    /// <summary>
    /// Loads Calibri and Palatino from Windows. Must run inside a frame. If loading kills the tool, the marker file remains
    /// and the next start uses the font of the tool.
    /// </summary>
    public static unsafe void LoadFont(bool wanted, string markerFile)
    {
        if (_attempted || !wanted) return;
        _attempted = true;
        if (!ImGui.GetIO().BackendFlags.HasFlag(ImGuiBackendFlags.RendererHasTextures)) return; // older binding: fonts can only be loaded before the start
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        string[] files = [Path.Join(folder, "calibri.ttf"), Path.Join(folder, "calibrib.ttf"), Path.Join(folder, "pala.ttf")];
        if (File.Exists(markerFile) || !files.All(File.Exists)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(markerFile)!);
        File.WriteAllText(markerFile, "Own font could not be loaded last time. Delete this file to try again.");
        var fonts = ImGui.GetIO().Fonts;
        _text = fonts.AddFontFromFileTTF(files[0], 17);
        _bold = fonts.AddFontFromFileTTF(files[1], 17);
        _title = fonts.AddFontFromFileTTF(files[2], 22);
        OwnFont = !_text.IsNull && !_bold.IsNull && !_title.IsNull;
    }

    /// <summary>After a few frames without a crash the font counts as safe.</summary>
    public static void FontConfirmed(string markerFile)
    {
        if (OwnFont && File.Exists(markerFile)) File.Delete(markerFile);
    }

    public static Scope Text(float factor = 1) => Push(_text, factor);
    public static Scope Bold(float factor = 1) => Push(_bold, factor);
    public static Scope Title(float factor = 1.25f) => Push(_title, factor);

    private static Scope Push(ImFontPtr font, float factor)
    {
        // Without our own font only change the size, otherwise everything would stay the same size
        if (OwnFont) ImGui.PushFont(font, Size * factor);
        else ImGui.PushFont(default(ImFontPtr), ImGui.GetStyle().FontSizeBase * (factor is > 0.95f and < 1.1f ? 1 : factor));
        return new Scope(() => ImGui.PopFont());
    }

    public readonly struct Scope(Action end) : IDisposable
    {
        public void Dispose() => end?.Invoke();
    }

    #endregion

    #region Window

    /// <summary>Colours and spacing for a window in iron style. Call before ImGui.Begin, release after End.</summary>
    public static Scope Window(float opacity = 0.96f)
    {
        (ImGuiCol, Vector4)[] colours =
        [
            (ImGuiCol.WindowBg, Iron with { W = opacity }), (ImGuiCol.PopupBg, Iron with { W = 0.98f }), (ImGuiCol.ChildBg, default), (ImGuiCol.Border, Bronze), (ImGuiCol.Text, Bone), (ImGuiCol.Separator, Bronze),
            (ImGuiCol.TitleBg, Deep), (ImGuiCol.TitleBgActive, IronLight), (ImGuiCol.TitleBgCollapsed, Deep), (ImGuiCol.FrameBg, Deep), (ImGuiCol.FrameBgHovered, IronLight), (ImGuiCol.FrameBgActive, IronLight),
            (ImGuiCol.Button, IronLight), (ImGuiCol.ButtonHovered, Bronze), (ImGuiCol.ButtonActive, BronzeLight), (ImGuiCol.Header, IronLight), (ImGuiCol.HeaderHovered, BronzeDark), (ImGuiCol.HeaderActive, Bronze),
            (ImGuiCol.Tab, Iron), (ImGuiCol.TabHovered, Bronze), (ImGuiCol.TabSelected, IronLight), (ImGuiCol.TabSelectedOverline, Gold), (ImGuiCol.TabDimmed, Iron), (ImGuiCol.TabDimmedSelected, IronLight),
            (ImGuiCol.ScrollbarBg, default), (ImGuiCol.ScrollbarGrab, Bronze), (ImGuiCol.ScrollbarGrabHovered, BronzeLight), (ImGuiCol.ScrollbarGrabActive, Gold), (ImGuiCol.ResizeGrip, BronzeDark), (ImGuiCol.ResizeGripHovered, Bronze), (ImGuiCol.ResizeGripActive, Gold)
        ];
        foreach (var (what, colour) in colours) ImGui.PushStyleColor(what, colour);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(18, 14));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 1);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 9);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 4));
        return new Scope(() =>
        {
            ImGui.PopStyleVar(8);
            ImGui.PopStyleColor(colours.Length);
        });
    }

    /// <summary>Second, darker line inside the window border. Call after ImGui.Begin.</summary>
    public static void InnerBorder()
    {
        var (p, g) = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
        if (g.X > 30 && g.Y > 30) ImGui.GetWindowDrawList().AddRect(p + new Vector2(5), p + g - new Vector2(5), Colour(BronzeDark));
    }

    /// <summary>Line that fades out to the right.</summary>
    public static void Separator(float width)
    {
        ImGui.Dummy(new Vector2(1, 2));
        var p = ImGui.GetCursorScreenPos();
        uint left = Colour(Bronze), right = Colour(Bronze with { W = 0 });
        ImGui.GetWindowDrawList().AddRectFilledMultiColor(p, p + new Vector2(width, 1), left, right, right, left);
        ImGui.Dummy(new Vector2(width, 4));
    }

    public static void Bar(float width, float height, float share, Vector4 colour)
    {
        var p = ImGui.GetCursorScreenPos();
        var y = Math.Max(0, (ImGui.GetTextLineHeight() - height) / 2);
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(p + new Vector2(0, y), p + new Vector2(width, y + height), Colour(Track));
        if (share > 0) dl.AddRectFilled(p + new Vector2(0, y), p + new Vector2(Math.Max(2, width * Math.Clamp(share, 0, 1)), y + height), Colour(colour));
        ImGui.Dummy(new Vector2(width, ImGui.GetTextLineHeight()));
    }

    /// <summary>Six diamonds, as many filled as the rating is high.</summary>
    public static void Diamonds(int tier)
    {
        const float r = 5;
        var p = ImGui.GetCursorScreenPos() + new Vector2(0, ImGui.GetTextLineHeight() / 2);
        for (var i = 0; i < 6; i++)
            Diamond(ImGui.GetWindowDrawList(), p + new Vector2(r + i * 15, 0), r, i >= tier ? Track : tier >= 6 ? Rainbow(i / 6f) : Tier(tier));
        ImGui.Dummy(new Vector2(15 * 6 - 4, ImGui.GetTextLineHeight()));
    }

    private static void Diamond(ImDrawListPtr dl, Vector2 m, float r, Vector4 colour) =>
        dl.AddQuadFilled(m - new Vector2(0, r), m + new Vector2(r, 0), m + new Vector2(0, r), m - new Vector2(r, 0), Colour(colour));

    /// <summary>Text left, value right-aligned. The left text wraps if it is too long.</summary>
    public static void Line(string left, string right, float width, Vector4 colourLeft, Vector4 colourRight)
    {
        var start = ImGui.GetCursorPos();
        var slotId = string.IsNullOrEmpty(right) ? 0 : ImGui.CalcTextSize(right).X;
        ImGui.BeginGroup();
        NoteBox.Note(left, width - slotId - (slotId > 0 ? 12 : 0), colourLeft);
        ImGui.EndGroup();
        if (slotId <= 0) return;
        var end = ImGui.GetCursorPos();
        ImGui.SetCursorPos(new Vector2(start.X + width - slotId, start.Y));
        NoteBox.Text(right, colourRight);
        ImGui.SetCursorPos(end with { Y = Math.Max(end.Y, ImGui.GetCursorPos().Y) });
        ImGui.Dummy(Vector2.Zero);
    }

    /// <summary>Heading in the title font.</summary>
    public static void Heading(string text, Vector4? colour = null, float factor = 1.2f)
    {
        using (Title(factor)) NoteBox.Text(text, colour ?? Gold);
    }

    public static bool Button(string text, bool green = false, Vector2 size = default)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, green ? GreenDark : IronLight);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, green ? Rgb(0x2f8a4f) : Bronze);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, green ? GreenBorder : BronzeLight);
        ImGui.PushStyleColor(ImGuiCol.Border, green ? GreenBorder : BronzeLight);
        ImGui.PushStyleColor(ImGuiCol.Text, green ? Rgb(0xf1fff4) : Rgb(0xf4dca4));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8, 2));
        bool clicked;
        using (Bold(0.92f)) clicked = ImGui.Button(text, size);
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor(5);
        return clicked;
    }

    #endregion

    #region On top of the game

    /// <summary>The game's own tooltip in this frame. Everything in this section looks as if it was behind it. Null: none.</summary>
    public static RectangleF? GameTooltip;

    /// <summary>Draws on the game, but not where its tooltip is.</summary>
    private static void Draw(Vector2 min, Vector2 max, Action<ImDrawListPtr> shapes)
    {
        var canvas = ImGui.GetBackgroundDrawList();
        if (GameTooltip is not { } t || max.X <= t.Left || min.X >= t.Right || max.Y <= t.Top || min.Y >= t.Bottom)
        {
            shapes(canvas);
            return;
        }

        // ImGui can limit drawing to a rectangle but not cut one out. So draw once for each of the four areas around the tooltip
        min -= new Vector2(2);
        max += new Vector2(2);
        var (top, bottom) = (Math.Max(min.Y, t.Top), Math.Min(max.Y, t.Bottom));
        (Vector2 From, Vector2 To)[] areas = [(min, new(max.X, top)), (new(min.X, bottom), max), (new(min.X, top), new(Math.Min(max.X, t.Left), bottom)), (new(Math.Max(min.X, t.Right), top), new(max.X, bottom))];
        foreach (var (from, to) in areas)
        {
            if (to.X <= from.X || to.Y <= from.Y) continue;
            canvas.PushClipRect(from, to, true);
            shapes(canvas);
            canvas.PopClipRect();
        }
    }

    /// <summary>Corner brackets instead of a full frame: the item stays visible.</summary>
    public static void Corners(RectangleF r, int tier, Vector4? colour = null, float thickness = 3)
    {
        var l = Math.Clamp(Math.Min(r.Width, r.Height) * 0.26f, 10, 36);
        Vector2[] corners = [new(r.Left, r.Top), new(r.Right, r.Top), new(r.Right, r.Bottom), new(r.Left, r.Bottom)];
        for (var i = 0; i < 4; i++)
        {
            var (sx, sy) = (i is 0 or 3 ? 1 : -1, i < 2 ? 1 : -1);
            var f = Colour(colour ?? (tier >= 6 ? Rainbow(i / 4f) : Tier(tier)));
            RectOf(corners[i], corners[i] + new Vector2(l * sx, thickness * sy), f);
            RectOf(corners[i], corners[i] + new Vector2(thickness * sx, l * sy), f);
        }

        static void RectOf(Vector2 a, Vector2 b, uint f)
        {
            var (min, max) = (Vector2.Min(a, b), Vector2.Max(a, b));
            Draw(min, max, c =>
            {
                c.AddRectFilled(min - Vector2.One, max + Vector2.One, Colour(Deep with { W = 0.75f })); // dark edge, readable on any background
                c.AddRectFilled(min, max, f);
            });
        }
    }

    /// <summary>Small bronze sign with text. Anchor 0 to 1: which point of the sign lies on the position. Returns its size.</summary>
    public static Vector2 Sign(string text, Vector2 position, Vector2 anchor, Vector4 colour, float factor = 1, bool bold = false, Vector4? reason = null, Vector4? border = null)
    {
        using (bold ? Bold(factor) : Text(factor))
        {
            var t = ImGui.CalcTextSize(text);
            var g = t + new Vector2(12, 3);
            var p = position - g * anchor;
            p = new Vector2(MathF.Round(p.X), MathF.Round(p.Y));
            Draw(p, p + g, c =>
            {
                c.AddRectFilled(p, p + g, Colour(reason ?? Deep with { W = 0.95f }));
                c.AddRect(p, p + g, Colour(border ?? Rgb(0x6f5630)));
                c.AddText(p + new Vector2(6, 1), Colour(colour), text);
            });
            return g;
        }
    }

    /// <summary>Chevron up in a circle: better than the worn item.</summary>
    public static void Better(Vector2 centre, float radius)
    {
        var s = radius * 0.5f;
        Draw(centre - new Vector2(radius + 1), centre + new Vector2(radius + 1), c =>
        {
            c.AddCircleFilled(centre, radius, Colour(Deep));
            c.AddCircle(centre, radius, Colour(Gold), 24, 1.5f);
            c.AddLine(centre + new Vector2(-s, s * 0.45f), centre + new Vector2(0, -s * 0.65f), Colour(Gold), 2.4f);
            c.AddLine(centre + new Vector2(0, -s * 0.65f), centre + new Vector2(s, s * 0.45f), Colour(Gold), 2.4f);
        });
    }

    private static (Vector2 Min, Vector2 Max) CornersOf(RectangleF r) => (new Vector2(r.Left, r.Top), new Vector2(r.Right, r.Bottom));

    public static void Fill(RectangleF r, Vector4 colour)
    {
        var (min, max) = CornersOf(r);
        Draw(min, max, c => c.AddRectFilled(min, max, Colour(colour)));
    }

    public static void Outline(RectangleF r, Vector4 colour, float thickness = 1)
    {
        var (min, max) = CornersOf(r);
        Draw(min, max, c => c.AddRect(min, max, Colour(colour), 0, thickness, ImDrawFlags.None));
    }

    public static void Write(string text, Vector2 p, Vector4 colour) => Draw(p, p + ImGui.CalcTextSize(text), c => c.AddText(p, Colour(colour), text));

    /// <summary>Panel with a double line, for example for the verdict below the corpse.</summary>
    public static void Panel(RectangleF r)
    {
        Fill(r, Iron with { W = 0.96f });
        Outline(r, Bronze);
        Outline(new RectangleF(r.X - 4, r.Y - 4, r.Width + 8, r.Height + 8), BronzeDark);
    }

    #endregion
}
