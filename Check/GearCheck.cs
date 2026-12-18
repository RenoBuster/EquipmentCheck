using System;
using System.Collections.Generic;
using System.Linq;
using PluginShared;

namespace EquipmentCheck;

/// <param name="Has">Value on the worn item, 0: missing</param>
/// <param name="Goal">Good roll for your own level</param>
/// <param name="Weight">What the mod is worth at the goal value, in points</param>
public record ModState(string Id, string Text, double Has, double Goal, double Weight, bool Rare)
{
    public double Points => Goal <= 0 ? 0 : Weight * Has / Goal;
}

/// <summary>One gear slot compared to a good item for build and level. Points are roughly percent more damage or twice as much survival.</summary>
public class SlotState
{
    public string SlotId, ItemClass;
    public ItemData Item;
    public List<ModState> Mods = [];
    public double Ideal, Has;
    /// <summary>Example of base and defence or damage mods that make up the goal.</summary>
    public ItemData GoalItem;
    /// <summary>Points an easily obtained item would have: ordinary mods, medium rolls.</summary>
    public double Easy;

    /// <summary>Uniques live off special mods that no table knows. Only the measurement can rate them.</summary>
    public bool Unique => !string.IsNullOrEmpty(Item?.UniqueName);
    /// <summary>Mods that do not exist on normal items. From two on, the item is probably better than the number says.</summary>
    public int SpecialMods;
    public bool Uncertain => SpecialMods >= 2;

    public double Share => Ideal <= 0 ? 1 : Math.Clamp(Has / Ideal, 0, 1);
    public double Gap => Math.Max(0, Ideal - Has);
    public double QuickGain => Math.Max(0, Easy - Has);

    /// <summary>Two sample items to measure: a very good one and an easily obtained one.</summary>
    public ItemData Full, Simple;
    /// <summary>The same slot with the weapon type that is worn, if the guide names another one. The measurement decides between the two.</summary>
    public SlotState WornType;
    /// <summary>What the sample items bring according to Path of Building. Null: not calculated yet.</summary>
    public PobGain GainFull, GainSimple;
    /// <summary>Path of Building cannot value movement speed, so it counts extra.</summary>
    public double SpeedFull, SpeedSimple;
    public bool Measured => GainFull is { Error: null } && GainSimple is { Error: null };
    public double PointsFull => GainFull == null ? 0 : Math.Max(0, Math.Max(GainFull.Points + SpeedFull, PointsSimple));
    public double PointsSimple => GainSimple == null ? 0 : Math.Max(0, GainSimple.Points + SpeedSimple);
    /// <summary>A worn unique that stays: a swap would break something, or it has effects no number contains, or only a very good item would beat it.</summary>
    public bool Keep;
    /// <summary>Uniques that are worth more here than the worn item, best first.</summary>
    public List<UniqueGain> Uniques = [];
    /// <summary>If Path of Building does not understand mods on your own item, the item is better than measured.</summary>
    public bool OldUnclear => GainFull is { OldUnread: > 0 };
    /// <summary>What is missing most, most important first.</summary>
    public IEnumerable<ModState> Missing => Mods.Where(m => m.Has < m.Goal * 0.5 && m.Weight >= Ideal * 0.08).OrderByDescending(m => m.Weight - m.Points);
}

/// <summary>
/// Compares the whole gear with what the build could use at this level and says where to start.
/// Rating works exactly like the trade search, so recommendation and search never disagree.
/// </summary>
public partial class GearCheck
{
    public static readonly string[] SlotNames = ["Weapon1", "Offhand1", "Helm1", "Amulet1", "BodyArmour1", "Ring1", "Ring2", "Gloves1", "Belt1", "Boots1"];

    public List<SlotState> States = [];
    /// <summary>Ordinary mods are enough for a noticeable step.</summary>
    public List<SlotState> Quick = [];
    /// <summary>Largest possible gain, but needs a rarer mod.</summary>
    public List<SlotState> Big = [];
    /// <summary>The best uniques over all slots, one per slot.</summary>
    public List<UniqueGain> Uniques = [];

