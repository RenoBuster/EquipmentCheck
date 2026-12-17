using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using PluginShared;
using static PluginShared.Texts;

namespace EquipmentCheck;

public enum ModKind { Exact, Resistance, EnergyShield, Spirit, Life, Mana, SkillLevel, Attribute }

/// <summary>What the build wants on a slot. Weight: the higher, the more important.</summary>
/// <param name="Loose">The guide only names the kind of mod ("flat damage", "+ levels"): every mod that contains these words fits</param>
public record Wish(string Text, ModKind Kind, HashSet<string> Words, double Weight, bool Loose = false);

/// <summary>What is known about an item, independent of the game.</summary>
public record ItemData(string ItemClass, string Name, string UniqueName, int RequiredLevel, List<string> Mods)
{
    /// <summary>Not identified: the mods are unknown, so nothing can be said about the item.</summary>
    public bool Identified { get; init; } = true;

    // Base values without mods, 0: the item has none or it is unreadable
    public int ArmourBase { get; init; }
    public int EvasionBase { get; init; }
    public int ShieldBase { get; init; }
    public int DamageMin { get; init; }
    public int DamageMax { get; init; }
    public int AttackMs { get; init; }

    /// <summary>What socketed runes change on the base values. Separate from the mods: they are gone after a swap, and an ideal item has none either.</summary>
    public List<string> Runes { get; init; } = [];

    /// <summary>Sockets with a rune or something else in them. Some uniques give more for each.</summary>
    public int SocketsFilled { get; init; }

    /// <summary>Fixed mods of the base, also contained in <see cref="Mods"/>.</summary>
    public List<string> Implicits { get; init; } = [];

    /// <summary>Own name of a rare item ("Corruption Shell"). Uniques are in UniqueName.</summary>
    public string Title { get; init; } = "";
    public string DisplayName => !string.IsNullOrEmpty(UniqueName) ? UniqueName : !string.IsNullOrEmpty(Title) ? Title : Name;

    /// <summary>Quality in percent.</summary>
    public int Quality { get; init; }
    public int Str { get; init; }
    public int Dex { get; init; }
    public int Int { get; init; }
}

/// <summary>
/// TooLow: right mod, but the value is far below the goal of the build. Does not count for the colour tier.
/// Steps: contribution to the colour tier. A good normal mod counts 1, a weak roll less, a key mod like +1 minion level 4.
/// </summary>
public record Hit(string Mod, ModValue Value, double? Goal, double Steps, bool BuildwideOnly, bool TooLow)
{
    public double Points => Value.Points;
    public bool IsKeyMod => Steps >= 2.5;
}

public class SlotWish
{
    public SlotEntry Slot;
    public List<Wish> Wishes = [];
    public List<(string Text, HashSet<string> Words, double Value)> Targets = [];
    public List<string> Names = []; // Lines that may be a base name ("Rattling Sceptre")
}

public class Rating
{
    public ItemData Item;
    public SlotWish Slot; // null: only checked against the whole build (jewels)
    public List<Hit> Hits = [];
    public List<Wish> Missing = [];
    public bool IsBuildUnique;
    /// <summary>Most valuable mod that would be possible on this slot but is missing here.</summary>
    public GearWeights.Entry Top;

    /// <summary>For every comparison: what the mods bring together, weighted by damage and survival.</summary>
    public double Points => Hits.Sum(x => x.Points) + (IsBuildUnique ? 100 : 0);

    /// <summary>Number of matching mods.</summary>
    public int Count => Hits.Count(x => !x.TooLow);

    /// <summary>Colour tier: 1 green, 2 yellow, 3 blue, 4 red, 5 purple, 6 rainbow. A unique named by the build is always tier 6.</summary>
    public int Tier => IsBuildUnique ? 6 : Count == 0 ? 0 : (int)Math.Clamp(Math.Round(Hits.Sum(x => x.Steps), MidpointRounding.AwayFromZero), 1, 6);
}

/// <summary>Understands the gear hints of a build and compares them with the mods of an item.</summary>
public static partial class GearLogic
{
    private static readonly HashSet<string> FillerWords =
        ["to", "of", "the", "your", "a", "an", "and", "maximum", "local", "pseudo", "total"];

