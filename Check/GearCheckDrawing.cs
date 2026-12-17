using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PluginShared;
using static PluginShared.Hud;
using RectangleF = ExileCore2.Shared.RectangleF;
using static PluginShared.Texts;

namespace EquipmentCheck;

/// <param name="Rank">1 to 6 in the order of the recommendations, 0: none</param>
public record CheckSlot(SlotState State, RectangleF Rect, int Rank, bool Quick, TradeLink Exact, TradeLink Wide);

// Gear check: bars on the slots, overview next to them, comparison on hover. The reading is in GearCheckOverlay.cs
public partial class EquipmentCheckCore
{
    private const float CheckWidth = 505;
    private static readonly Vector4 UniqueColour = Style.Rgb(0xe0935a); // like the names of uniques in the game, a little lighter

    private static Vector4 StateColour(SlotState s, bool measured) => measured && s.Measured ? s.Keep || s.PointsFull < 5 ? Style.Green : s.PointsFull < 20 ? Style.Gold : Style.Red : s.Unique || s.Uncertain ? Style.Ash : s.Share >= 0.6 ? Style.Green : s.Share >= 0.15 ? Style.Gold : Style.Red;

    private static string SlotName(SlotState s) => s.SlotId switch
    {
        "Weapon1" => L("Weapon", "Waffe"), "Offhand1" => GearLogic.ClassDisplay(s.ItemClass), "Helm1" => L("Helmet", "Helm"), "Amulet1" => L("Amulet", "Amulett"), "BodyArmour1" => L("Body armour", "Rüstung"),
        "Ring1" => L("Left ring", "Linker Ring"), "Ring2" => L("Right ring", "Rechter Ring"), "Gloves1" => L("Gloves", "Handschuhe"), "Belt1" => L("Belt", "Gürtel"), "Boots1" => L("Boots", "Stiefel"), _ => s.SlotId
    };

    /// <summary>"increased Movement Speed" becomes "Movement Speed".</summary>
    private static string ModName(string text) => text == "increased Energy Shield" ? "Energy Shield %" : text.Replace("Allies in your Presence deal added Attack ", "Allies: ").Replace("Allies in your Presence deal ", "Allies: ")
        .Replace("Allies in your Presence have ", "Allies: ").Replace("Minions have ", "Minions: ").Replace("Minions deal ", "Minions: ").Replace("increased ", "").Replace("maximum ", "").Replace("Level of all ", "Level of ");

    private static string ShortNumber(double x) => x.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    private static string Shortcoming(SlotState s)
    {
        if (s.Item == null) return L("empty slot", "leerer Platz");
        var missing = s.Missing.Take(2).Select(m => ModName(m.Text)).ToList();
        return missing.Count == 0 ? L("low rolls", "niedrige Werte") : L("lacks ", "es fehlt ") + string.Join(", ", missing);
    }

    /// <param name="measured">Measured with Path of Building: then the slot shows what can still be gained there</param>
    private void DrawCheckSlot(CheckSlot p, bool measured = false)
    {
        var (r, s) = (p.Rect, p.State);
        if (r.Width < 30) return;
        var narrow = r.Width < 100;
        var colour = StateColour(s, measured);
        var isReal = measured && s.Measured;
        var known = isReal || !s.Unique && !s.Uncertain;
        var full = isReal ? s.Keep ? 1 : Math.Clamp(1 - s.PointsFull / 60, 0.04, 1) : s.Share;
        using (Style.Bold(0.95f))
        {
            var line = ImGui.GetTextLineHeight();
            var strip = new RectangleF(r.X, r.Bottom - line - 11, r.Width, line + 11);
            Style.Fill(strip, Style.Deep with { W = 0.94f });
            var value = isReal ? s.Keep ? "Unique" : s.PointsFull < 5 ? L("good", "gut") : $"+{s.PointsFull:0}%" : s.Unique ? "Unique" : s.Uncertain ? "?" : $"{s.Share * 100:0}%";
            var w = ImGui.CalcTextSize(value).X;
            Style.Write(value, new Vector2(narrow ? strip.X + (strip.Width - w) / 2 : strip.Right - w - 7, strip.Y + 2), colour);
            Style.Fill(new RectangleF(strip.X + 6, strip.Bottom - 7, strip.Width - 12, 4), Style.Track);
            if (known && full > 0.01) Style.Fill(new RectangleF(strip.X + 6, strip.Bottom - 7, (float)((strip.Width - 12) * full), 4), colour);
            if (!narrow)
                using (Style.Text(0.95f)) Style.Write(Shorten(SlotName(s), strip.Width - w - 20), new Vector2(strip.X + 7, strip.Y + 2), Style.Bone);
        }

        // On rings and amulets the trade button needs the space, so the number sits on the corner
        if (p.Rank > 0) Style.Sign(p.Rank.ToString(), narrow ? new Vector2(r.X - 7, r.Y - 9) : new Vector2(r.X + 4, r.Y + 4), Vector2.Zero, Style.Bone, 1.1f, true, p.Quick ? Style.GreenDark : Style.IronLight, p.Quick ? Style.GreenBorder : Style.BronzeLight);
    }