    private IEnumerable<SlotState> RatedSlots => States.Where(s => !s.Unique);
    public double TotalIdeal => RatedSlots.Sum(s => s.Ideal);
    public double Total => TotalIdeal <= 0 ? 0 : RatedSlots.Sum(s => Math.Min(s.Has, s.Ideal)) / TotalIdeal;
    /// <summary>Share of a gain in the whole gear.</summary>
    public double Percent(double points) => TotalIdeal <= 0 ? 0 : points / TotalIdeal * 100;

    /// <summary>All slots have been measured with Path of Building, the order is based on real numbers.</summary>
    public bool Measured { get; private set; }

    /// <summary>How much of the reachable strength is already there. Gains of the slots work together, hence multiplied and not added.</summary>
    public double TotalMeasured => 1 / States.Where(s => s.Measured && !s.Keep).Aggregate(1.0, (a, s) => a * (1 + s.PointsFull / 100));

    /// <summary>Sample items that have been measured, and all of them.</summary>
    public (int Done, int Total) Parts
    {
        get
        {
            var all = States.Concat(States.Where(s => s.WornType != null).Select(s => s.WornType)).Where(s => s.Full != null && s.Simple != null).ToList();
            return (all.Count(s => s.GainSimple != null) + all.Count(s => s.GainFull != null), all.Count * 2);
        }
    }

    /// <summary>Queries the sample items. Once all answers are in, the recommendations are reordered by measured gain.</summary>
    /// <param name="fetch">Slot, new item, old item. Null while still calculating</param>
    /// <param name="buildUniques">Uniques the build wants. They are never recommended for replacement</param>
    public bool Measure(Func<string, string, string, PobGain> fetch, ISet<string> buildUniques)
    {
        if (Measured) return true;
        var finished = true;
        foreach (var s in States.Concat(States.Where(s => s.WornType != null).Select(s => s.WornType)).Where(s => s.Full != null && s.Simple != null))
        {
            var old = PobText.From(s.Item);
            s.GainSimple ??= fetch(s.SlotId, PobText.From(s.Simple), old)?.Careful;
            s.GainFull ??= fetch(s.SlotId, PobText.From(s.Full), old)?.Careful;
            finished &= s.GainSimple != null && s.GainFull != null;
        }

        if (!finished) return false;
        Measured = true;
        States = States.Select(s => s.WornType is { Measured: true } w && (!s.Measured || w.PointsFull > s.PointsFull) ? w : s).ToList();
        // Who wears a unique usually knows why. It only counts as weak if nothing speaks for it any more
        foreach (var s in States.Where(s => s.Measured && s.Unique))
            s.Keep = buildUniques.Contains(s.Item.UniqueName) || s.OldUnclear || s.GainFull.Unwearable || s.GainFull.MissingSpirit > 0 || s.PointsFull < Threshold(s, 5) || s.PointsSimple < 3;
        var pending = States.Where(s => s.Measured && !s.Keep).ToList();
        Quick = pending.Where(s => !s.Unique && s.PointsSimple >= Threshold(s, 3)).OrderByDescending(s => s.PointsSimple).Take(3).ToList();
        Big = pending.Except(Quick).Where(s => s.PointsFull >= Threshold(s, 5)).OrderByDescending(s => s.PointsFull).Take(3).ToList();
        return true;
    }

    /// <summary>An item with mods Path of Building does not understand, or a unique, must be clearly worse before we suggest replacing it.</summary>
    private static double Threshold(SlotState s, double normal) => s.Unique || s.OldUnclear ? normal * 2.5 : normal;