    private static readonly HashSet<string> ResistanceWords = ["fire", "cold", "lightning", "elemental", "all", "resistance", "max"];
    private static readonly HashSet<string> ShieldWords = ["increased", "energy", "shield", "armour", "evasion", "rating"];
    private static readonly string[] Attributes = ["strength", "dexterity", "intelligence"];

    #region Taking texts apart

    /// <summary>"+{0}% to [Resistances|Fire Resistance]" and "#% to Fire Resistance (local)" both become {fire, resistance}.</summary>
    public static HashSet<string> Words(string text)
    {
        text = BracketRegex().Replace(text ?? "", m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value);
        text = RoundBracketRegex().Replace(text, " ");
        var words = WordsRegex().Matches(text.ToLowerInvariant()).Select(m => Singular(m.Value)).Where(x => !FillerWords.Contains(x)).ToHashSet();
        if (words.Contains("resistance") && text.Contains("maximum", StringComparison.OrdinalIgnoreCase)) words.Add("max");
        return words;
    }

    public static string Clean(string mod) =>
        BracketRegex().Replace(mod ?? "", m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value).Trim();

    private static string Singular(string w) => w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss") && w != "chaos" ? w[..^1] : w;

    public static double? Number(string text)
    {
        var numbers = NumberRegex().Matches(text ?? "").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
        if (numbers.Count == 0) return null;
        // "Adds 3 to 7 Damage" counts as the average, otherwise the first number applies
        return numbers.Count > 1 && RangeRegex().IsMatch(text) ? (numbers[0] + numbers[1]) / 2 : numbers[0];
    }

    public static ModKind KindOf(HashSet<string> w)
    {
        if (w.Contains("resistance") && (w.Count == 1 || w.IsSubsetOf(ResistanceWords))) return ModKind.Resistance;
        if (w.Contains("energy") && w.Contains("shield") && w.IsSubsetOf(ShieldWords)) return ModKind.EnergyShield;
        if (w.Contains("level") && w.Contains("all") && w.Contains("skill")) return ModKind.SkillLevel;
        if (w.SetEquals(["spirit"]) || w.SetEquals(["increased", "spirit"])) return ModKind.Spirit;
        if (w.SetEquals(["life"]) || w.SetEquals(["increased", "life"])) return ModKind.Life;
        if (w.SetEquals(["mana"]) || w.SetEquals(["increased", "mana"])) return ModKind.Mana;
        if (w.Count == 1 && Attributes.Contains(w.First())) return ModKind.Attribute;
        return ModKind.Exact;
    }

    public static bool Fits(Wish wish, HashSet<string> mod)
    {
        if (wish.Loose) return wish.Words.IsSubsetOf(mod) && !mod.Contains("minion") && !mod.Contains("ally") && !mod.Contains("allie") && !mod.Contains("taken");
        var kind = KindOf(mod);
        return wish.Kind switch
        {
            ModKind.Resistance => kind == ModKind.Resistance && mod.Count > 1,
            ModKind.EnergyShield or ModKind.Spirit or ModKind.Life or ModKind.Mana => kind == wish.Kind,
            // "+1 to Level of all Skills" also helps when the build looks for minion levels
            ModKind.SkillLevel => kind == ModKind.SkillLevel && mod.IsSubsetOf(wish.Words),
            ModKind.Attribute => mod.SetEquals(wish.Words) || mod.SetEquals(["all", "attribute"]),
            _ => mod.SetEquals(wish.Words)
        };
    }

    #endregion

    #region Reading the hints of the build

