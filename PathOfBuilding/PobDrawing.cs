using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PluginShared;
using RectangleF = ExileCore2.Shared.RectangleF;
using static PluginShared.Texts;

namespace EquipmentCheck;

/// <param name="Gain">The item as it is</param>
/// <param name="LikeOld">With runes and quality of the worn item. Null: no difference</param>
public record PobAnswer(string SlotId, PobGain Gain, PobGain LikeOld)
{
    public static readonly PobAnswer Running = new(null, null, null);
}

public class CopiedItem(PobText.CopiedText part)
{
    public PobText.CopiedText Part = part;
    public PobAnswer Answer;
    public int Version;
}

// Drawing only. The calculation is in PobCalculator.cs, the queries in PobOverlay.cs
public partial class EquipmentCheckCore
{
    private static Vector4 GainColour(double points) => points > 0.5 ? Style.Green : points < -0.5 ? Style.Red : Style.Ash;

    private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>Block below the hint for an item: real numbers against what is worn.</summary>
    private static void PobContent(PobAnswer a, float width)
    {
        if (a == null) return;
        Style.Separator(width);
        if (a.Gain is not { } g)
        {
            NoteBox.Text(L("Path of Building is calculating", "Path of Building rechnet"), NoteBox.Grey);
            return;
        }

        if (g.Error == null)
        {
            var against = a.SlotId switch { "Ring1" => L("your left ring", "deinen linken Ring"), "Ring2" => L("your right ring", "deinen rechten Ring"), _ => L("your item", "dein Teil") };
            NoteBox.Text(L($"Path of Building, against {against}", $"Path of Building, gegen {against}"), NoteBox.Grey);
        }

        GainLines(a, width);
    }

    private static void GainLines(PobAnswer a, float width)
    {
        var g = a.Gain;
        if (g.Error != null)
        {
            NoteBox.Text(L("Path of Building cannot read this item", "Path of Building kann dieses Teil nicht lesen"), NoteBox.Grey);
            return;
        }

        GainSigns(g);
        // A freshly bought item rarely has the same runes. Without this line a good item would look bad
        if (a.LikeOld is { Error: null } w && Math.Abs(w.Points - g.Points) >= 1) ChipLine(L("with your runes and quality", "mit deinen Runen und deiner Qualität"), Gains(w, 0), width);
        if (g.Unwearable) NoteBox.Note(L("Your attributes would no longer be enough for all your gear and gems.", "Deine Attribute würden nicht mehr für alle Teile und Gems reichen."), width, NoteBox.Red);
        // Effects that depend on the fight: how often you are hit, how many enemies die
        if (g.Estimated is { } e && Math.Abs(e.Points - g.Points) >= 1) ChipLine(L("with what depends on the fight", "mit dem, was vom Kampf abhängt"), Gains(e, 0), width);
        if (g.MissingSpirit > 0) NoteBox.Note(L($"{g.MissingSpirit} Spirit would be missing for what you use now.", $"Dir würden {g.MissingSpirit} Spirit für das fehlen, was du jetzt nutzt."), width, NoteBox.Red);
        OpenLines(g.Open, width);
        if (g.Unread > 0 && g.Open.Count == 0) NoteBox.Note(g.Unread == 1 ? L("One mod is unknown to it, the item may be better.", "Einen Mod kennt es nicht, das Teil kann besser sein.") : L($"{g.Unread} mods are unknown to it, the item may be better.", $"{g.Unread} Mods kennt es nicht, das Teil kann besser sein."), width, NoteBox.Grey);
        if (g.OldOpen.Count > 0) NoteBox.Note(L("Your own unique has effects without a number, it may be better.", "Dein eigenes Unique hat Effekte ohne Zahl, es kann besser sein."), width, NoteBox.Grey);
        else if (g.OldUnread > 0) NoteBox.Note(L("Your own item has mods it does not know, yours may be better.", "Dein eigenes Teil hat Mods, die es nicht kennt. Deins kann besser sein."), width, NoteBox.Grey);
    }

    /// <summary>The signs of the gear check, on a line of their own. No difference: said in words.</summary>
    private static void GainSigns(PobGain g)
    {
        var gains = Gains(g, 0);
        if (gains.Count == 0)
        {
            NoteBox.Text(L("No difference", "Kein Unterschied"), NoteBox.Grey);
            return;
        }

        var p = ImGui.GetCursorScreenPos();
        float width;
        using (Style.Bold(0.95f)) width = DrawGains(gains, p + new Vector2(0, ImGui.GetTextLineHeight() / 2 + 1), false);
        ImGui.Dummy(new Vector2(width, ImGui.GetTextLineHeight() + 2));
    }

    /// <summary>What a unique does that no number contains.</summary>
    private static void OpenLines(IReadOnlyList<string> lines, float width)
    {
        if (lines.Count == 0) return;
        NoteBox.Text(L("Not in these numbers:", "Nicht in diesen Zahlen:"), NoteBox.Grey);
        foreach (var z in lines.Take(3)) NoteBox.Note("  " + z, width, NoteBox.Gold);
        if (lines.Count > 3) NoteBox.Text(L($"  and {lines.Count - 3} more", $"  und {lines.Count - 3} weitere"), NoteBox.Grey);
    }

