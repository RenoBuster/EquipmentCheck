using System;
using System.Linq;
using System.Numerics;
using PluginShared;
using RectangleF = ExileCore2.Shared.RectangleF;
using static PluginShared.Texts;

namespace EquipmentCheck;

/// <summary>Result for one offered item.</summary>
public record struct RewardMark
{
    public Rating Gear;
    public bool Best, Better, TypeFits;
    public readonly bool Empty => Gear is not { Tier: > 0 } && !TypeFits;
}

// Drawing only. The reading of the items is in GearOverlay.cs and RewardOverlay.cs
public partial class EquipmentCheckCore
{
    private void DrawGearFrame(RectangleF r, Rating b, bool better)
    {
        if (r.Width < 4 || b.Tier == 0) return;
        var inner = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
        Style.Corners(inner, b.Tier, thickness: Settings.Gear.FrameThickness);
        var left = new Vector2(inner.X + 4, inner.Y + 4);
        if (Settings.Gear.Number)
            left.X += Style.Sign(b.IsBuildUnique ? "!" : b.Tier.ToString(), left, Vector2.Zero, Style.Tier(b.Tier), r.Width < 60 ? 0.95f : 1.15f, true).X + 4;
        if (better) Style.Better(left + new Vector2(9, 11), r.Width < 60 ? 8 : 10);
    }

    private void DrawRewardMark(RectangleF r, RewardMark m)
    {
        if (r.Width < 4 || m.Empty) return;
        var colour = m.Gear is { Tier: > 0 } g ? Style.Tier(g.Tier) : Style.Bone;
        if (m.Gear is { Tier: > 0 } gear) DrawGearFrame(r, gear, m.Better);
        else Style.Corners(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 0, colour, 2);

        var text = m.Best ? L("BEST", "BESTE") : m.TypeFits ? L("type fits", "Typ passt") : null;
        if (text != null) Sign(text, new Vector2(r.X + r.Width / 2, r.Bottom - 12), colour);
    }

    private void DrawNothingFits(RectangleF window, System.Collections.Generic.List<string> types)
    {
        var text = L("Nothing here fits your build", "Hier passt nichts zu deinem Build");
        if (types.Count > 0) text += L("  (it uses: ", "  (er nutzt: ") + string.Join(", ", types.Select(GearLogic.ClassDisplay)) + ")";
        Sign(text, new Vector2(window.X + window.Width / 2, window.Bottom + 14), Style.Ash);
    }

    /// <summary>Vendor tab with something matching in it: colour of the best find, arrow for an upgrade.</summary>
    private void DrawTabMark(RectangleF r, int tier, bool better)
    {
        var inner = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
        Style.Corners(inner, tier);
        if (better) Style.Better(new Vector2(inner.Right - 11, inner.Top + 11), 8);
    }

    private void DrawTabText(RectangleF window, System.Collections.Generic.List<(int Number, int Count, int Tier)> tabs)
    {
        var y = window.Bottom + 14;
        foreach (var t in tabs)
        {
            Sign(L($"Tab {t.Number}: {t.Count} matching", $"Reiter {t.Number}: {t.Count} passend"), new Vector2(window.X + window.Width / 2, y), t.Tier == 0 ? Style.Gold : Style.Tier(t.Tier));
            y += 24;
        }
    }

    private static void WrongTypeContentText(System.Collections.Generic.List<string> types, float width)
    {
        NoteBox.Text(L("Not a weapon type of your build", "Kein Waffentyp deines Builds"), NoteBox.Grey);
        NoteBox.Note(L("Build uses: ", "Build nutzt: ") + string.Join(", ", types.Select(GearLogic.ClassDisplay)), width, NoteBox.White);
    }

    private void WrongTypeContent(System.Collections.Generic.List<string> types) => WrongTypeContentText(types, Settings.Notes.Width);

    private static void Sign(string text, Vector2 centre, Vector4 colour) => Style.Sign(text, centre, new Vector2(0.5f), colour);