    public static SlotWish Read(SlotEntry slot)
    {
        var result = new SlotWish { Slot = slot };
        // Flasks and charms are not rated. Their hints must not count as wishes for the gear either
        if (slot.InventoryId.StartsWith("Flask") || slot.InventoryId.StartsWith("Charm") || slot.InventoryId.StartsWith("Trinket")) return result;
        var lines = Markup.PlainText(slot.Note).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        var goalFrom = lines.FindIndex(x => x.Equals("Goal", StringComparison.OrdinalIgnoreCase));
        var list = lines.Where(x => NumberingRegex().IsMatch(x)).ToList();
        // Without "Goal" and without a list the hint consists of the goal item only
        var goalOnly = goalFrom < 0 && list.Count == 0 && lines.Any(x => ModLineRegex().IsMatch(x) && Exists(Words(x)));
        var advice = goalOnly ? [] : goalFrom < 0 ? lines : lines.Take(goalFrom).ToList();
        var goal = goalOnly ? lines : goalFrom < 0 ? [] : lines.Skip(goalFrom + 1).ToList();

        result.Names = lines.Where(x => !NumberRegex().IsMatch(x) && x.Length < 40).Select(x => BaseRegex().Replace(x, "").Trim()).ToList();

        var rank = 0;
        if (list.Count > 0)
            foreach (var z in list) Fresh(NumberingRegex().Replace(z, ""));
        else
            foreach (var t in advice.Where(x => !LaterRegex().IsMatch(x)).SelectMany(Keywords)) Fresh(t);

        foreach (var z in goal)
        {
            if (!NumberRegex().IsMatch(z) || UnimportantRegex().IsMatch(z)) continue;
            var words = Words(z);
            if (words.Count == 0 || !Exists(words)) continue;
            result.Targets.Add((z, words, Number(z) ?? 0));
            if (!result.Wishes.Any(w => Fits(w, words))) result.Wishes.Add(new Wish(z, KindOf(words), words, 1.5));
        }

        // Whoever needs one resistance can almost always use the others too
        if (result.Wishes.Any(w => w.Kind == ModKind.Resistance) && !result.Wishes.Any(w => w.Kind == ModKind.Resistance && w.Weight >= 2))
            result.Wishes.Add(new Wish("Elemental Resistance", ModKind.Resistance, ["resistance"], 1.5));
        return result;

        void Fresh(string text)
        {
            if (text.Contains('_')) return; // internal names like "energy_shield_delay_-%"
            var parts = SplitUp(text).Select(x => (Text: x, Wish: Understand(x))).ToList();
            // "Health and resistances", "Prioritize highest physical dps": not a mod line, but the words in it say what is meant
            // If it is a mod that does not exist on ordinary items ("#% increased Energy Shield from Equipped Body Armour"), only its core counts
            if (parts.All(x => x.Wish == null)) parts = Keywords(text).Take(text.Contains('#') || NumberRegex().IsMatch(text) ? 1 : 9).Select(x => (Text: x, Wish: Understand(x))).ToList();
            foreach (var (_, wish) in parts)
                if (wish != null && !result.Wishes.Any(w => w.Words.SetEquals(wish.Words))) result.Wishes.Add(wish);
            if (parts.Any(x => x.Wish != null)) rank++;
        }

        Wish Understand(string text)
        {
            var words = Words(text);
            // "Increased Health", "Increased Resistances": written like this by many guides, meant are the usual mods
            if (words.Count == 2 && words.Contains("increased") && KindOf([.. words.Except(["increased"])]) is not ModKind.Exact) words.Remove("increased");
            if (words.Count == 0) return null;
            var weight = rank < 2 ? 3 : 2;
            var wish = new Wish(text.TrimEnd('.'), KindOf(words), words, weight);
            if (Exists(words) || wish.Kind != ModKind.Exact && words.Count == 1) return wish;
            // "Level of all Skills", "flat damage to attacks"
            if (words.Contains("level") && words.Contains("skill")) return wish with { Words = ["level", "skill"], Loose = true };
            if (words.Contains("damage") && (words.Contains("flat") || words.Contains("add"))) return wish with { Words = ["add", .. words.Except(["flat"])], Loose = true } is var flat && Exists(flat) ? flat : null;
            return null;
        }
    }

    /// <summary>Is there a mod on gear that this means? Guides also contain explanations, base names and special properties of uniques.</summary>
    private static bool Exists(HashSet<string> words) => Exists(new Wish("", KindOf(words), words, 1));
    private static bool Exists(Wish wish) => TradeMods.Patterns.Any(m => Fits(wish, m));

    // "Allies have increased Critical Hit Chance and Attack Speed" are two mods on the item
    private static IEnumerable<string> SplitUp(string text)
    {
        var m = DoubleRegex().Match(text);
        if (!m.Success || text.Contains("Energy Shield", StringComparison.OrdinalIgnoreCase)) return [text];
        return [m.Groups[1].Value + m.Groups[2].Value, m.Groups[1].Value + m.Groups[3].Value];
    }

