using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PluginShared;
using static PluginShared.Hud;
using RectangleF = ExileCore2.Shared.RectangleF;
using static PluginShared.Texts;

namespace EquipmentCheck;

// Only draws the trade buttons. Where the links come from is in TradeOverlay.cs and CorpseOverlay.cs
public partial class EquipmentCheckCore
{
    private void DrawTradeButton(string slotId, RectangleF r, TradeLink exact, TradeLink wide, TradeLink unique, bool uniqueWorn,
        Dictionary<string, int> closable = null, bool recommended = false)
    {
        if (r.Width < 20) return;
        ButtonWindow("trade_" + slotId, r, () =>
        {
            if (unique != null && !uniqueWorn)
            {
                if (Style.Button("Unique##u" + slotId)) OpenLink(unique);
                if (ImGui.IsItemHovered()) Tip(() =>
                {
                    Style.Heading(unique.Title);
                    NoteBox.Text(L("The build uses this unique here. Click: find it on trade", "Der Build nutzt hier dieses Unique. Klick: auf der Trade-Seite suchen"), NoteBox.White);
                });
            }

            if (exact == null) return;
            if (Style.Button("Trade##t" + slotId, recommended)) OpenLink(exact);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) OpenLink(wide ?? exact);
            if (ImGui.IsItemHovered()) Tip(() => TradeContent(exact, wide, closable, recommended));
        });
    }

    private void DrawPriceButton(string id, RectangleF r, TradeLink link, TradeEstimate estimate)
    {
        if (r.Width < 20 || link == null) return;
        ButtonWindow("preis_" + id, r, () =>
        {
            if (Style.Button(L("Price", "Preis") + "##p" + id)) OpenLink(link);
            if (ImGui.IsItemHovered()) Tip(() =>
            {
                TradeEstimateContent(estimate);
                Style.Separator(300);
                NoteBox.Text(L("Click: what do similar items cost?", "Klick: Was kosten ähnliche Teile?"), NoteBox.White);
                foreach (var p in link.Required) NoteBox.Text("    " + p, NoteBox.Grey);
            });
        });
    }

    private void TradeContent(TradeLink link, TradeLink wide, Dictionary<string, int> closable, bool recommended)
    {
        const float width = 400;
        Style.Heading(L("Find a better item", "Besseres Teil suchen") + ": " + GearLogic.ClassDisplay(link.Title));
        if (_tradeHint.Length > 0) NoteBox.Text(_tradeHint, NoteBox.Red);
        if (_character?.Resistance is { } w && Settings.Trade.Gaps)
        {
            ResistanceBars(w, width);
            if (closable is { Count: > 0 })
                NoteBox.Text((recommended ? L("Good slot for your gaps: ", "Guter Platz für deine Lücken: ") : L("Possible here: ", "Hier möglich: ")) +
                              string.Join(", ", closable.Select(x => $"{Resistances.Name(x.Key)} +{x.Value}")), recommended ? NoteBox.Green : NoteBox.Grey);
        }

        Style.Separator(width);
        foreach (var p in link.Required) Style.Line(p, L("must have", "Pflicht"), width, NoteBox.Green, NoteBox.Grey);
        // Share: how much a usual roll contributes to the ideal item
        var highest = link.Mods.Select(m => m.Share).DefaultIfEmpty(1).Max();
        foreach (var m in link.Mods.DistinctBy(x => x.Text).Take(9))
        {
            var start = ImGui.GetCursorPosX();
            NoteBox.Text(Shorten(ModName(TradeSearch.Short(m.Text)), width - 150), NoteBox.White);
            ImGui.SameLine(start + width - 138);
            Style.Bar(100, 8, (float)(m.Share / highest), Resistances.All.FirstOrDefault(e => m.Text.StartsWith(Resistances.Name(e))) is { } e2 ? Style.Element(e2) : Style.Brass);
            ImGui.SameLine(start + width - 26);
            NoteBox.Text($"{m.Share,3:0}", NoteBox.White);
        }

        Style.Separator(width);
        NoteBox.Note(link.Worn > 0
            ? L($"Yours is worth {link.Worn:0} of 100, the search starts at {link.Minimum:0}. Only items you can wear, cheapest first.", $"Deins ist {link.Worn:0} von 100 wert, gesucht wird ab {link.Minimum:0}. Nur Tragbares, billigstes zuerst.")
            : L($"100 is an ideal item for your level, the search starts at {link.Minimum:0}. Only items you can wear, cheapest first.", $"100 ist ein Idealteil für dein Level, gesucht wird ab {link.Minimum:0}. Nur Tragbares, billigstes zuerst."), width, NoteBox.Grey);
        NoteBox.Note((link.Price > 0 ? L($"Up to {link.Price} Exalted. ", $"Bis {link.Price} Exalted. ") : "") + L("On the page, click \"Sum\" to see the strongest item first.", "Klick auf der Seite auf „Sum“, dann steht das stärkste Teil oben."), width, NoteBox.Blue);
        if (link.Price > 0) NoteBox.Note(L("No results? Then nothing better is for sale at this price.", "Keine Treffer? Dann gibt es für dieses Geld gerade nichts Besseres."), width, NoteBox.Grey);
        if (wide != null) NoteBox.Text(L("Right click: wider search", "Rechtsklick: breiter suchen") + L($", from {wide.Minimum:0}", $", ab {wide.Minimum:0}") +
                                         (wide.Price > 0 ? L($", up to {wide.Price} Exalted", $", bis {wide.Price} Exalted") : L(", any price", ", jeder Preis")), NoteBox.Grey);
    }

    /// <summary>Four small bars: what you have and what is missing to the maximum.</summary>
    private static void ResistanceBars(Resistances w, float width)
    {
        var column = (width - 36) / 4;
        var start = ImGui.GetCursorPos();
        for (var i = 0; i < 4; i++)
        {
            var e = Resistances.All[i];
            ImGui.SetCursorPos(start + new Vector2(i * (column + 12), 0));
            ImGui.BeginGroup();
            Style.Line(Resistances.Name(e), w.Effective(e).ToString(), column, NoteBox.Grey, w.Gap(e) > 0 ? NoteBox.White : NoteBox.Green);
            Style.Bar(column, 5, w.Effective(e) / (float)Math.Max(1, w.Max.GetValueOrDefault(e, 75)), Style.Element(e));
            ImGui.EndGroup();
        }
    }

    /// <summary>Shortens a text until it fits the width.</summary>
    private static string Shorten(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width) return text;
        while (text.Length > 4 && ImGui.CalcTextSize(text + "...").X > width) text = text[..^1];
        return text.TrimEnd() + "...";
    }

    /// <param name="alreadyShown">Mods that appear further up in the same hint</param>
    private static void TradeEstimateContent(TradeEstimate h, IEnumerable<string> alreadyShown = null)
    {
        if (h.PriceExalted is { } price) NoteBox.Text(L("Market price: ", "Marktpreis: ") + $"~{price:0.#} ex", NoteBox.Gold);
        else
            NoteBox.Text(h.Tier switch
            {
                3 => L("$$$  looks valuable", "$$$  sieht wertvoll aus"), 2 => L("$$  good chance to sell", "$$  lässt sich gut verkaufen"),
                1 => h.LevelOnly ? L("$  strong for its level", "$  stark für sein Level") : L("$  might sell", "$  lässt sich vielleicht verkaufen"),
                _ => L("no sought-after mods", "keine gefragten Mods")
            }, h.Tier > 0 ? NoteBox.Gold : NoteBox.Grey);
        foreach (var t in h.Parts.Where(t => alreadyShown?.Contains(t.Line) != true).Take(5)) NoteBox.Text($"    {t.Line}" + (t.Height > 0.9 ? L("  (top roll)", "  (Spitzenwurf)") : ""), t.Height > 0.75 ? NoteBox.Green : NoteBox.Grey);
    }

    private static void Tip(Action content)
    {
        using var style = Style.Window(0.97f);
        using var font = Style.Text();
        ImGui.BeginTooltip();
        Style.InnerBorder();
        content();
        ImGui.EndTooltip();
    }

    private readonly Dictionary<string, Vector2> _buttonSizes = [];

    // Bottom centre of the slot. Only the button itself catches the mouse, the rest of the slot stays free for the game
    private void ButtonWindow(string id, RectangleF r, Action content)
    {
        var size = _buttonSizes.GetValueOrDefault(id, new Vector2(64, 24));
        var place = new RectangleF(r.X + (r.Width - size.X) / 2, r.Bottom - 2 - size.Y, size.X, size.Y);
        if (IsUnderMouse(place)) _onButton = true;
        else if (Style.GameTooltip is { } tooltip && NoteBox.Overlap(tooltip, place)) return; // would be on top of it
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove |
                                       ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        ImGui.SetNextWindowPos(new Vector2(r.X + r.Width / 2, r.Bottom - 2), ImGuiCond.Always, new Vector2(0.5f, 1));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(2, 1));
        var pending = ImGui.Begin("##equipmentcheck_" + id, flags);
        ImGui.PopStyleVar(3);
        try
        {
            if (pending) Safely("Trade button", content);
            _buttonSizes[id] = ImGui.GetWindowSize();
        }
        finally
        {
            ImGui.End();
        }
    }

    /// <summary>Mark for an item from the corpse: frame by benefit for the build, trade value at the bottom right.</summary>
    private void DrawCorpseMark(RectangleF r, Rating b, bool better, TradeEstimate h, bool wearable)
    {
        if (b is { Tier: > 0 }) DrawGearFrame(r, b, better);
        else if (h.Tier > 0) Style.Outline(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), Style.BronzeLight);
        if (b is { Tier: > 0 } && !wearable) Sign(L("can't wear yet", "noch nicht tragbar"), new Vector2(r.X + r.Width / 2, r.Y + r.Height / 2), Style.Ash);
        if (h.Tier == 0) return;
        Style.Sign(h.PriceExalted is { } p ? $"{p:0.#} ex" : h.Signs, new Vector2(r.Right - 5, r.Y + 5), new Vector2(1, 0), Style.Gold, r.Width < 90 ? 0.85f : 1, true);
    }

    /// <param name="choice">A pile you take one item from: the best is named as the pick</param>
    private void DrawCorpseVerdict(RectangleF window, List<string> forYou, List<string> sell, bool choice = false)
    {
        var columns = new List<(string Title, string Text, Vector4 Colour)>();
        if (forYou.Count > 0) columns.Add((choice ? L("Best for you", "Am besten für dich") : L("For you", "Für dich"), string.Join(", ", forYou), Style.Green));
        if (sell.Count > 0) columns.Add((choice ? L("Most valuable", "Am wertvollsten") : L("To sell", "Zum Verkaufen"), string.Join(", ", sell), Style.Gold));
        if (columns.Count == 0) columns.Add((choice ? L("Choice", "Auswahl") : L("Corpse", "Leiche"), L("Nothing special in here", "Hier ist nichts Besonderes dabei"), Style.Ash));

        float Width((string Title, string Text, Vector4 Colour) s)
        {
            using (Style.Text()) return Math.Max(90, ImGui.CalcTextSize(s.Text).X) + 32;
        }

        var widths = columns.Select(Width).ToList();
        var panel = new RectangleF(window.X + (window.Width - widths.Sum()) / 2, window.Bottom + 12, widths.Sum(), 54);
        Style.Panel(panel);
        var x = panel.X;
        for (var i = 0; i < columns.Count; i++)
        {
            using (Style.Title(0.95f)) Style.Write(columns[i].Title, new Vector2(x + 16, panel.Y + 6), columns[i].Colour);
            using (Style.Text()) Style.Write(columns[i].Text, new Vector2(x + 16, panel.Y + 28), Style.Bone);
            x += widths[i];
            if (i < columns.Count - 1) Style.Fill(new RectangleF(x, panel.Y + 8, 1, panel.Height - 16), Style.Bronze);
        }
    }
}