    private void GearContent(Rating b, bool isWorn, double? worn, Rating wornItem = null, bool measured = false)
    {
        float width = Settings.Notes.Width;
        var name = b.Item.DisplayName is { Length: > 0 } n ? n : GearLogic.ClassDisplay(b.Item.ItemClass);
        Style.Heading(name);
        ImGui.SameLine(width - 68);
        Style.Diamonds(b.Tier);
        NoteBox.Text((b.Slot?.Slot.Display ?? L("Jewel", "Juwel")) + (b.IsBuildUnique ? L(", part of your build!", ", gehört zu deinem Build!")
            : b.Tier == 0 ? L(", no useful mods", ", keine nützlichen Mods") : L($", {b.Tier} of 6", $", {b.Tier} von 6")), b.IsBuildUnique ? Style.Rainbow(0) : NoteBox.Grey);

        if (b.Hits.Count > 0) Style.Separator(width);
        foreach (var t in b.Hits)
        {
            // Measured: the signs of the gear check. Otherwise the goal, in words
            var signs = t.Value.Measured && !t.TooLow ? ModGains(t.Value) : [];
            if (signs.Count > 0)
            {
                var start = ImGui.GetCursorScreenPos();
                float signsWidth;
                using (Style.Bold(0.95f)) signsWidth = ImGui.CalcTextSize(string.Join("", signs.Select(x => $"+{x.Value:0}%"))).X + signs.Count * 30;
                ImGui.BeginGroup();
                NoteBox.Note(t.Mod, width - signsWidth - 12, t.IsKeyMod ? NoteBox.Gold : NoteBox.White);
                ImGui.EndGroup();
                DrawGains(signs, new Vector2(start.X + width, start.Y + ImGui.GetTextLineHeight() / 2 + 1), true);
                continue;
            }

            var goal = t.Goal is { } z ? L($"goal {z:0.#}", $"Ziel {z:0.#}") : "";
            Style.Line(t.Mod, t.TooLow ? L("too low, ", "zu niedrig, ") + goal : goal, width, t.TooLow ? NoteBox.Grey : t.IsKeyMod ? NoteBox.Gold : NoteBox.White, NoteBox.Grey);
        }

        Style.Separator(width);
        if (b.Top is { } s) NoteBox.Note(L("Best possible mod here: ", "Bester möglicher Mod hier: ") + TradeSearch.Short(s.Text), width, NoteBox.Blue);
        if (b.Missing.Count > 0 && !b.IsBuildUnique)
            NoteBox.Note(L("Build also wants: ", "Build will außerdem: ") + string.Join(", ", b.Missing.Take(3).Select(x => System.Text.RegularExpressions.Regex.Replace(x.Text, @"^\+?#?%?\s*(to )?", ""))), width, NoteBox.Grey);
        if (b.Item.RequiredLevel > Level) NoteBox.Text(L($"usable from level {b.Item.RequiredLevel}", $"nutzbar ab Level {b.Item.RequiredLevel}"), NoteBox.Red);

        if (!isWorn && worn != null && b.Slot != null && _character?.Resistance is { } now) ResistanceSwap(now, now.Swap(wornItem?.Item, b.Item));

        if (isWorn) NoteBox.Text(L("you are wearing this", "trägst du gerade"), NoteBox.Blue);
        // Once real numbers are there, the estimate has nothing left to say
        else if (!measured && worn is { } old && Settings.Gear.Compare && b.Slot != null)
        {
            var better = GearLogic.SeemsBetter(b, old);
            NoteBox.Text(better ? L("better mods than your worn item", "bessere Mods als dein getragenes Item")
                : L("not better than your worn item", "nicht besser als dein getragenes Item"), better ? NoteBox.Green : NoteBox.Red);
            // Name the reason: what is so valuable about the worn item
            if (!better && wornItem?.Hits.FirstOrDefault(x => !x.TooLow) is { } reason && reason.Points > b.Points * 0.5)
                NoteBox.Note(L("    you wear: ", "    du trägst: ") + reason.Mod + (Effect(reason.Value) is { Length: > 0 } w2 ? $"  ({w2})" : ""), width, NoteBox.Grey);
        }
    }

    /// <summary>Only what changes in combat: above the maximum a value does not matter.</summary>
    private static void ResistanceSwap(Resistances previous, Resistances after)
    {
        foreach (var gain in new[] { true, false })
        {
            var parts = Resistances.All.Where(e => gain ? after.Effective(e) > previous.Effective(e) : after.Effective(e) < previous.Effective(e))
                .Select(e => $"{Resistances.Name(e)} {previous.Effective(e)} » {after.Effective(e)}").ToList();
            if (parts.Count > 0) NoteBox.Text((gain ? L("closes gaps: ", "schließt Lücken: ") : L("you would lose: ", "du verlierst: ")) + string.Join(", ", parts), gain ? NoteBox.Green : NoteBox.Red);
        }
    }

    /// <summary>Measured effect of one mod, as signs. Estimated values are not shown as numbers.</summary>
    private static System.Collections.Generic.List<(GainKind Kind, double Value)> ModGains(ModValue w) => new (GainKind Kind, double Value)[] { (GainKind.Damage, w.Damage), (GainKind.Survival, w.Survival), (GainKind.Minions, w.Toughness) }
        .Where(x => x.Value >= (x.Kind == GainKind.Minions ? 3 : 0.5)).Take(2).ToList();

    /// <summary>Measured effect in words. Estimated values are not shown as numbers.</summary>
    private static string Effect(ModValue w)
    {
        if (!w.Measured) return "";
        var parts = new System.Collections.Generic.List<string>();
        if (w.Damage >= 0.5) parts.Add(L($"+{w.Damage:0}% damage", $"+{w.Damage:0}% Schaden"));
        if (w.Survival >= 0.5) parts.Add(L($"+{w.Survival:0}% survival", $"+{w.Survival:0}% Überleben"));
        if (w.Toughness >= 3) parts.Add(L($"minions {w.Toughness:0}% tougher", $"Minions {w.Toughness:0}% zäher"));
        return string.Join(", ", parts);
    }
}