    private static readonly (Regex Pattern, string Wish)[] Vocabulary =
    [
        (new Regex(@"level of all [a-z ]*?skills", RegexOptions.IgnoreCase), null),
        (new Regex(@"\+ ?(gem |skill )?levels?\b(?! of all)|\blevels of (all )?skills|\+\d* (to )?(skill|gem)s?\b", RegexOptions.IgnoreCase), "Level of Skills"),
        (new Regex(@"\bflat (physical|phys|fire|cold|lightning|elemental|added)?\s*(damage|dmg)\b|\badded damage\b", RegexOptions.IgnoreCase), "flat Damage"),
        (new Regex(@"\bphys(ical)? (dps|damage|dmg)\b(?! (is|taken|reduction|thorns))", RegexOptions.IgnoreCase), "increased Physical Damage"),
        (new Regex(@"\bcrit(ical)?( hit| strike)? chance\b", RegexOptions.IgnoreCase), "increased Critical Hit Chance"),
        (new Regex(@"\baccuracy\b", RegexOptions.IgnoreCase), "Accuracy Rating"),
        (new Regex(@"\b(item rarity|rarity of items|increased rarity|magic find)\b|\bMF\b", RegexOptions.IgnoreCase), "increased Rarity of Items found"),
        (new Regex(@"\barmou?r\b(?!.{0,12}(base|bases|piece))", RegexOptions.IgnoreCase), "Armour"),
        (new Regex(@"\bevasion\b", RegexOptions.IgnoreCase), "Evasion Rating"),
        (new Regex(@"minions deal increased damage", RegexOptions.IgnoreCase), null),
        (new Regex(@"minions have increased critical hit chance", RegexOptions.IgnoreCase), null),
        (new Regex(@"\bmove(ment)? ?speed\b|\bMS\b", RegexOptions.IgnoreCase), "increased Movement Speed"),
        (new Regex(@"cast speed", RegexOptions.IgnoreCase), "increased Cast Speed"),
        (new Regex(@"attack speed", RegexOptions.IgnoreCase), "increased Attack Speed"),
        (new Regex(@"spell damage", RegexOptions.IgnoreCase), "increased Spell Damage"),
        (new Regex(@"(?i:energy shield)|\bES\b"), "Energy Shield"),
        (new Regex(@"\bspirit\b", RegexOptions.IgnoreCase), "Spirit"),
        (new Regex(@"\b(life|health|hp)\b", RegexOptions.IgnoreCase), "maximum Life"),
        (new Regex(@"\bmana\b(?! (cost|regen))", RegexOptions.IgnoreCase), "maximum Mana"),
        (new Regex(@"\b(resistances?|resists?|res)\b", RegexOptions.IgnoreCase), "Resistance")
    ];

    /// <summary>"Spirit first, then +Level of all Minion Skills." gives the wishes in the order of the sentence.</summary>
    private static IEnumerable<string> Keywords(string sentence)
    {
        var until = 0;
        foreach (var (match, wish) in Vocabulary.Select(v => (Match: v.Pattern.Match(sentence), v.Wish)).Where(x => x.Match.Success).OrderBy(x => x.Match.Index).ThenByDescending(x => x.Match.Length))
        {
            if (match.Index < until) continue; // "Critical Hit Chance" in "Minions have increased Critical Hit Chance" is not a second wish
            until = match.Index + match.Length;
            yield return wish ?? match.Value;
        }
    }

    #endregion

    #region Rating an item

    /// <summary>Slots an item class fits. Null: not gear. Empty: jewel, only fits the tree.</summary>
    public static string[] SlotNames(string itemClass) => itemClass switch
    {
        "Ring" => ["Ring1", "Ring2"],
        "Amulet" => ["Amulet1"],
        "Belt" => ["Belt1"],
        "Helmet" => ["Helm1"],
        "Gloves" => ["Gloves1"],
        "Boots" => ["Boots1"],
        "Body Armour" => ["BodyArmour1"],
        "Shield" or "Buckler" or "Focus" or "Quiver" => ["Offhand1", "Offhand2"],
        "Wand" or "Staff" or "Warstaff" or "Sceptre" or "Bow" or "Crossbow" or "Spear" or "Flail" or "Talisman" or "Dagger" or "Claw" => ["Weapon1", "Weapon2"],
        "Jewel" => [],
        not null when itemClass.StartsWith("One Hand") || itemClass.StartsWith("Two Hand") => ["Weapon1", "Weapon2"],
        _ => null
    };

    public static bool IsWeaponSlot(string slotId) => slotId.StartsWith("Weapon") || slotId.StartsWith("Offhand");

