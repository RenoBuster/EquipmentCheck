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
    private const float CheckWidth = 410;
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

    // Little to read, much to hover: every number and every heading explains itself under the mouse
    private void CheckContent(GearCheck check, List<CheckSlot> slotIds, (string Text, Vector4 Colour) footer, (string Text, float Share)? progress)
    {
        var total = check.Measured ? check.TotalMeasured : check.Total;
        var x0 = ImGui.GetCursorScreenPos();
        Style.Heading(L("Gear check", "Ausrüstungs-Check"), factor: 1.25f);
        var percent = $"{total * 100:0}%";
        ImGui.SameLine();
        using (Style.Title(1.5f))
        {
            ImGui.SetCursorPosX(ImGui.GetStyle().WindowPadding.X + CheckWidth - ImGui.CalcTextSize(percent).X);
            NoteBox.Text(percent, NoteBox.White);
        }

        Style.Bar(CheckWidth, 5, (float)total, Style.Brass);
        if (ImGui.IsMouseHoveringRect(x0, new Vector2(x0.X + CheckWidth, ImGui.GetCursorScreenPos().Y)))
            Tip(() =>
            {
                NoteBox.Text($"{_build.Name}, Level {Level}", NoteBox.Gold);
                NoteBox.Note(check.Measured ? L($"{percent} of your strength with very good gear.", $"{percent} deiner Stärke mit sehr guter Ausrüstung.")
                    : L($"{percent} of what good gear for your level would give.", $"{percent} von dem, was gute Ausrüstung für dein Level bringen würde."), 380);
                NoteBox.Note(footer.Text, 380, NoteBox.Grey);
                Style.Separator(380);
                Legend();
            });

        // A warning stays visible, the usual "measured with ..." is in the hover above
        if (footer.Colour != NoteBox.Grey) NoteBox.Note(footer.Text, CheckWidth, footer.Colour);
        if (progress is { } busy) Progress(busy.Text, busy.Share);

        Rows(check, slotIds.Where(p => p.Rank > 0 && p.Quick).ToList(), L("Quick wins", "Schnell verbessert"), L("Ordinary mods are enough for these. Cheap on the trade site.", "Hier reichen gewöhnliche Mods. Günstig auf der Handelsseite."), true);
        Rows(check, slotIds.Where(p => p.Rank > 0 && !p.Quick).ToList(), L("Biggest gains", "Größter Gewinn"), L("The most there is to gain, but it needs better or rarer mods. Worth saving for.", "Hier ist am meisten zu holen, aber nur mit besseren oder selteneren Mods. Sparen lohnt."), false);
        UniqueList(check);
        if (check.Quick.Count + check.Big.Count + check.Uniques.Count == 0 && progress == null)
            NoteBox.Text(L("Nothing stands out. Your gear fits your level.", "Nichts fällt auf. Deine Ausrüstung passt zu deinem Level."), NoteBox.Green);

        bool IsReal(CheckSlot p) => check.Measured && p.State.Measured;
        bool Rated(CheckSlot p) => IsReal(p) || !p.State.Unique && !p.State.Uncertain;
        bool IsGood(CheckSlot p) => IsReal(p) ? p.State.Keep || p.State.PointsFull < 5 : p.State.Share >= 0.5;
        var groups = new[]
        {
            (L("Keep", "Behalten"), slotIds.Where(p => p.Rank == 0 && Rated(p) && IsGood(p)).Select(p => SlotName(p.State)).ToList(), Style.Green, L("Nothing much better to expect at your level.", "Auf deinem Level ist kaum Besseres drin.")),
            (L("Later", "Später"), slotIds.Where(p => p.Rank == 0 && Rated(p) && !IsGood(p)).Select(p => SlotName(p.State)).ToList(), Style.Ash, L("Could be better, but the slots above bring more.", "Ginge besser, aber die Plätze oben bringen mehr.")),
            (L("Not rated", "Nicht bewertet"), slotIds.Where(p => !Rated(p)).Select(p => SlotName(p.State)).ToList(), Style.Ash, L("Uniques and items with special mods cannot be rated fairly without Path of Building.", "Uniques und Teile mit Sonder-Mods lassen sich ohne Path of Building nicht fair bewerten."))
        }.Where(g => g.Item2.Count > 0).ToList();
        if (groups.Count == 0) return;
        Style.Separator(CheckWidth);
        using (Style.Text(0.92f))
            foreach (var (title, list, colour, explanation) in groups)
            {
                var start = ImGui.GetCursorScreenPos();
                NoteBox.Text(title, colour);
                ImGui.SameLine(ImGui.GetStyle().WindowPadding.X + 95);
                ImGui.BeginGroup();
                NoteBox.Note(string.Join(", ", list), CheckWidth - 95, NoteBox.Grey);
                ImGui.EndGroup();
                if (ImGui.IsMouseHoveringRect(start, new Vector2(start.X + CheckWidth, ImGui.GetItemRectMax().Y))) Tip(() => NoteBox.Note(explanation, 360));
            }
    }

    /// <summary>What the core is doing: a short line and a thin bar, the details under the mouse.</summary>
    private void Progress(string text, float share)
    {
        ImGui.Dummy(new Vector2(1, 1));
        var start = ImGui.GetCursorScreenPos();
        using (Style.Text(0.9f)) NoteBox.Text(text, NoteBox.Gold);
        Style.Bar(CheckWidth, 3, Math.Clamp(share, 0.01f, 1), Style.Gold);
        if (ImGui.IsMouseHoveringRect(start, new Vector2(start.X + CheckWidth, ImGui.GetCursorScreenPos().Y)))
            Tip(() => NoteBox.Note(L("Path of Building measures every item on your character, in its own process with low priority. The lists fill in as it goes.",
                "Path of Building misst jedes Teil an deinem Charakter, in einem eigenen Prozess mit niedriger Priorität. Die Listen füllen sich dabei nach und nach."), 360));
    }

    /// <summary>Heading of a list. What it means is under the mouse.</summary>
    /// <param name="tag">A small label behind the title, for example "experimental"</param>
    private static void Section(string title, Vector4 colour, string explanation, string tag = null)
    {
        ImGui.Dummy(new Vector2(1, 3));
        var start = ImGui.GetCursorScreenPos();
        using (Style.Title(0.95f)) NoteBox.Text(title, colour);
        var end = ImGui.GetItemRectMax();
        if (tag != null)
        {
            ImGui.SameLine(0, 10);
            var p = ImGui.GetCursorScreenPos();
            using (Style.Text(0.8f))
            {
                var padding = new Vector2(7, 4);
                var size = ImGui.CalcTextSize(tag) + padding * 2;
                var top = p + new Vector2(0, (end.Y - start.Y - size.Y) / 2);
                var dl = ImGui.GetWindowDrawList();
                dl.AddRect(top, top + size, Style.Colour(Style.Gold with { W = 0.6f }));
                dl.AddText(top + padding, Style.Colour(Style.Gold), tag);
                ImGui.Dummy(size);
                end = ImGui.GetItemRectMax();
            }
        }

        if (ImGui.IsMouseHoveringRect(start, end)) Tip(() =>
        {
            NoteBox.Note(explanation, 360);
            Style.Separator(360);
            Legend();
        });
    }

    private const float ButtonWidth = 58, RowGap = 6;

    /// <summary>One line per slot: number, name, what it brings, trade button. What is missing is under the mouse.</summary>
    private void Rows(GearCheck check, List<CheckSlot> slotIds, string title, string explanation, bool quick)
    {
        if (slotIds.Count == 0) return;
        Section(title, quick ? Style.Green : Style.Gold, explanation);
        foreach (var p in slotIds)
        {
            var (start, height) = RowStart();
            var dl = ImGui.GetWindowDrawList();
            var q = start + new Vector2(0, (height - 22) / 2);
            dl.AddRectFilled(q, q + new Vector2(22), Style.Colour(quick ? Style.GreenDark : Style.IronLight));
            dl.AddRect(q, q + new Vector2(22), Style.Colour(quick ? Style.GreenBorder : Style.BronzeLight));
            using (Style.Bold(0.95f))
            {
                var number = p.Rank.ToString();
                dl.AddText(q + (new Vector2(22) - ImGui.CalcTextSize(number)) / 2, Style.Colour(Style.Bone), number);
                dl.AddText(start + new Vector2(32, (height - ImGui.GetTextLineHeight()) / 2), Style.Colour(Style.Bone), SlotName(p.State));
            }

            // Measured: what really changes. Estimated: share of the whole gear
            var isReal = check.Measured && p.State.Measured;
            var gains = isReal ? Gains(quick || p.State.PointsSimple > p.State.GainFull.Points + p.State.SpeedFull ? p.State.GainSimple : p.State.GainFull, quick ? p.State.SpeedSimple : p.State.SpeedFull)
                : [(GainKind.Estimate, Math.Max(1, check.Percent(quick ? p.State.QuickGain : p.State.Gap)))];
            DrawColumns(gains, new Vector2(start.X + CheckWidth - ButtonWidth - 10, start.Y + height / 2));
            var hovered = ImGui.IsMouseHoveringRect(start, start + new Vector2(CheckWidth - ButtonWidth - 4, height));
            if (p.Exact != null) TradeAt(start, height, $"check{p.State.SlotId}", quick, () => OpenLink(p.Exact), () => OpenLink(p.Wide ?? p.Exact));
            RowEnd(start, height);
            if (hovered) Tip(() => RowDetails(p.State, quick, isReal, Offhand(check)));
        }
    }

    private static (Vector2 Start, float Height) RowStart()
    {
        ImGui.Dummy(new Vector2(1, 1));
        return (ImGui.GetCursorScreenPos(), ImGui.GetTextLineHeight() + RowGap * 2);
    }

    private static void RowEnd(Vector2 start, float height)
    {
        ImGui.SetCursorScreenPos(start);
        ImGui.Dummy(new Vector2(CheckWidth, height));
    }

    private static void TradeAt(Vector2 start, float height, string id, bool highlight, Action left, Action right)
    {
        ImGui.SetCursorScreenPos(new Vector2(start.X + CheckWidth - ButtonWidth, start.Y + (height - 24) / 2));
        if (Style.Button($"Trade##{id}", highlight, new Vector2(ButtonWidth, 24))) left();
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) right();
        if (ImGui.IsItemHovered()) Tip(() => NoteBox.Note(L("Left click: a search on the trade site within your budget. Right click: any price.", "Linksklick: Suche auf der Handelsseite in deinem Budget. Rechtsklick: jeder Preis."), 330));
    }

    private static SlotState Offhand(GearCheck check) => check.States.FirstOrDefault(s => s.SlotId == "Offhand1" && s.Item != null);

    /// <summary>
    /// What changes in the other hand when a weapon of this kind goes into the main hand. Two hands push out the Focus or shield,
    /// and Path of Building measures that. One hand after two leaves the other hand empty in the numbers. Null if nothing changes.
    /// </summary>
    private static string HandNote(SlotState weapon, bool twoHanded, bool bow, SlotState offhand)
    {
        if (weapon.SlotId != "Weapon1") return null;
        if (twoHanded && offhand?.Item is { } other && !(bow && other.ItemClass == "Quiver"))
        {
            var name = GearLogic.ClassDisplay(other.ItemClass);
            return L($"Takes both hands: your {name} has to go. The numbers count that.", $"Braucht beide Hände: Dein {name} fällt weg. Das ist eingerechnet.");
        }

        return !twoHanded && (GearCheck.IsTwoHanded(weapon.Item?.ItemClass) || weapon.Item?.ItemClass == "Bow")
            ? L("Your other hand stays empty in these numbers. A shield or Focus would come on top.", "In diesen Zahlen bleibt die andere Hand leer. Ein Schild oder Focus käme noch dazu.")
            : null;
    }

    private void RowDetails(SlotState s, bool quick, bool measured, SlotState offhand)
    {
        const float width = 380;
        Style.Heading(SlotName(s));
        if (measured)
        {
            ChipLine(L("Ordinary item", "Gewöhnliches Teil"), Gains(s.GainSimple, s.SpeedSimple, true), width);
            ChipLine(L("Very good item", "Sehr gutes Teil"), Gains(s.GainFull, s.SpeedFull, true), width);
            if (HandNote(s, GearCheck.IsTwoHanded(s.ItemClass) || s.ItemClass == "Bow", s.ItemClass == "Bow", offhand) is { } hands) NoteBox.Note(hands, width, NoteBox.White);
        }

        if (s.Missing.Take(3).Select(m => ModName(m.Text)).ToList() is { Count: > 0 } missing) NoteBox.Note(L("Missing: ", "Es fehlt: ") + string.Join(", ", missing), width, NoteBox.Red);
        else if (s.Item == null) NoteBox.Text(L("The slot is empty.", "Der Platz ist leer."), NoteBox.Red);
        if (s.Unique) NoteBox.Note(L($"Worn: {s.Item.UniqueName}", $"Getragen: {s.Item.UniqueName}"), width, UniqueColour);
    }

    /// <summary>Uniques that beat the worn item. Prices are unknown, the search on the trade site shows them.</summary>
    private void UniqueList(GearCheck check)
    {
        if (check.Uniques.Count == 0) return;
        Section(L("Uniques worth a look", "Lohnende Uniques"), UniqueColour, L("Experimental. Measured on your character with average rolls, with the effects Path of Building itself leaves out. Some can only be estimated, a few are missing. A crown marks drops of one boss only, those are often expensive. A lead, not a promise: check the item and its price before you buy.",
            "Experimentell. An deinem Charakter gemessen, mit mittleren Werten und den Effekten, die Path of Building selbst auslässt. Manche lassen sich nur schätzen, einige fehlen. Eine Krone steht bei Drops von nur einem Boss, die sind oft teuer. Ein Hinweis, kein Versprechen: Prüf Teil und Preis, bevor du kaufst."),
            L("experimental", "experimentell"));
        // With both lists above full, two are enough
        foreach (var u in check.Uniques.Take(check.Quick.Count + check.Big.Count >= 6 ? 2 : 3))
        {
            var (start, height) = RowStart();
            var gains = Gains(u.Gain.Careful, 0);
            var gainsWidth = DrawColumns(gains, new Vector2(start.X + CheckWidth - ButtonWidth - 10, start.Y + height / 2));
            var x = start.X + 4;
            var middle = start.Y + height / 2;
            var dl = ImGui.GetWindowDrawList();
            Icon(dl, new Vector2(x + 5, middle), 5, GainKind.Unique, Style.Colour(UniqueColour));
            x += 18;
            var space = CheckWidth - ButtonWidth - 22 - gainsWidth - 24 - (u.OtherHand ? 20 : 0) - (u.Gain.Open.Count > 0 ? 16 : 0) - (u.Item.Boss != null ? 18 : 0);
            using (Style.Bold(0.95f))
            {
                var name = Shorten(u.Item.Name, space);
                dl.AddText(new Vector2(x, middle - ImGui.GetTextLineHeight() / 2), Style.Colour(UniqueColour), name);
                x += ImGui.CalcTextSize(name).X + 8;
            }

            if (u.OtherHand)
            {
                Icon(dl, new Vector2(x + 7, middle), 6, GainKind.OtherHand, Style.Colour(NoteBox.Grey));
                x += 20;
            }

            if (u.Item.Boss != null)
            {
                Icon(dl, new Vector2(x + 6, middle), 6, GainKind.Boss, Style.Colour(Style.Gold));
                x += 18;
            }

            if (u.Gain.Open.Count > 0) Icon(dl, new Vector2(x + 5, middle), 6, GainKind.Open, Style.Colour(Style.Gold));
            var hovered = ImGui.IsMouseHoveringRect(start, start + new Vector2(CheckWidth - ButtonWidth - 4, height));
            TradeAt(start, height, $"unique{u.SlotId}", false, () => OpenLink(TradeSearch.ForUnique(u.Item.Name, CurrentTradeOptions() with { MaxPrice = 0 }, true, u.Item.Base)),
                () => OpenLink(TradeSearch.ForUnique(u.Item.Name, CurrentTradeOptions() with { MaxPrice = 0 }, false, u.Item.Base)));
            RowEnd(start, height);
            if (hovered) Tip(() => UniqueDetails(check.States.First(s => s.SlotId == u.SlotId), u, Offhand(check)));
        }
    }

    /// <param name="offhand">What is held in the other hand now, null if nothing</param>
    private static void UniqueDetails(SlotState s, UniqueGain u, SlotState offhand)
    {
        const float width = 380;
        Style.Heading(u.Item.Name, UniqueColour);
        NoteBox.Text(SlotName(s) + (s.Item?.UniqueName is { Length: > 0 } worn ? L($", instead of {worn}", $", statt {worn}") : ""), NoteBox.Grey);
        ChipLine(L("Against your item", "Gegen dein Teil"), Gains(u.Gain.Careful, 0, true), width);
        if (u.Item.Boss is { } boss) NoteBox.Note(L($"Drops only from {boss}. Often expensive, check the price first.", $"Fällt nur bei {boss}. Oft teuer, prüf zuerst den Preis."), width, NoteBox.Gold);
        if (u.Gain.Estimated is { } e && Math.Abs(e.Points - u.Gain.Points) >= 1) ChipLine(L("with what depends on the fight", "mit dem, was vom Kampf abhängt"), Gains(e, 0, true), width);
        if (u.OtherHand)
            NoteBox.Note(offhand == null ? L("Your sceptre goes to the other hand, so its Spirit stays.", "Dein Zepter kommt in die andere Hand, sein Spirit bleibt also.")
                : L($"Your sceptre goes to the other hand, so its Spirit stays. Your {SlotName(offhand)} has to go, the numbers count that.",
                    $"Dein Zepter kommt in die andere Hand, sein Spirit bleibt. Dafür fällt dein {SlotName(offhand)} weg, das ist eingerechnet."), width, NoteBox.White);
        else if (HandNote(s, u.Item.TwoHanded, u.Item.Type == "Bow", offhand) is { } hands) NoteBox.Note(hands, width, NoteBox.White);
        if (u.Gain.Open.Count > 0)
        {
            NoteBox.Text(L("Not in these numbers:", "Nicht in diesen Zahlen:"), NoteBox.Gold);
            foreach (var line in u.Gain.Open.Take(4)) NoteBox.Note("  " + line, width, NoteBox.Grey);
        }

        NoteBox.Note(L("Experimental: measured with average rolls, check before you buy.", "Experimentell: mit mittleren Werten gemessen, vor dem Kauf prüfen."), width, NoteBox.Grey);
    }

    // ---------------------------------------------------------------- gains as small signs

    private enum GainKind { Damage, Survival, Minions, Speed, Estimate, Unique, OtherHand, Open, Boss }

    /// <summary>The two that matter most, damage first. A loss of 3% or more is never hidden behind a smaller gain. In hovers all of them.</summary>
    private static List<(GainKind Kind, double Value)> Gains(PobGain g, double speed, bool every = false)
    {
        if (g == null) return [];
        var all = new (GainKind Kind, double Value, double Weight)[] { (GainKind.Damage, g.Damage, 1), (GainKind.Survival, g.Survival, 0.5), (GainKind.Minions, g.Minions, 0.25) }
            .Where(x => Math.Abs(x.Value) >= 0.5).OrderByDescending(x => Math.Abs(x.Value) * x.Weight).ToList();
        var shown = all.Take(every ? 3 : 2).ToList();
        if (all.Skip(shown.Count).Where(x => x.Value <= -3).ToList() is [var loss, ..] && shown.LastOrDefault(x => x.Value > 0) is { Weight: > 0 } weaker) shown[shown.IndexOf(weaker)] = loss;
        var parts = shown.OrderByDescending(x => x.Weight).Select(x => (x.Kind, x.Value)).ToList();
        if (speed >= 2 && parts.Count < (every ? 3 : 2)) parts.Add((GainKind.Speed, speed));
        return parts;
    }

    /// <summary>Draws the signs, ending (or starting) at the point given. Returns the width.</summary>
    private static float DrawGains(List<(GainKind Kind, double Value)> gains, Vector2 at, bool rightAligned)
    {
        if (gains.Count == 0) gains = [(GainKind.Estimate, 0)];
        using (Style.Bold(0.95f))
        {
            var texts = gains.Select(x => x.Kind == GainKind.Speed ? "" : x.Value == 0 && x.Kind == GainKind.Estimate ? L("a little", "etwas") : $"{(x.Value > 0 ? "+" : "−")}{Math.Min(999, Math.Abs(x.Value)):0}%").ToList();
            var widths = gains.Select((x, i) => (x.Kind == GainKind.Estimate ? 0 : 18) + ImGui.CalcTextSize(texts[i]).X).ToList();
            var total = widths.Sum() + 12 * (gains.Count - 1);
            var x = rightAligned ? at.X - total : at.X;
            var dl = ImGui.GetWindowDrawList();
            var h = ImGui.GetTextLineHeight();
            for (var i = 0; i < gains.Count; i++)
            {
                var (kind, value) = gains[i];
                if (kind != GainKind.Estimate)
                {
                    Icon(dl, new Vector2(x + 7, at.Y), 6.5f, kind, Style.Colour(KindColour(kind)));
                    x += 18;
                }

                dl.AddText(new Vector2(x, at.Y - h / 2), Style.Colour(value < 0 ? Style.Red : kind == GainKind.Estimate ? Style.Gold : Style.Green), texts[i]);
                x += ImGui.CalcTextSize(texts[i]).X + 12;
            }

            return total;
        }
    }

    /// <summary>Two columns, so the numbers of all rows stand under each other: damage on the left, the rest on the right. Returns the width.</summary>
    private static float DrawColumns(List<(GainKind Kind, double Value)> gains, Vector2 rightEdge)
    {
        const float column = 84;
        var left = rightEdge - new Vector2(column, 0);
        if (gains.Count == 2)
        {
            DrawGains([gains[1]], rightEdge, true);
            return DrawGains([gains[0]], left, true) + column;
        }

        return gains.Count == 1 && gains[0].Kind == GainKind.Damage ? DrawGains(gains, left, true) + column : DrawGains(gains, rightEdge, true);
    }

    /// <summary>A title on the left and the signs on the right, for hover boxes.</summary>
    private static void ChipLine(string title, List<(GainKind Kind, double Value)> gains, float width, Vector4? colour = null)
    {
        var start = ImGui.GetCursorScreenPos();
        NoteBox.Text(title, colour ?? NoteBox.Grey);
        if (gains.Count == 0)
        {
            ImGui.SameLine(width - 80);
            NoteBox.Text(L("no difference", "kein Unterschied"), NoteBox.Grey);
            return;
        }

        DrawGains(gains, new Vector2(start.X + width, start.Y + ImGui.GetTextLineHeight() / 2), true);
        // The signs are drawn, not laid out: hold the line open to their end, so a hover is wide enough for them
        ImGui.SameLine(0, 0);
        ImGui.Dummy(new Vector2(Math.Max(0, start.X + width - ImGui.GetCursorScreenPos().X), 1));
    }

    private static Vector4 KindColour(GainKind kind) => kind switch
    {
        GainKind.Damage => Style.Fire, GainKind.Survival => Style.Cold, GainKind.Minions => Style.Chaos, GainKind.Speed => Style.Green, _ => Style.Ash
    };

    /// <summary>What the signs mean. In every hover where they matter.</summary>
    private static void Legend()
    {
        foreach (var (kind, text) in new[]
                 {
                     (GainKind.Damage, L("damage", "Schaden")), (GainKind.Survival, L("survival: hits you can take", "Überleben: wie viel du einsteckst")),
                     (GainKind.Minions, L("survival of your minions", "Überleben deiner Minions")), (GainKind.Speed, L("faster on foot", "schneller zu Fuß"))
                 })
        {
            var p = ImGui.GetCursorScreenPos();
            Icon(ImGui.GetWindowDrawList(), p + new Vector2(8, ImGui.GetTextLineHeight() / 2), 6.5f, kind, Style.Colour(KindColour(kind)));
            ImGui.SetCursorScreenPos(p + new Vector2(24, 0));
            NoteBox.Text(text, NoteBox.Grey);
        }
    }

    private static void Polygon(ImDrawListPtr dl, uint colour, params Vector2[] points)
    {
        foreach (var p in points) dl.PathLineTo(p);
        dl.PathFillConvex(colour);
    }

    /// <summary>Small signs drawn with lines, the same in every language.</summary>
    private static void Icon(ImDrawListPtr dl, Vector2 c, float s, GainKind kind, uint colour)
    {
        switch (kind)
        {
            case GainKind.Damage: // a sword, point up and to the right
                dl.AddLine(c + new Vector2(-s * 0.6f, s * 0.6f), c + new Vector2(s, -s), colour, 2.2f);
                dl.AddLine(c + new Vector2(-s * 0.85f, s * 0.05f), c + new Vector2(-s * 0.05f, s * 0.85f), colour, 2.2f);
                dl.AddLine(c + new Vector2(-s * 0.6f, s * 0.6f), c + new Vector2(-s, s), colour, 3f);
                break;
            case GainKind.Survival: // a shield
                Polygon(dl, colour, c + new Vector2(-s * 0.85f, -s), c + new Vector2(s * 0.85f, -s), c + new Vector2(s * 0.85f, s * 0.05f), c + new Vector2(0, s), c + new Vector2(-s * 0.85f, s * 0.05f));
                break;
            case GainKind.Minions: // a skull
                dl.AddCircleFilled(c + new Vector2(0, -s * 0.2f), s * 0.8f, colour, 16);
                dl.AddRectFilled(c + new Vector2(-s * 0.45f, s * 0.3f), c + new Vector2(s * 0.45f, s), colour);
                dl.AddCircleFilled(c + new Vector2(-s * 0.32f, -s * 0.2f), s * 0.22f, Style.Colour(Style.Iron), 8);
                dl.AddCircleFilled(c + new Vector2(s * 0.32f, -s * 0.2f), s * 0.22f, Style.Colour(Style.Iron), 8);
                break;
            case GainKind.Speed: // two chevrons
                foreach (var dx in new[] { -s * 0.55f, s * 0.35f })
                {
                    dl.AddLine(c + new Vector2(dx - s * 0.4f, -s * 0.75f), c + new Vector2(dx + s * 0.4f, 0), colour, 2.2f);
                    dl.AddLine(c + new Vector2(dx + s * 0.4f, 0), c + new Vector2(dx - s * 0.4f, s * 0.75f), colour, 2.2f);
                }

                break;
            case GainKind.Unique: // a diamond
                Polygon(dl, colour, c + new Vector2(0, -s), c + new Vector2(s, 0), c + new Vector2(0, s), c + new Vector2(-s, 0));
                break;
            case GainKind.OtherHand: // arrows both ways
                dl.AddLine(c + new Vector2(-s, -s * 0.4f), c + new Vector2(s, -s * 0.4f), colour, 1.8f);
                dl.AddLine(c + new Vector2(s, -s * 0.4f), c + new Vector2(s * 0.45f, -s * 0.9f), colour, 1.8f);
                dl.AddLine(c + new Vector2(-s, s * 0.4f), c + new Vector2(s, s * 0.4f), colour, 1.8f);
                dl.AddLine(c + new Vector2(-s, s * 0.4f), c + new Vector2(-s * 0.45f, s * 0.9f), colour, 1.8f);
                break;
            case GainKind.Open: // a ring with a dot: there is more
                dl.AddCircle(c, s, colour, 16, 1.8f);
                dl.AddCircleFilled(c, s * 0.3f, colour, 8);
                break;
            case GainKind.Boss: // a crown: drops from one boss only
                dl.AddRectFilled(c + new Vector2(-s * 0.85f, s * 0.25f), c + new Vector2(s * 0.85f, s * 0.75f), colour);
                Polygon(dl, colour, c + new Vector2(-s * 0.85f, s * 0.3f), c + new Vector2(-s * 0.85f, -s * 0.7f), c + new Vector2(-s * 0.25f, s * 0.3f));
                Polygon(dl, colour, c + new Vector2(-s * 0.45f, s * 0.3f), c + new Vector2(0, -s * 0.95f), c + new Vector2(s * 0.45f, s * 0.3f));
                Polygon(dl, colour, c + new Vector2(s * 0.25f, s * 0.3f), c + new Vector2(s * 0.85f, -s * 0.7f), c + new Vector2(s * 0.85f, s * 0.3f));
                break;
        }
    }

    /// <summary>Your item against the goal, mod by mod.</summary>
    private void ComparisonContent(SlotState s)
    {
        const float width = 440;
        Style.Heading(L($"{SlotName(s)}: yours and the goal", $"{SlotName(s)}: deins und das Ziel"));
        if (s.Measured)
        {
            // Only the way up: an item weaker than your own is of no use to anybody, so it is not mentioned
            var (simple, full) = (s.GainSimple.Points + s.SpeedSimple, s.GainFull.Points + s.SpeedFull);
            foreach (var (title, g, speed, show) in new[] { (L("Ordinary item", "Gewöhnliches Teil"), s.GainSimple, s.SpeedSimple, simple > 0.5), (L("Very good item", "Sehr gutes Teil"), s.GainFull, s.SpeedFull, full > 0.5 && full > simple) })
                if (show) ChipLine(title, Gains(g, speed), width);
            if (simple <= 0.5 && full <= 0.5) NoteBox.Text(L("Nothing better to expect at your level. Keep it.", "Auf deinem Level ist kaum Besseres drin. Behalten."), NoteBox.Green);
            foreach (var u in s.Uniques) ChipLine(Shorten(u.Item.Name + (u.OtherHand ? L(" + sceptre", " + Zepter") : ""), 230), Gains(u.Gain.Careful, 0), width, UniqueColour);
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
            NoteBox.Text(a.Length == 0 ? " " : Shorten(a, 170), fa);
            ImGui.SameLine(x + 178);
            NoteBox.Text(b, fb);
            if (share is { } w)
            {
                ImGui.SameLine(x + 240);
                Style.Bar(90, 7, w, w >= 0.9f ? Style.Green : w >= 0.4f ? Style.Gold : Style.Red);
            }

            ImGui.SameLine(x + 385 - ImGui.CalcTextSize(c).X);
            NoteBox.Text(c, Style.Ash);
            ImGui.SameLine(x + width - ImGui.CalcTextSize(d).X);
            NoteBox.Text(d, Style.Ash);
        }

        Columns("", L("yours", "deins"), L("goal", "Ziel"), L("counts", "zählt"), Style.Ash, Style.Ash, null);
        Style.Separator(width);
        // Shows what makes up the goal and what your own item already has of it
        foreach (var m in s.Mods.Where(m => m.Weight >= s.Ideal * 0.05 || m.Points >= s.Ideal * 0.04).Take(7))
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
        var hint = (s.Measured ? "" : L($"Yours reaches {s.Share * 100:0}% of a good item for your level. ", $"Deins erreicht {s.Share * 100:0}% von einem guten Teil für dein Level. ")) +
                   (s.GoalItem is { Name.Length: > 0 } z && Defences.IsArmourPiece(s.ItemClass) ? L($"A good base: {z.Name}.", $"Eine gute Basis: {z.Name}.") : "");
        if (hint.Length > 0) NoteBox.Note(hint, width, NoteBox.Grey);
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