    private RectangleF _panelPlace;
    private readonly System.Diagnostics.Stopwatch _panelCovered = new();

    /// <summary>
    /// The tooltip of the game cannot be in front of our window, so the window leaves while one is there. It returns with a short delay,
    /// otherwise it would flash while the mouse moves from item to item. With the mouse on it, it stays.
    /// </summary>
    private bool PanelMakesRoom()
    {
        if (IsUnderMouse(_panelPlace)) return false;
        if (Style.GameTooltip is { } tooltip && NoteBox.Overlap(tooltip, _panelPlace)) _panelCovered.Restart();
        return _panelCovered.IsRunning && _panelCovered.ElapsedMilliseconds < 200;
    }

    /// <summary>Overview next to the inventory. The trade buttons in it open the same search as at the slot.</summary>
    private void DrawCheckPanel(GearCheck check, List<CheckSlot> slotIds, Vector2 topRight, (string Text, Vector4 Colour) footer, (string Text, float Share)? progress = null)
    {
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                                       ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
        if (PanelMakesRoom()) return;
        ImGui.SetNextWindowPos(topRight, ImGuiCond.Always, new Vector2(1, 0));
        using var style = Style.Window(Settings.Notes.Opacity);
        using var font = Style.Text();
        try
        {
            if (!ImGui.Begin("##equipmentcheck_check", flags)) return;
            Style.InnerBorder();
            Safely("Gear check panel", () => CheckContent(check, slotIds, footer, progress));
            var (p, g) = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
            _panelPlace = new RectangleF(p.X, p.Y, g.X, g.Y);
        }
        finally
        {
            ImGui.End();
        }
    }