    /// <summary>Best rating over all matching slots. Null if the item is out of the question for the build.</summary>
    /// <param name="classOfBase">Class of a base name, so that a mace does not pass for a sceptre.</param>
    public static Rating Rate(List<SlotWish> slots, ItemData item, int level, Func<string, string> classOfBase, double minShare = 0.3, GearWeights weights = null, BuildProfile profile = null)
    {
        if (item == null || SlotNames(item.ItemClass) is not { } slotIds) return null;
        level = Math.Max(level, item.RequiredLevel);
        var activeOnes = slots.Where(s => s.Slot.IsActive(level)).ToList();
        // What is explicitly recommended elsewhere is not bad here either
        var buildwide = activeOnes.SelectMany(s => s.Wishes.Where(w => w.Weight >= 2)).ToList();

        weights ??= GearWeights.Empty;
        profile ??= BuildProfile.Empty;
        var allTargets = activeOnes.SelectMany(s => s.Targets).ToList();
        foreach (var slotId in slotIds.Where(x => !IsWeaponSlot(x) && !x.StartsWith("Flask") && activeOnes.All(s => s.Slot.InventoryId != x)))
            activeOnes.Add(new SlotWish { Slot = new SlotEntry { InventoryId = slotId } });
        if ((profile.Known || weights.Live) && slotIds.Any(IsWeaponSlot) && !activeOnes.Any(s => slotIds.Contains(s.Slot.InventoryId)))
            activeOnes.Add(new SlotWish { Slot = new SlotEntry { InventoryId = slotIds[0] } });
        if (slotIds.Length == 0) return Evaluate(null, item, buildwide, minShare, weights, level, allTargets, profile);
        return activeOnes.Where(s => slotIds.Contains(s.Slot.InventoryId) && ClassFits(s))
            .Select(s => Evaluate(s, item, buildwide, minShare, weights, level, allTargets, profile)).OrderByDescending(x => x.Points).FirstOrDefault();

        bool ClassFits(SlotWish s) => NamesClass(s, item.ItemClass, classOfBase) || s.Slot.UniqueName != null && s.Slot.UniqueName == item.UniqueName;
    }

    private static bool NamesClass(SlotWish s, string itemClass, Func<string, string> classOfBase)
    {
        if (!IsWeaponSlot(s.Slot.InventoryId)) return true;
        var expected = s.Names.Append(s.Slot.UniqueName).Where(x => !string.IsNullOrEmpty(x)).Select(classOfBase).Where(x => x != null).ToHashSet();
        return expected.Count == 0 || expected.Contains(itemClass);
    }

    /// <summary>The hints that apply to this kind of item. What the guide says about a wand is no measure for the staff you use.</summary>
    public static List<SlotWish> ForClass(List<SlotWish> slots, string itemClass, Func<string, string> classOfBase) =>
        SlotNames(itemClass) is { } own && own.Any(IsWeaponSlot) ? slots.Where(s => !own.Contains(s.Slot.InventoryId) || NamesClass(s, itemClass, classOfBase)).ToList() : slots;

    /// <summary>Weapon and offhand types the build names at this level ("Rattling Sceptre" gives Sceptre).</summary>
    public static HashSet<string> ExpectedClasses(List<SlotWish> slots, int level, Func<string, string> classOfBase) => slots
        .Where(s => s.Slot.IsActive(level) && IsWeaponSlot(s.Slot.InventoryId))
        .SelectMany(s => s.Names.Append(s.Slot.UniqueName)).Where(x => !string.IsNullOrEmpty(x)).Select(classOfBase).Where(x => x != null).ToHashSet();

    /// <summary>What belongs on this slot: first what the build names, then what is worn, otherwise what fits the skills. Null: unknown.</summary>
    public static string ClassForSlot(List<SlotWish> slots, string slotId, int level, Func<string, string> classOfBase, string worn, BuildProfile profile)
    {
        if (!IsWeaponSlot(slotId))
            return slotId switch { "Helm1" => "Helmet", "BodyArmour1" => "Body Armour", "Ring1" or "Ring2" => "Ring", _ => slotId.TrimEnd('1') };
        bool Fits(string k) => SlotNames(k)?.Contains(slotId) == true;
        var named = slots.Where(s => s.Slot.InventoryId == slotId && s.Slot.IsActive(level)).SelectMany(s => s.Names.Append(s.Slot.UniqueName))
            .Where(x => !string.IsNullOrEmpty(x)).Select(classOfBase).Where(Fits).ToList();
        if (worn != null && Fits(worn) && (named.Count == 0 || named.Contains(worn))) return worn;
        if (named.Count > 0) return named[0];
        if (slotId.EndsWith('2')) return null; // second weapon set only if it is used
        var mainHand = slotId == "Weapon1";
        return profile.Minion >= 0.5 ? mainHand ? "Sceptre" : "Focus" : profile.Spell >= 0.5 ? mainHand ? "Wand" : "Focus" : null;
    }