    /// <summary>The item you came for in a player's stall: strong frame and, if known, what it brings.</summary>
    private static void DrawTargetItem(RectangleF r, PobAnswer a)
    {
        if (r.Width < 4) return;
        // Pulses slowly, so it stands out even in a full stall
        var pulse = 0.5f + 0.5f * (float)Math.Sin(Environment.TickCount64 / 260.0);
        for (var i = 0; i < 3; i++) Style.Outline(new RectangleF(r.X - 2 - i * 2, r.Y - 2 - i * 2, r.Width + 4 + i * 4, r.Height + 4 + i * 4), Style.Gold with { W = (1 - i * 0.3f) * (0.55f + 0.45f * pulse) }, 2);
        var points = a?.Gain is { Error: null } g ? g.Points : (double?)null;
        var text = L("your item", "dein Teil") + (points is null ? "" : ": " + PobText.Short(a.Gain));
        float half;
        using (Style.Bold()) half = ImGui.CalcTextSize(text).X / 2 + 12;
        var centre = Math.Clamp(r.X + r.Width / 2, half, Math.Max(half, ImGui.GetIO().DisplaySize.X - half));
        Style.Sign(text, new Vector2(centre, r.Y - 10), new Vector2(0.5f, 1), points is { } p ? GainColour(p) : Style.Gold, 1, true);
    }

    /// <summary>One line: what was used for the calculation, or why it is still an estimate.</summary>
    /// <param name="state">Null: switched off</param>
    private static (string Text, Vector4 Colour) PobFooter(PobCalculator.CoreState? state, PobModel model, bool measured, bool english)
    {
        if (state is null) return (L("Estimate. Turn on Path of Building in the settings for exact numbers.", "Schätzung. Für genaue Zahlen Path of Building in den Einstellungen einschalten."), NoteBox.Grey);
        if (state == PobCalculator.CoreState.Missing) return (L("Estimate. The calculation core is missing, see the README.", "Schätzung. Der Rechenkern fehlt, siehe README."), NoteBox.Grey);
        if (!english) return (L("Estimate. Path of Building needs an English game client.", "Schätzung. Path of Building braucht ein englisches Spiel."), NoteBox.Grey);
        if (state == PobCalculator.CoreState.Error) return (L("Estimate. Path of Building failed, see the log.", "Schätzung. Path of Building hatte einen Fehler, siehe Log."), NoteBox.Red);
        if (!measured || model == null) return (L("Estimate. Path of Building is calculating your character.", "Schätzung. Path of Building berechnet gerade deinen Charakter."), NoteBox.Gold);
        if (model.Skill == null) return (L("Path of Building found no skill that deals damage. Only survival counts.", "Path of Building fand keine Fähigkeit mit Schaden. Es zählt nur das Überleben."), NoteBox.Gold);
        if (model.UnknownSummons is { } kind) return (kind == "beast"
            ? L("Your tamed beast is not counted yet. Summon it, then the plugin sees which monster it is.", "Deine gezähmte Bestie zählt noch nicht mit. Beschwöre sie, dann sieht das Plugin, welches Monster es ist.")
            : L("Your Spectres are not counted yet. Summon them, then the plugin sees which monster they are.", "Deine Spectres zählen noch nicht mit. Beschwöre sie, dann sieht das Plugin, welches Monster es ist."), NoteBox.Gold);
        if (model.MatchQuality < 0.85) return (L($"Measured for {model.Skill}, but Path of Building only matches your character to {model.MatchQuality * 100:0}%. Treat the numbers as a guide.", $"Gemessen für {model.Skill}, aber Path of Building trifft deinen Charakter nur zu {model.MatchQuality * 100:0}%. Nimm die Zahlen als Anhalt."), NoteBox.Gold);
        return (L($"Measured with Path of Building for {model.Skill}.", $"Gemessen mit Path of Building für {model.Skill}."), NoteBox.Grey);
    }

    /// <summary>Copied items compared, the best on top. False if the list should be cleared.</summary>
    private bool DrawCopies(List<CopiedItem> parts, bool ready)
    {
        const float width = 430;
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        var keep = true;
        ImGui.SetNextWindowPos(new Vector2(60, 120), ImGuiCond.FirstUseEver);
        using var style = Style.Window(Settings.Notes.Opacity);
        using var font = Style.Text();
        try
        {
            if (!ImGui.Begin("##equipmentcheck_copies", flags)) return true;
            Style.InnerBorder();
            Style.Heading(L("Copied items", "Kopierte Teile"));
            ImGui.SameLine(ImGui.GetStyle().WindowPadding.X + width - 70);
            if (Style.Button(L("Clear", "Leeren") + "##copies", false, new Vector2(70, 26))) keep = false;
            NoteBox.Text(ready ? L("Best first, against what you wear", "Bestes zuerst, gegen dein Getragenes") : L("Path of Building is calculating your character", "Path of Building berechnet gerade deinen Charakter"), NoteBox.Grey);
            double Value(CopiedItem k) => k.Answer?.Gain is { Error: null } g ? Math.Max(g.Points, k.Answer.LikeOld?.Points ?? g.Points) : -1000;
            foreach (var k in parts.OrderByDescending(Value))
            {
                Style.Separator(width);
                NoteBox.Text(Shorten(k.Part.Name, width - 10), NoteBox.White);
                if (k.Answer == null) NoteBox.Text(L("calculating", "wird gerechnet"), NoteBox.Grey);
                else GainLines(k.Answer, width);
            }
        }
        finally
        {
            ImGui.End();
        }

        return keep;
    }
}