    /// <summary>Picks the uniques worth a look. Only after <see cref="Measure"/>: they have to hold their own against ordinary items.</summary>
    /// <param name="of">All measured uniques of a slot</param>
    public void SuggestUniques(Func<string, IReadOnlyList<UniqueGain>> of, ISet<string> buildUniques)
    {
        if (!Measured) return;
        var worn = States.Select(s => s.Item?.UniqueName).Where(n => !string.IsNullOrEmpty(n)).ToHashSet();
        foreach (var s in States.Where(s => s.Measured))
            // Builds are made around a unique with effects no number contains. Nothing can be said against it, so nothing is suggested instead
            s.Uniques = s.Unique && (s.OldUnclear || buildUniques.Contains(s.Item.UniqueName)) ? [] : of(s.SlotId).Where(u => !worn.Contains(u.Item.Name) && IsWorthwhile(u, s)).Take(3).ToList();
        Uniques = States.Where(s => s.Uniques.Count > 0).Select(s => s.Uniques[0]).OrderByDescending(u => u.Points).DistinctBy(u => u.Item.Name).Take(3).ToList();
    }

    /// <summary>
    /// Better than the worn item, better than an ordinary rare and about as good as a very good one, without breaking anything.
    /// Tougher minions alone are no reason, and neither is one half at the price of the other.
    /// </summary>
    private static bool IsWorthwhile(UniqueGain u, SlotState s)
    {
        var g = u.Gain.Careful;
        return !g.Drawback && g.MissingSpirit == 0 && g.MissingAttribute <= 10 && g.Survival >= -35 && g.Damage >= -15 && g.Damage + 0.5 * g.Survival >= 3
               && g.Points >= Threshold(s, 5) && g.Points >= s.PointsSimple + 2 && g.Points >= s.PointsFull * 0.8;
    }

    public static GearCheck Evaluate(List<SlotWish> slots, IReadOnlyDictionary<string, ItemData> worn, Func<string, string> classOfBase, GearWeights weights, BuildProfile profile, TradeOptions o)
    {
        var check = new GearCheck();
        foreach (var slotId in SlotNames)
        {
            var item = worn.GetValueOrDefault(slotId);
            var itemClass = GearLogic.ClassForSlot(slots, slotId, o.Level, classOfBase, item?.ItemClass, profile);
            if (itemClass == null || slotId == "Offhand1" && item == null && IsTwoHanded(worn.GetValueOrDefault("Weapon1")?.ItemClass)) continue;
            var state = AssessSlot(slotId, itemClass, item, slots, classOfBase, weights, profile, o);
            var other = item != null && item.ItemClass != itemClass ? AssessSlot(slotId, item.ItemClass, item, slots, classOfBase, weights, profile, o) : null;
            if (state is not { Ideal: > 0 }) (state, other) = (other, null);
            if (state is not { Ideal: > 0 }) continue;
            state.WornType = other is { Ideal: > 0 } ? other : null;
            check.States.Add(state);
        }

        // Quick: the easy step brings something noticeable and closes a good part of the gap.
        // If the one mod that matters is missing, the slot belongs in the second list
        var noticeable = check.TotalIdeal * 0.012;
        check.Quick = check.RatedSlots.Where(s => !s.Uncertain && s.QuickGain >= Math.Max(noticeable, s.Gap * 0.2) && s.Share < 0.5).OrderByDescending(s => s.QuickGain).Take(3).ToList();
        check.Big = check.RatedSlots.Except(check.Quick).Where(s => !s.Uncertain && s.Gap >= check.TotalIdeal * 0.03 && s.Share < 0.75).OrderByDescending(s => s.Gap).Take(3).ToList();
        return check;
    }