    public static string ClassDisplay(string itemClass) => itemClass switch
    {
        "Sceptre" => L("Sceptre", "Zepter"), "Focus" => L("Focus", "Fokus"), "Staff" => L("Staff", "Stab"), "Warstaff" => L("Quarterstaff", "Kampfstab"),
        "Wand" => L("Wand", "Zauberstab"), "Bow" => L("Bow", "Bogen"), "Crossbow" => L("Crossbow", "Armbrust"), "Spear" => L("Spear", "Speer"),
        "Quiver" => L("Quiver", "Köcher"), "Shield" => L("Shield", "Schild"),
        _ => itemClass
    };

    private static Rating Evaluate(SlotWish slot, ItemData item, List<Wish> buildwide, double minShare, GearWeights weights, int level,
        List<(string Text, HashSet<string> Words, double Value)> allTargets, BuildProfile profile)
    {
        var b = new Rating
        {
            Item = item, Slot = slot,
            IsBuildUnique = !string.IsNullOrEmpty(item.UniqueName) && item.UniqueName.Equals(slot?.Slot.UniqueName, StringComparison.OrdinalIgnoreCase)
        };
        foreach (var raw in item.Mods)
        {
            var mod = Clean(raw);
            if (NegativeRegex().IsMatch(mod)) continue; // "-10% to Fire Resistance"
            var words = Words(mod);
            if (words.Count == 0) continue;
            var own = slot?.Wishes.Where(w => Fits(w, words)).MaxBy(w => w.Weight);
            var wish = own ?? buildwide.Where(w => Fits(w, words)).MaxBy(w => w.Weight);
            if (Values(mod, words, own, wish) is { } hits) b.Hits.Add(hits);
        }

        b.Hits = b.Hits.OrderByDescending(x => x.Points).ToList();
        b.Missing = slot?.Wishes.Where(w => w.Weight >= 2 && b.Hits.All(t => !Fits(w, Words(t.Mod)))).ToList() ?? [];
        if (slot != null && weights.BestFor(slot.Slot.InventoryId, level, item.ItemClass) is { } top && !b.Hits.Any(t => KindOf(Words(t.Mod)) == KindOf(top.Words) && (KindOf(top.Words) != ModKind.Exact || Words(t.Mod).SetEquals(top.Words))))
            b.Top = top;
        return b;

        Hit Values(string mod, HashSet<string> words, Wish own, Wish wish)
        {
            var number = Number(mod) ?? 1;
            var entry = weights.Find(mod, words, level, item.ItemClass);
            var measured = entry != null && entry.Full.Points > 0.05;
            // Measured on this character and found to bring nothing. Then neither guide nor profile can make it valuable
            var useless = weights.Live && entry != null && !measured;
            var weapon = SlotNames(item.ItemClass) is { Length: > 0 } pl && pl[0].StartsWith("Weapon");
            var fromProfile = measured || useless ? null : profile.Value(words, number, level, weapon, item);
            // Not in the hints, but measurement or profile show a clear benefit: counts too
            var benefit = measured ? (entry.Full * (number / entry.Value)).Points : fromProfile?.Points ?? 0;
            if (wish == null && benefit < 1.5 && !BaseMod(words)) return null;

            var goal = (slot == null ? null : GoalValue(slot.Targets, words)) ?? (own == null ? null : GoalValue(allTargets, words));
            var value = measured ? entry.Full * Math.Min(3, number / entry.Value) : fromProfile is { Points: > 0.05 } pw ? pw
                : useless || fromProfile != null ? new ModValue(0, 0, 0, wish == null ? 0 : 0.5, false) : GearWeights.Estimate(words, number, level, wish?.Weight ?? 2, goal);
            // Height of the roll: against the goal of the build, otherwise against a usual roll
            var height = goal is > 0 ? number / goal.Value : measured ? number / entry.Value : 1;
            var kind = KindOf(words);
            if (kind == ModKind.SkillLevel) return new Hit(mod, value, null, Math.Min(6, 3 + number), own == null, false);

            var full = height > 0 ? value.Points / height : value.Points; // Points for a roll at goal height
            // Defensive mods count at most once for the colour: several small values must never look like a key mod
            var isDefensive = kind is ModKind.Life or ModKind.EnergyShield or ModKind.Resistance;
            var weight = isDefensive ? 1 : value.Damage <= 0 && value.Other <= 0 && value.Survival > 0 ? Math.Clamp(full / 3.5, 0.3, 1) : value.Other == 0 ? Math.Clamp(full / 3.5, 1, 4) : Math.Clamp(full / 3.5, 0.5, 2);
            var tooLow = height < minShare;
            if (wish == null && value.Points < 1) return null;
            return new Hit(mod, value, goal, tooLow ? 0 : weight * Math.Clamp(height, 0.34, 1.25), own == null, tooLow);
        }

        // Life, resistances and energy shield help everyone, even if the guide does not mention them. Movement Speed on boots always counts
        bool BaseMod(HashSet<string> w) => item.ItemClass == "Boots" && w.SetEquals(["increased", "movement", "speed"]) ||
            slot != null && KindOf(w) is ModKind.Life or ModKind.Resistance or ModKind.EnergyShield;
    }