    private void CheckContent(GearCheck check, List<CheckSlot> slotIds, (string Text, Vector4 Colour) footer, (string Text, float Share)? progress)
    {
        Style.Heading(L("Gear check", "Ausrüstungs-Check"), factor: 1.4f);
        ImGui.SameLine();
        var header = $"{Shorten(_build.Name, 190)}, Level {Level}";
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), ImGui.GetStyle().WindowPadding.X + CheckWidth - ImGui.CalcTextSize(header).X));
        NoteBox.Text(header, NoteBox.Grey);

        var start = ImGui.GetCursorPos();
        var total = check.Measured ? check.TotalMeasured : check.Total;
        using (Style.Title(2.4f)) NoteBox.Text($"{total * 100:0}%", NoteBox.White);
        ImGui.SameLine();
        ImGui.SetCursorPos(new Vector2(start.X + 110, start.Y + 6));
        ImGui.BeginGroup();
        Style.Bar(CheckWidth - 110, 10, (float)total, Style.Brass);
        NoteBox.Text(check.Measured ? L("of your strength with very good gear", "deiner Stärke mit sehr guter Ausrüstung") : L("of what good gear for your level would give", "von dem, was gute Ausrüstung bringen würde"), NoteBox.Grey);
        ImGui.EndGroup();

        if (progress is { } busy)
        {
            ImGui.Dummy(new Vector2(1, 2));
            NoteBox.Text(busy.Text, NoteBox.Gold);
            Style.Bar(CheckWidth, 6, Math.Clamp(busy.Share, 0.01f, 1), Style.Gold);
        }

        ListOf(check, slotIds.Where(p => p.Rank > 0 && p.Quick).ToList(), L("Quick wins", "Schnell verbessert"), L("Ordinary mods are enough here", "Hier reichen gewöhnliche Mods"), true);
        ListOf(check, slotIds.Where(p => p.Rank > 0 && !p.Quick).ToList(), L("Biggest gains", "Größter Gewinn"), L("Needs better or rarer mods, worth saving for", "Braucht bessere oder seltenere Mods, Sparen lohnt"), false);
        UniqueList(check);
        if (check.Quick.Count + check.Big.Count + check.Uniques.Count == 0) NoteBox.Text(L("Nothing stands out. Your gear fits your level.", "Nichts fällt auf. Deine Ausrüstung passt zu deinem Level."), NoteBox.Green);

        bool IsReal(CheckSlot p) => check.Measured && p.State.Measured;
        bool Rated(CheckSlot p) => IsReal(p) || !p.State.Unique && !p.State.Uncertain;
        bool IsGood(CheckSlot p) => IsReal(p) ? p.State.Keep || p.State.PointsFull < 5 : p.State.Share >= 0.5;
        var good = slotIds.Where(p => p.Rank == 0 && Rated(p) && IsGood(p)).Select(p => SlotName(p.State)).ToList();
        var later = slotIds.Where(p => p.Rank == 0 && Rated(p) && !IsGood(p)).Select(p => SlotName(p.State)).ToList();
        var pending = slotIds.Where(p => !Rated(p)).Select(p => SlotName(p.State)).ToList();
        Style.Separator(CheckWidth);
        foreach (var (title, list, colour) in new[] { (L("Keep", "Behalten"), good, Style.Green), (L("Later", "Später"), later, Style.Ash), (L("Not rated", "Nicht bewertet"), pending, Style.Ash) })
        {
            if (list.Count == 0) continue;
            var x = ImGui.GetCursorPosX();
            NoteBox.Text(title, colour);
            ImGui.SameLine(x + 110);
            ImGui.BeginGroup();
            NoteBox.Note(string.Join(", ", list), CheckWidth - 110);
            ImGui.EndGroup();
        }

        if (pending.Count > 0) NoteBox.Note(L("Uniques and items with special mods cannot be rated fairly.", "Uniques und Teile mit Sonder-Mods lassen sich nicht fair bewerten."), CheckWidth, NoteBox.Grey);
        Style.Separator(CheckWidth);
        NoteBox.Note(footer.Text, CheckWidth, footer.Colour);
    }

    private void ListOf(GearCheck check, List<CheckSlot> slotIds, string title, string explanation, bool quick)
    {
        if (slotIds.Count == 0) return;
        ImGui.Dummy(new Vector2(1, 4));
        Style.Heading(title, quick ? Style.Green : Style.Gold);
        NoteBox.Text(explanation, NoteBox.Grey);
        foreach (var p in slotIds)
        {
            ImGui.Dummy(new Vector2(1, 1));
            var start = ImGui.GetCursorPos();
            var height = ImGui.GetTextLineHeight() * 2.3f;
            // Number as on the slot
            var q = ImGui.GetCursorScreenPos() + new Vector2(0, 5);
            var dl = ImGui.GetWindowDrawList();
            dl.AddRectFilled(q, q + new Vector2(26), Style.Colour(quick ? Style.GreenDark : Style.IronLight));
            dl.AddRect(q, q + new Vector2(26), Style.Colour(quick ? Style.GreenBorder : Style.BronzeLight));
            using (Style.Bold())
            {
                var number = p.Rank.ToString();
                dl.AddText(q + (new Vector2(26) - ImGui.CalcTextSize(number)) / 2, Style.Colour(Style.Bone), number);
            }

            ImGui.SetCursorPos(start + new Vector2(38, 0));
            ImGui.BeginGroup();
            using (Style.Bold(1.08f)) NoteBox.Text(SlotName(p.State), NoteBox.White);
            using (Style.Text(0.95f)) NoteBox.Text(Shorten(Shortcoming(p.State), CheckWidth - 38 - (check.Measured ? 74 : 135)), NoteBox.Red);
            ImGui.EndGroup();

            // Measured: what really changes. Estimated: share of the whole gear
            var isReal = check.Measured && p.State.Measured;
            var gain = isReal ? GainShort(p.State, quick) : $"+{Math.Max(1, check.Percent(quick ? p.State.QuickGain : p.State.Gap)):0}%";
            using (Style.Bold(isReal ? 1 : 1.08f))
            {
                ImGui.SetCursorPos(start + new Vector2(CheckWidth - 74 - ImGui.CalcTextSize(gain).X, isReal ? 1 : 8));
                NoteBox.Text(gain, quick ? NoteBox.Green : NoteBox.Gold);
            }

            if (p.Exact != null)
            {
                ImGui.SetCursorPos(start + new Vector2(CheckWidth - 62, 5));
                if (Style.Button($"Trade##check{p.State.SlotId}", quick, new Vector2(62, 26))) OpenLink(p.Exact);
                if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) OpenLink(p.Wide ?? p.Exact);
            }

            ImGui.SetCursorPos(start + new Vector2(0, height));
            ImGui.Dummy(Vector2.Zero);
        }
    }

    /// <summary>Uniques that beat the worn item. Prices are unknown, the search on the trade site shows them.</summary>
    private void UniqueList(GearCheck check)
    {
        if (check.Uniques.Count == 0) return;
        ImGui.Dummy(new Vector2(1, 4));
        Style.Heading(L("Uniques worth a look", "Lohnende Uniques"), UniqueColour);
        NoteBox.Text(L("Measured with average rolls, the button shows the price", "Mit mittleren Werten gemessen, der Knopf zeigt den Preis"), NoteBox.Grey);
        // With both lists above full, two are enough
        foreach (var u in check.Uniques.Take(check.Quick.Count + check.Big.Count >= 6 ? 2 : 3))
        {
            ImGui.Dummy(new Vector2(1, 1));
            var start = ImGui.GetCursorPos();
            var height = ImGui.GetTextLineHeight() * 2.3f;
            var gain = GainShort(u.Gain.Careful);
            float gainWidth;
            using (Style.Bold()) gainWidth = ImGui.CalcTextSize(gain).X;
            ImGui.BeginGroup();
            using (Style.Bold(1.08f)) NoteBox.Text(Shorten(u.Item.Name, CheckWidth - 90 - gainWidth), UniqueColour);
            using (Style.Text(0.95f)) NoteBox.Text(Shorten(UniquePlace(check.States.First(s => s.SlotId == u.SlotId), u), CheckWidth - 74), NoteBox.Grey);
            ImGui.EndGroup();
            using (Style.Bold())
            {
                ImGui.SetCursorPos(start + new Vector2(CheckWidth - 74 - gainWidth, 1));
                NoteBox.Text(gain, NoteBox.Green);
            }

            ImGui.SetCursorPos(start + new Vector2(CheckWidth - 62, 5));
            if (Style.Button($"Trade##unique{u.SlotId}", false, new Vector2(62, 26))) OpenLink(TradeSearch.ForUnique(u.Item.Name, CurrentTradeOptions() with { MaxPrice = 0 }, true, u.Item.Base));
            ImGui.SetCursorPos(start + new Vector2(0, height));
            ImGui.Dummy(Vector2.Zero);
        }
    }

    private static string UniquePlace(SlotState s, UniqueGain u) => SlotName(s) + (u.OtherHand ? L(", your sceptre goes to the other hand", ", dein Zepter kommt in die andere Hand") : "") +
                                                                    (u.Gain.Open.Count > 0 ? L(", plus effects without a number", ", dazu Effekte ohne Zahl") : "");

    /// <summary>The two changes that matter most, losses included: "+30% damage, -12% survival".</summary>
    private static string GainShort(PobGain g) => string.Join(", ", new (double Value, double Weight, string Name)[] { (g.Damage, 1, L("damage", "Schaden")), (g.Survival, 0.5, L("survival", "Überleben")), (g.Minions, 0.25, L("minion survival", "Minion-Überleben")) }
        .Where(x => Math.Abs(x.Value) >= 0.5).OrderByDescending(x => Math.Abs(x.Value) * x.Weight).Take(2).OrderByDescending(x => x.Weight).Select(x => $"{(x.Value > 0 ? "+" : "-")}{Math.Min(999, Math.Abs(x.Value)):0}% {x.Name}"));

    /// <summary>The two most important changes: "+12% damage, +9% survival".</summary>
    private static string GainShort(SlotState s, bool simple)
    {
        var (g, speed) = simple || s.PointsSimple > s.GainFull.Points + s.SpeedFull ? (s.GainSimple, s.SpeedSimple) : (s.GainFull, s.SpeedFull);
        var parts = new (double Value, double Weight, string Name)[] { (g.Damage, 1, L("damage", "Schaden")), (g.Survival, 0.5, L("survival", "Überleben")), (g.Minions, 0.25, L("minion survival", "Minion-Überleben")) }
            .Where(x => x.Value >= 0.5).OrderByDescending(x => x.Value * x.Weight).Take(2).OrderByDescending(x => x.Weight).Select(x => $"+{Math.Min(999, x.Value):0}% {x.Name}").ToList();
        if (speed >= 2 && parts.Count < 2) parts.Add(L("speed", "Tempo"));
        return parts.Count == 0 ? L("a little", "etwas") : string.Join(", ", parts);
    }

    /// <summary>Your item against the goal, mod by mod.</summary>
    private void ComparisonContent(SlotState s)
    {
        const float width = 520;
        Style.Heading(L($"{SlotName(s)}: yours and the goal", $"{SlotName(s)}: deins und das Ziel"));
        if (s.Measured)
        {
            // Only the way up: an item weaker than your own is of no use to anybody, so it is not mentioned
            var (simple, full) = (s.GainSimple.Points + s.SpeedSimple, s.GainFull.Points + s.SpeedFull);
            foreach (var (title, g, speed, show) in new[] { (L("Ordinary item", "Gewöhnliches Teil"), s.GainSimple, s.SpeedSimple, simple > 0.5), (L("Very good item", "Sehr gutes Teil"), s.GainFull, s.SpeedFull, full > 0.5 && full > simple) })
                if (show) Style.Line(title, PobText.Short(g) + (speed >= 2 ? L(", speed", ", Tempo") : ""), width, NoteBox.Grey, GainColour(g.Points + speed));
            if (simple <= 0.5 && full <= 0.5) NoteBox.Text(L("Nothing better to expect at your level. Keep it.", "Auf deinem Level ist kaum Besseres drin. Behalten."), NoteBox.Green);
            foreach (var u in s.Uniques) Style.Line(Shorten(u.Item.Name + (u.OtherHand ? L(" + sceptre", " + Zepter") : ""), 230), GainShort(u.Gain.Careful), width, UniqueColour, NoteBox.Green);
            if (s.OldUnclear && !s.Unique) NoteBox.Note(L("Your item has mods Path of Building does not know, so it may be better than measured.", "Dein Teil hat Mods, die Path of Building nicht kennt. Es kann besser sein als gemessen."), width, NoteBox.Gold);
            Style.Separator(width);
        }

        if (s.Unique)
        {
            UniqueContent(s, width);
            return;
        }

        var x = ImGui.GetCursorPosX();
        void Columns(string a, string b, string c, string d, Vector4 fa, Vector4 fb, float? share)
        {
            NoteBox.Text(a.Length == 0 ? " " : Shorten(a, 200), fa);
            ImGui.SameLine(x + 210);
            NoteBox.Text(b, fb);
            if (share is { } w)
            {
                ImGui.SameLine(x + 290);
                Style.Bar(110, 8, w, w >= 0.9f ? Style.Green : w >= 0.4f ? Style.Gold : Style.Red);
            }

            ImGui.SameLine(x + 455 - ImGui.CalcTextSize(c).X);
            NoteBox.Text(c, Style.Ash);
            ImGui.SameLine(x + width - ImGui.CalcTextSize(d).X);
            NoteBox.Text(d, Style.Ash);
        }

        Columns("", L("yours", "deins"), L("goal", "Ziel"), L("counts", "zählt"), Style.Ash, Style.Ash, null);
        Style.Separator(width);
        // Shows what makes up the goal and what your own item already has of it
        foreach (var m in s.Mods.Where(m => m.Weight >= s.Ideal * 0.05 || m.Points >= s.Ideal * 0.04).Take(9))
        {
            var reason = m.Id is "grund" or "dps";
            var share = (float)Math.Clamp(m.Has / Math.Max(0.01, m.Goal), 0, 1);
            Columns(ModName(m.Text), reason ? $"{share * 100:0}%" : m.Has <= 0 ? L("missing", "fehlt") : ShortNumber(m.Has), reason ? "100%" : ShortNumber(m.Goal), $"{m.Weight / s.Ideal * 100:0}%",
                Style.Bone, m.Has <= 0 ? Style.Red : Style.Bone, share);
        }

        Style.Separator(width);
        if (s.Uncertain)
            NoteBox.Note(L($"{s.SpecialMods} special mods on your item are not in the list. It is probably better than this number.", $"{s.SpecialMods} Sonder-Mods auf deinem Teil stehen nicht in der Liste. Es ist wohl besser, als die Zahl sagt."), width, NoteBox.Gold);
        // Measured, the two lines at the top say it better. A second number from an estimate would only contradict them
        NoteBox.Note((s.Measured ? "" : L($"Yours reaches {s.Share * 100:0}% of a good item for your level. ", $"Deins erreicht {s.Share * 100:0}% von einem guten Teil für dein Level. ")) +
                       (s.GoalItem is { Name.Length: > 0 } z && Defences.IsArmourPiece(s.ItemClass) ? L($"A good base: {z.Name}. ", $"Eine gute Basis: {z.Name}. ") : "") +
                       L("An item has room for three prefixes and three suffixes, never for all of these.", "Auf ein Teil passen drei Präfixe und drei Suffixe, nie alles zugleich."), width, NoteBox.Grey);
    }

    /// <summary>A worn unique: why it stays, or why not, and what the numbers leave out.</summary>
    private static void UniqueContent(SlotState s, float width)
    {
        var name = s.Item.UniqueName;
        if (!s.Measured)
        {
            NoteBox.Note(L($"{name} is a unique. Path of Building has to measure it first.", $"{name} ist ein Unique. Path of Building muss es erst messen."), width, NoteBox.Grey);
            return;
        }

        var g = s.GainFull;
        if (g.MissingSpirit > 0) NoteBox.Note(L($"Without {name} you would lack {g.MissingSpirit} Spirit for what you use now.", $"Ohne {name} fehlen dir {g.MissingSpirit} Spirit für das, was du jetzt nutzt."), width, NoteBox.Gold);
        if (g.Unwearable) NoteBox.Note(L($"Without {name} your attributes would no longer be enough.", $"Ohne {name} reichen deine Attribute nicht mehr."), width, NoteBox.Gold);
        OpenLines(g.OldOpen, width);
        NoteBox.Note(!s.Keep ? L("Even an ordinary item would do more for you here.", "Hier bringt dir schon ein gewöhnliches Teil mehr.")
            : s.PointsFull < 5 ? L($"{name} holds its own against very good items. Keep it.", $"{name} hält mit sehr guten Teilen mit. Behalten.")
            : g.Unwearable || g.MissingSpirit > 0 ? L("So a swap only pays off together with other changes.", "Ein Tausch lohnt sich also nur zusammen mit anderen Änderungen.")
            : g.OldOpen.Count > 0 ? L($"A very good item measures better, but these effects are missing in that. Replace {name} only if you can do without them.", $"Ein sehr gutes Teil misst sich besser, aber ohne diese Effekte. {name} nur tauschen, wenn du darauf verzichten kannst.")
            : L($"Only a very good item would beat {name}.", $"Nur ein sehr gutes Teil wäre besser als {name}."), width, s.Keep ? NoteBox.Green : NoteBox.Grey);
    }
}