    private static SlotState AssessSlot(string slotId, string itemClass, ItemData item, List<SlotWish> slots, Func<string, string> classOfBase, GearWeights weights, BuildProfile profile, TradeOptions o)
    {
        if (TradeMods.From(itemClass) is not { } k) return null;
        // Armour pieces and weapons count as a whole including the base: old boots with good mods are still old boots
        var armour = profile.Defences != null && Defences.IsArmourPiece(itemClass);
        var weapon = TradeSearch.IsMartialWeapon(itemClass) && profile.Attack >= 0.5;
        var power = 90 * profile.Attack * Math.Pow(profile.Weapon, 2);
        var all = TradeSearch.Rated(k, itemClass, slots, classOfBase, weights, profile, item, o, weapon).Where(x => !armour || !Defences.IsBaseValueMod(x.Mod.Words)).ToList();
        var state = new SlotState { SlotId = slotId, ItemClass = itemClass, Item = item };
        // Each kind only once: "% Armour and Energy Shield" and "% Energy Shield" never occur together
        foreach (var g in all.GroupBy(x => TradeSearch.Family(x.Mod)))
        {
            var bestOne = g.MaxBy(x => x.Points);
            // Add up resistances per element, also from "all Elemental" and "Fire and Chaos"
            if (TradeSearch.AllElements(bestOne.Mod.Words) && all.Any(x => TradeSearch.Element(x.Mod.Words) is not (null or "chaos"))) continue;
            var has = TradeSearch.Element(bestOne.Mod.Words) is { } element ? Math.Max(0, Resistances.On(item?.Mods)[element]) : item?.Mods.Select(GearLogic.Clean).Where(z => g.Any(x => x.Mod.Pattern == GearWeights.PatternOf(z))).Sum(z => GearLogic.Number(z) ?? 0) ?? 0;
            // Nobody lacks a mod that normal items cannot have. It only appears if it is there or the build asks for it
            if (bestOne.Mod.Special && has <= 0 && !TradeSearch.IsWanted(slots, o.Level, bestOne.Mod)) continue;
            state.Mods.Add(new ModState(bestOne.Mod.Id, TradeSearch.Short(bestOne.Mod.Text), has, bestOne.Typical, bestOne.Points, GearLogic.KindOf(bestOne.Mod.Words) == ModKind.SkillLevel));
        }

        state.SpecialMods = item?.Mods.Select(GearLogic.Clean).Count(z => k.Find(z) == null && !HarmlessRegex().IsMatch(z) && Resistances.On([z]).Values.All(v => v == 0)) ?? 0;

        // Base value: needs two of the three prefixes to be good
        double baseIdeal = 0, baseHas = 0, baseEasy = 0;
        if (armour)
        {
            state.GoalItem = GoalArmour(k, itemClass, o.Level, profile.Defences, 1);
            double W(ItemData i) => i == null ? 0 : Defences.Total(i) is var (a, b, c) ? profile.Defences.Part(a, b, c) * 0.5 : 0;
            (baseIdeal, baseHas, baseEasy) = (W(state.GoalItem), W(item), W(GoalArmour(k, itemClass, o.Level, profile.Defences, 0.5)));
            if (baseIdeal > 0.3) state.Mods.Add(new ModState("grund", BaseValueName(state.GoalItem), baseHas, baseIdeal, baseIdeal, false));
        }
        else if (weapon)
        {
            state.GoalItem = GoalWeapon(k, itemClass, o.Level, 1);
            double W(ItemData i) => i == null ? 0 : TradeSearch.Dps(i, profile.ElementOnWeapon);
            var goal = W(state.GoalItem);
            if (goal > 0)
            {
                (baseIdeal, baseHas, baseEasy) = (power, power * Math.Min(1.3, W(item) / goal), power * W(GoalWeapon(k, itemClass, o.Level, 0.5)) / goal);
                state.Mods.Add(new ModState("dps", "Damage per second", W(item), goal, baseIdeal, false));
            }
        }

        var families = all.GroupBy(x => TradeSearch.Family(x.Mod)).Select(g => g.MaxBy(x => x.Points)).Where(x => !x.Mod.Special || TradeSearch.IsWanted(slots, o.Level, x.Mod)).ToList();
        double Best(Func<(TradeMods.Mod Mod, double Typical, double Points), double> value, int prefixes, int suffixes) => families.GroupBy(x => x.Mod.Suffix).Sum(g => g.Select(value).OrderDescending().Take(g.Key ? suffixes : prefixes).Sum());
        // Base value and required Spirit occupy prefixes
        var free = Math.Max(0, (baseIdeal > 0.3 ? 1 : 3) - (TradeSearch.SpiritNeeded(item, o) > 0 ? 1 : 0));
        state.Ideal = baseIdeal + Best(x => x.Points, free, 3);
        state.Has = item == null ? 0 : state.Mods.Sum(m => m.Points);
        // Easily obtained: two prefixes and two suffixes with 60 % of the good roll, of skill levels only the first
        state.Easy = baseEasy + Best(x => GearLogic.KindOf(x.Mod.Words) == ModKind.SkillLevel ? x.Typical > 1 ? x.Points / x.Typical : 0 : x.Points * 0.6, Math.Min(2, free), 2) * 0.75;
        state.Mods = state.Mods.OrderByDescending(m => m.Weight).ToList();
        (state.Full, state.Simple) = (SampleItem(state, k, families, o, 3, 1), SampleItem(state, k, families, o, 2, 0.6));
        foreach (var m in state.Mods.Where(m => m.Text == "increased Movement Speed"))
            (state.SpeedFull, state.SpeedSimple) = (state.SpeedFull + m.Weight - m.Points, state.SpeedSimple + m.Weight * 0.6 - m.Points);
        return state;
    }