    // Goal value for exactly this mod, for resistances that of another element if need be.
    // The smallest counts: the larger one is often the fixed base value of the goal item ("Topaz Ring +25%")
    private static double? GoalValue(List<(string Text, HashSet<string> Words, double Value)> targets, HashSet<string> words)
    {
        var exact = targets.Where(z => z.Words.SetEquals(words)).Select(z => (double?)z.Value).Min();
        if (exact != null || KindOf(words) != ModKind.Resistance || words.Contains("all") || words.Contains("max")) return exact;
        return targets.Where(z => KindOf(z.Words) == ModKind.Resistance && !z.Words.Contains("all")).Select(z => (double?)z.Value).Min();
    }

    /// <summary>Rough comparison with the worn item. Only counts matching mods, not base values like armour or damage.</summary>
    public static bool SeemsBetter(Rating fresh, double worn) => fresh != null && fresh.Points >= 1 && fresh.Points > worn * 1.1 + 0.5;

    /// <summary>On the ground the mouse just passes over items. Only identified ones that fit get a hint there: by a matching mod, or because they measure better.</summary>
    /// <param name="gain">Measured points compared with the worn item. Null: not measured (yet)</param>
    public static bool HintOnGround(ItemData item, Rating rating, double? gain) => item is { Identified: true } && (rating is { Tier: > 0 } || gain > 0.5);

    #endregion

    [GeneratedRegex(@"\[([^\[\]|]+)(?:\|([^\[\]]+))?\]")] private static partial Regex BracketRegex();
    [GeneratedRegex(@"\([^()]*\)|\{[^{}]*\}")] private static partial Regex RoundBracketRegex();
    [GeneratedRegex(@"[a-z]+")] private static partial Regex WordsRegex();
    [GeneratedRegex(@"\d+(?:\.\d+)?")] private static partial Regex NumberRegex();
    [GeneratedRegex(@"\d+ to \d+")] private static partial Regex RangeRegex();
    [GeneratedRegex(@"^\d+\.\s+")] private static partial Regex NumberingRegex();
    [GeneratedRegex(@"^([+-]?\d|Minions (deal|have) \d|Allies .*\d|Adds \d)")] private static partial Regex ModLineRegex();
    [GeneratedRegex(@"\s*\((Str|Dex|Int)[^)]*\)$")] private static partial Regex BaseRegex();
    [GeneratedRegex(@"^(later|big upgrade later|use a |each tier|the most important)", RegexOptions.IgnoreCase)] private static partial Regex LaterRegex();
    [GeneratedRegex(@"^Grants Skill|Charm Slot|Modifier allowed|^Adds .* to Attacks$|_", RegexOptions.IgnoreCase)] private static partial Regex UnimportantRegex();
    [GeneratedRegex(@"^(.*\bincreased )(.+?) and (.+)$", RegexOptions.IgnoreCase)] private static partial Regex DoubleRegex();
    [GeneratedRegex(@"^\s*-\d")] private static partial Regex NegativeRegex();
}