    /// <summary>An item as you would buy it for this slot: the most valuable mods per side, plus runes and quality of your own.</summary>
    private static ItemData SampleItem(SlotState s, TradeMods.ItemClass k, List<(TradeMods.Mod Mod, double Typical, double Points)> families, TradeOptions o, int perSide, double quality)
    {
        var baseType = s.GoalItem?.Name ?? (s.Unique ? null : s.Item?.Name) ?? k.BestBases(o.Level).MaxBy(b => b.Level)?.Name ?? s.ItemClass switch { "Ring" => "Iron Ring", "Amulet" => "Crimson Amulet", "Belt" => "Rawhide Belt", _ => s.Item?.Name };
        if (baseType == null) return null;
        var mods = new List<string>();
        foreach (var z in quality < 1 ? (s.GoalItem?.Mods ?? []).Take(1) : s.GoalItem?.Mods ?? [])
            mods.Add(quality < 1 ? LeadingNumberRegex().Replace(z, m => ((int)(int.Parse(m.Value) * 0.5)).ToString()) : z);
        foreach (var side in families.Where(x => !x.Mod.Special).GroupBy(x => x.Mod.Suffix))
            foreach (var x in side.OrderByDescending(x => x.Points).Take(!side.Key && s.GoalItem != null ? 1 : perSide))
                mods.Add(x.Mod.Line(Math.Max(1, GearLogic.KindOf(x.Mod.Words) == ModKind.SkillLevel ? quality < 1 ? 1 : x.Typical : Math.Round(x.Typical * quality))));
        // Spirit that auras depend on must also come with the new item
        if (s.ItemClass != "Sceptre" && k.Mods.Any(m => GearLogic.KindOf(m.Words) == ModKind.Spirit) && TradeSearch.SpiritNeeded(s.Item, o) is > 0 and var spirit && !mods.Any(m => GearLogic.Words(m).SetEquals(["spirit"]))) mods.Add($"+{spirit} to Spirit");
        var same = s.Item != null && baseType == s.Item.Name;
        return new ItemData(s.ItemClass, baseType, "", 0, [.. same ? s.Item.Implicits : [], .. mods])
            { Implicits = same ? s.Item.Implicits : [], Runes = s.Unique ? [] : s.Item?.Runes ?? [], Quality = !PobText.HasQuality(s.ItemClass) ? 0 : quality < 1 ? s.Item?.Quality ?? 0 : Math.Max(20, s.Item?.Quality ?? 0) };
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\d+")]
    private static partial System.Text.RegularExpressions.Regex LeadingNumberRegex();

    /// <summary>The armour piece that helps this character most at its level. quality 1: both defence mods with a good roll, 0.5: only the percentage one, half as high.</summary>
    private static ItemData GoalArmour(TradeMods.ItemClass k, string itemClass, int level, Defences defences, double quality) => k.BestBases(level).Select(b =>
    {
        double Roll(bool percent) => k.Mods.Where(m => Defences.IsBaseValueMod(m.Words) && m.Words.Contains("increased") == percent && Fits(m.Words, b)).Select(m => m.Typical(level)).DefaultIfEmpty().Max();
        var mods = new List<string>();
        if (Roll(true) * quality is > 0 and var p) mods.Add(Line(b, p, true));
        if (quality >= 1 && Roll(false) is > 0 and var f && IsSingle(b)) mods.Add(Line(b, f, false));
        return new ItemData(itemClass, b.Name, "", b.Level, mods) { ArmourBase = b.Armour, EvasionBase = b.Evasion, ShieldBase = b.Shield };
    }).MaxBy(i => Defences.Total(i) is var (a, b, c) ? defences.Part(a, b, c) : 0);

    private static bool Fits(HashSet<string> w, TradeMods.BaseType b) => w.Contains("armour") == b.Armour > 0 && w.Contains("evasion") == b.Evasion > 0 && w.Contains("shield") == b.Shield > 0;
    private static bool IsSingle(TradeMods.BaseType b) => (b.Armour > 0 ? 1 : 0) + (b.Evasion > 0 ? 1 : 0) + (b.Shield > 0 ? 1 : 0) == 1;

    private static string Line(TradeMods.BaseType b, double value, bool percent)
    {
        var names = new[] { (b.Armour > 0, "Armour"), (b.Evasion > 0, IsSingle(b) ? "Evasion Rating" : "Evasion"), (b.Shield > 0, "Energy Shield") }.Where(x => x.Item1).Select(x => x.Item2).ToList();
        if (!percent) return $"+{(int)value} to {(names[0] == "Energy Shield" ? "maximum " : "")}{names[0]}";
        return $"{(int)value}% increased {(names.Count == 1 ? names[0] : string.Join(", ", names.SkipLast(1)) + " and " + names[^1])}";
    }

    private static string BaseValueName(ItemData goal) =>
        string.Join(" / ", new[] { (goal.ArmourBase, "Armour"), (goal.EvasionBase, "Evasion"), (goal.ShieldBase, "Energy Shield") }.Where(x => x.Item1 > 0).Select(x => x.Item2));

    private static ItemData GoalWeapon(TradeMods.ItemClass k, string itemClass, int level, double quality)
    {
        if (k.Bases.Where(b => b.Level <= level && b.Max > 0).MaxBy(b => (b.Min + b.Max) * 1000.0 / Math.Max(1, b.Ms)) is not { } baseType) return null;
        string Mod(string text) => k.Mods.FirstOrDefault(m => m.Text == text) is { } m && m.Typical(level) is > 0 and var w ? m.Line(Math.Round(w * quality)) : null;
        var mods = new[] { Mod("#% increased Physical Damage"), quality >= 1 ? Mod("Adds # to # Physical Damage") : null, quality >= 1 ? Mod("#% increased Attack Speed") : null }.Where(x => x != null).ToList();
        return new ItemData(itemClass, baseType.Name, "", baseType.Level, mods) { DamageMin = baseType.Min, DamageMax = baseType.Max, AttackMs = baseType.Ms };
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"Charm Slot|Grants Skill|Maximum Quality|Allocates|Light Radius|Flask|Attribute Requirements|to (Strength|Dexterity|Intelligence)|Stun|Thorns", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex HarmlessRegex();

    /// <summary>Takes both hands. A bow does too, but keeps its quiver.</summary>
    public static bool IsTwoHanded(string itemClass) => itemClass is "Staff" or "Warstaff" or "Crossbow" or "Talisman" || itemClass?.StartsWith("Two Hand") == true;
}
