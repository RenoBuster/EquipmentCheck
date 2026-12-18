using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PluginShared;
using static PluginShared.Texts;

namespace EquipmentCheck;

/// <summary>Who searches and how. Attribute 0: unknown, then it is not filtered.</summary>
public record TradeOptions
{
    public string League = "Standard";
    public int Level = 1, Str, Dex, Int;
    public string SaleType = "securable"; // Instant buyout
    public int MaxPrice; // Upper limit of the wide search in Exalted Orbs, 0: any
    public int Budget; // Upper limit of the exact search, 0: any
    public int MorePercent = 15;
    public bool WithoutLogin;
    public int? FreeSpirit; // null: unknown
    public Resistances Resistance; // null: unknown or switched off, then all elements count the same
}

public record TradeMod(string Id, string Text, double Weight, double Typical, double Share);

public class TradeLink
{
    public string Url, Json, Title;
    public List<TradeMod> Mods = [];
    public double Minimum, Worn; // in percent of the ideal item
    public int Price; // Upper limit in Exalted Orbs, 0: none
    public List<string> Required = [];
}

/// <summary>
/// Builds links to the official trade site. Nothing is queried: the whole search is inside the link (gzip, then Base64),
/// the browser opens it like a search set up by hand.
///
/// Weights: what a mod brings to the build (the same rating as in the inventory), converted to an ideal item for your level.
/// A sum of 60 on the trade site therefore means: 60 % of what makes sense on this slot.
/// The site sorts by price. So the minimum decides: on top is the cheapest item that is clearly better than the worn one.
/// </summary>
public static class TradeSearch
{
    private const double Distance = 15; // a result must be at least this many percent of the ideal item better
    private const int MaxMods = 14; // a weighted search costs 54 + 4 per mod, 200 are allowed
    private const string SiteUrl = "https://www.pathofexile.com/trade2/search/poe2/";
    private const string ElementalId = "pseudo.pseudo_total_elemental_resistance", LifeId = "pseudo.pseudo_total_life";
    private static readonly string[] Elements = Resistances.Elemental;

    public static readonly (string Display, string Value)[] SaleTypes =
        [("Instant Buyout", "securable"), ("Instant Buyout and In Person", "available"), ("In Person (Online)", "online"), ("Any", "any")];

    /// <summary>Search for a better item for a slot. Wide: without a required mod and with a lower hurdle.</summary>
    /// <param name="target">The item the gear check measured for this slot, null if none. Its armour, evasion and shield have to come with the results</param>
    public static TradeLink ForSlot(string itemClass, List<SlotWish> slots, Func<string, string> classOfBase, GearWeights weights, BuildProfile profile,
        ItemData worn, TradeOptions o, bool wide, ItemData target = null)
    {
        if (TradeMods.From(itemClass) is not { } k) return null;
        var martial = IsMartialWeapon(itemClass) && profile.Attack >= 0.5;
        var dps = martial && worn != null && worn.ItemClass == itemClass ? Dps(worn, profile.ElementOnWeapon, true) : 0;
        var needsMoreDps = dps > 1;
        var without = o.Resistance?.Swap(worn, null);
        var all = Rated(k, itemClass, slots, classOfBase, weights, profile, worn, o, martial);

        var link = new TradeLink { Title = itemClass };
        var required = new List<JObject>();
        JObject closeGroup = null;
        var ideal = all.Where(x => !x.Mod.Special || IsWanted(slots, o.Level, x.Mod)).GroupBy(x => Family(x.Mod)).Select(g => g.MaxBy(x => x.Points)).GroupBy(x => x.Mod.Suffix).Sum(g => g.OrderByDescending(x => x.Points).Take(3).Sum(x => x.Points));
        if (ideal > 0)
        {
            foreach (var (mod, typical, points) in all)
            {
                var (id, text) = (mod.Id, mod.Text);
                // Which element is on the item does not matter. The pseudo values of the site also count the fixed value of the base
                if (without != null && Element(mod.Words) is { } element) (id, text) = (PseudoId(element), $"{Resistances.Name(element)} Resistance");
                else if (SingleElement(mod.Words)) (id, text) = (ElementalId, "total Elemental Resistance");
                else if (AllElements(mod.Words)) continue; // three times in the same pseudo value
                else if (GearLogic.KindOf(mod.Words) == ModKind.Life && !mod.Words.Contains("increased")) (id, text) = (LifeId, "total maximum Life");
                else if (Family(mod) == ShieldPercent) text = "increased Energy Shield";
                var fresh = new TradeMod(id, text, points / typical * 100 / ideal, typical, points / ideal * 100);
                var old = link.Mods.FindIndex(x => x.Id == id);
                if (old < 0) link.Mods.Add(fresh);
                else if (fresh.Weight > link.Mods[old].Weight) link.Mods[old] = fresh;
            }

            link.Mods = link.Mods.Where(x => x.Weight >= 0.001 && x.Share >= 2).OrderByDescending(x => x.Share).Take(MaxMods).ToList();
            link.Worn = worn == null ? 0 : WeightedSum(link.Mods, k, worn.Mods);
            var byRequired = 0.0;
            if (!wide)
                foreach (var x in all.Where(x => (!x.Mod.Special || IsWanted(slots, o.Level, x.Mod)) && IsRequired(x.Mod, x.Points / ideal, x.Points / x.Typical, itemClass)).OrderByDescending(x => x.Points).Take(1))
                {
                    var has = worn?.Mods.Where(m => GearWeights.PatternOf(m) == x.Mod.Pattern).Select(m => GearLogic.Number(m) ?? 0).DefaultIfEmpty().Max() ?? 0;
                    var min = GearLogic.KindOf(x.Mod.Words) == ModKind.SkillLevel ? Math.Max(1, has) : Math.Max(10, Math.Max(x.Typical - 5, has - 5));
                    required.Add(Filter(x.Mod.Id, "min", Math.Floor(min)));
                    link.Required.Add(x.Mod.Line(Math.Floor(min)));
                    byRequired = Math.Min(90, Math.Floor(min) * x.Points / x.Typical * 100 / ideal);
                }

            if (!wide && without != null)
            {
                (closeGroup, var points) = GapGroup(all, o.Resistance, without, required.Count > 0, link);
                byRequired = Math.Min(90, byRequired + points * 100 / ideal);
            }

            // The required mod alone must not be enough: the item has to bring a third of the rest as well
            var hurdle = byRequired + 0.33 * (100 - byRequired);
            // Exact: every result should be a clear win, even the cheapest. Hence a fixed distance to your own item instead of just a few percent
            link.Minimum = Math.Clamp(wide ? Math.Max(link.Worn, 15) : Math.Max(link.Worn + Math.Max(Distance, link.Worn * o.MorePercent / 100.0), hurdle), 1, 130);
            // On weapons the win already comes from the DPS. The rest only has to be kept, both together find almost nothing
            if (!wide && needsMoreDps) link.Minimum = Math.Clamp(Math.Max(link.Worn, Math.Max(byRequired, 15)), 1, 130);
        }

        var equipment = new JObject();
        var factor = wide ? 0.75 : 0.95;
        if (link.Mods.Any(x => x.Text.Contains("Energy Shield")) && worn != null && Shield(worn, true) is > 5 and var es)
        {
            equipment["es"] = new JObject { ["min"] = (int)(es * factor) };
            link.Required.Add($"Energy Shield {(int)(es * factor)}+");
        }

        // Spirit that auras and minions depend on must not be lost in the swap
        if (SpiritNeeded(worn, o) is > 0 and var spirit)
        {
            if (itemClass == "Sceptre") equipment["spirit"] = new JObject { ["min"] = 100 + spirit };
            else if (k.Mods.FirstOrDefault(m => m.Words.SetEquals(["spirit"])) is { } mod) required.Add(Filter(mod.Id, "min", spirit));
            link.Required.Add(L($"Spirit {spirit}+ (your auras need it)", $"Spirit {spirit}+ (brauchen deine Auren)"));
        }

        // A little more than on the old item: its runes are lost in the swap, the purchase should still be a win.
        // Keep armour and evasion if the character lives off them. Even for early mappers that is a noticeable part
        if (profile.Defences is { } defences && worn != null && Defences.IsArmourPiece(itemClass) && Defences.Total(worn, true) is var (ar, ev, _))
            foreach (var (name, value, text, relies) in new[] { ("ar", ar, "Armour", defences.Armour > 800 && defences.Armour >= defences.Evasion * 0.6), ("ev", ev, "Evasion", defences.Evasion > 800 && defences.Evasion >= defences.Armour * 0.6) })
                if (relies && value > 20)
                {
                    equipment[name] = new JObject { ["min"] = (int)(value * (wide ? 0.7 : 1)) };
                    link.Required.Add($"{text} {(int)(value * (wide ? 0.7 : 1))}+");
                }

        // What the gear check measured has to come out of the search: much of its gain is the base value. Without this, "% increased
        // Armour and Energy Shield" on a weak base sorts as high as on a strong one. Values at full quality, as the site filters them
        if (target != null && profile.Defences is { } d && Defences.IsArmourPiece(itemClass) && Defences.Total(target) is var (ta, tv, ts))
        {
            var whole = d.Part(ta, tv, ts);
            foreach (var (name, value, text, part) in new[] { ("ar", ta, "Armour", ta * d.PerArmour), ("ev", tv, "Evasion", tv * d.PerEvasion), ("es", ts, "Energy Shield", ts * d.PerShield) })
            {
                var min = (int)(value * (wide ? 0.7 : 0.9));
                if (value < 20 || part < 0.3 * whole || equipment[name]?["min"] is { } before && (int)before >= min) continue;
                equipment[name] = new JObject { ["min"] = min };
                link.Required.RemoveAll(r => r.StartsWith(text + " "));
                link.Required.Add($"{text} {min}+");
            }
        }

        if (needsMoreDps)
        {
            // Physical builds search for physical DPS: lots of fire or lightning on the weapon looks strong but is worth only half to them
            var kind = profile.ElementOnWeapon < 0.8 ? "pdps" : "dps";
            var min = (int)(dps * (wide ? 1 : 1 + Math.Max(10, o.MorePercent) / 100.0));
            equipment[kind] = new JObject { ["min"] = min };
            link.Required.Add(kind == "pdps" ? $"Physical DPS {min}+" : $"DPS {min}+");
        }

        if (link.Mods.Count == 0 && equipment.Count == 0) return null;
        link.Price = wide ? o.MaxPrice : o.Budget;
        var query = BaseQuery(k.Category, "nonunique", o with { MaxPrice = link.Price });
        var filter = (JObject)query["filters"];
        if (equipment.Count > 0) filter["equipment_filters"] = new JObject { ["filters"] = equipment };

        // What can be worn. Attributes only for armour and weapons: rings without a requirement would otherwise drop out entirely
        var requirement = new JObject { ["lvl"] = new JObject { ["max"] = o.Level } };
        if (k.Category.StartsWith("armour") && itemClass != "Quiver" || k.Category.StartsWith("weapon"))
            foreach (var (name, value) in new[] { ("str", o.Str), ("dex", o.Dex), ("int", o.Int) })
                if (value > 0) requirement[name] = new JObject { ["max"] = value };
        filter["req_filters"] = new JObject { ["filters"] = requirement };

        var groups = new JArray();
        if (link.Mods.Count > 0)
            groups.Add(o.WithoutLogin
                ? Group("count", Math.Min(link.Mods.Count, wide ? 2 : 3), link.Mods.Take(6).Select(x => Filter(x.Id, "min", Math.Max(1, Math.Floor(x.Typical * 0.6)))))
                : Group("weight", Math.Round(link.Minimum, 1), link.Mods.Select(x => Filter(x.Id, "weight", Math.Round(x.Weight, 3)))));
        if (closeGroup != null) groups.Add(closeGroup);
        if (required.Count > 0 || groups.Count == 0) groups.Add(new JObject { ["type"] = "and", ["filters"] = new JArray(required) });
        query["stats"] = groups;
        return Done(link, query, o);
    }

    /// <summary>How much Spirit a new item must give at least so that nothing runs out. For sceptres without the fixed base value of 100.</summary>
    public static int SpiritNeeded(ItemData worn, TradeOptions o)
    {
        if (worn == null || o.FreeSpirit is not { } free) return 0;
        var sceptre = worn.ItemClass == "Sceptre";
        var gives = worn.Mods.Select(GearLogic.Clean).Where(m => GearLogic.Words(m) is var w && (w.SetEquals(["spirit"]) || sceptre && w.SetEquals(["increased", "spirit"]))).Sum(m => GearLogic.Number(m) ?? 0);
        return (int)Math.Max(0, Math.Ceiling(gives - free));
    }

    /// <summary>Does the build name this mod itself? Then it belongs to the goal, even if it only exists on special items.</summary>
    public static bool IsWanted(List<SlotWish> slots, int level, TradeMods.Mod mod) => slots.Any(s => s.Slot.IsActive(level) && s.Wishes.Any(w => GearLogic.Fits(w, mod.Words)));

    /// <summary>All mods that are possible on this class and help the build, with their value at a good roll for the level.</summary>
    /// <param name="withoutWeaponDamage">Leave out damage and speed of the weapon if they already count through the DPS.</param>
    public static List<(TradeMods.Mod Mod, double Typical, double Points)> Rated(TradeMods.ItemClass k, string itemClass, List<SlotWish> slots, Func<string, string> classOfBase,
        GearWeights weights, BuildProfile profile, ItemData worn, TradeOptions o, bool withoutWeaponDamage)
    {
        slots = GearLogic.ForClass(slots, itemClass, classOfBase);
        // A single minion skill on the side does not make a minion build
        var noMinions = !weights.Live && profile.Known && profile.Minion < 0.3 && !slots.Any(s => s.Slot.IsActive(o.Level) && s.Wishes.Any(w => w.Words.Contains("minion")));
        var all = new List<(TradeMods.Mod Mod, double Typical, double Points)>();
        foreach (var m in k.Mods)
        {
            if (withoutWeaponDamage && IsWeaponDamage(m.Words)) continue;
            if (noMinions && m.Words.Contains("minion")) continue;
            if (m.Typical(o.Level) is not (> 0 and var value)) continue;
            var points = GearLogic.Rate(slots, new ItemData(itemClass, "", "", 0, [m.Line(value)]), o.Level, classOfBase, 0, weights, profile)?.Points ?? 0;
            if (points > 0.3) all.Add((m, value, points));
        }

        // What the character lacks without the worn item. The new one should close gaps and not open any
        return o.Resistance?.Swap(worn, null) is { } without ? WithGaps(all, without) : all;
    }

    /// <summary>
    /// Weigh resistances anew: what does the roll really bring to this character? Covered elements count nothing,
    /// and of a roll larger than the gap only the part that helps counts.
    /// </summary>
    private static List<(TradeMods.Mod Mod, double Typical, double Points)> WithGaps(List<(TradeMods.Mod Mod, double Typical, double Points)> all, Resistances without)
    {
        var perPercent = new Dictionary<string, double>();
        var fresh = new List<(TradeMods.Mod Mod, double Typical, double Points)>();
        foreach (var x in all)
        {
            if (Element(x.Mod.Words) is not { } e)
            {
                fresh.Add(x);
                continue;
            }

            var points = 0.5 * without.Survival(e, x.Typical);
            perPercent[e] = points / x.Typical;
            if (points > 0) fresh.Add(x with { Points = points });
        }

        // "+10% to all Elemental Resistances" is worth as much as 10 % on every element that is still missing
        for (var i = fresh.Count - 1; i >= 0; i--)
            if (AllElements(fresh[i].Mod.Words) && perPercent.Count > 0) fresh[i] = fresh[i] with { Points = fresh[i].Typical * Elements.Sum(e => perPercent.GetValueOrDefault(e)) };
        return fresh.Where(x => x.Points > 0).ToList();
    }

    /// <summary>At least one missing element must be on the item properly, with three gaps and no other required mod two.</summary>
    private static (JObject Group, double Points) GapGroup(List<(TradeMods.Mod Mod, double Typical, double Points)> all, Resistances now, Resistances without, bool otherRequiredMod, TradeLink link)
    {
        var missing = all.Where(x => Element(x.Mod.Words) is { } e && e != "chaos" && without.Gap(e) >= 5)
            .Select(x => (Element: Element(x.Mod.Words), Min: Math.Max(3, Math.Floor(Math.Min(without.Gap(Element(x.Mod.Words)), x.Typical * 0.7))), PerPercent: x.Points / x.Typical)).DistinctBy(x => x.Element).ToList();
        if (missing.Count == 0) return (null, 0);
        // What the old item covers today must not be torn open: the new one has to bring at least as many elements
        var covered = missing.Count(x => now.Gap(x.Element) < 5 && without.Gap(x.Element) >= 10);
        var count = Math.Max(covered, missing.Count == 3 && !otherRequiredMod ? 2 : 1);
        var list = string.Join(", ", missing.Select(x => $"{Resistances.Name(x.Element)} {x.Min}+"));
        link.Required.Add(missing.Count == 1 ? $"{Resistances.Name(missing[0].Element)} Resistance {missing[0].Min}+" : L($"{count} of these resistances: ", $"{count} dieser Widerstände: ") + list);
        return (Group("count", count, missing.Select(x => Filter(PseudoId(x.Element), "min", x.Min))), missing.Select(x => x.Min * x.PerPercent).OrderDescending().Take(count).Sum());
    }

    /// <summary>How much of today's gaps a usual item on this slot could close, more than the worn one. At most three elements.</summary>
    public static Dictionary<string, int> Closable(string itemClass, ItemData worn, TradeOptions o)
    {
        if (o.Resistance is not { } w || TradeMods.From(itemClass) is not { } k) return [];
        var has = Resistances.On(worn?.Mods);
        return k.Mods.Where(m => SingleElement(m.Words)).Select(m => (Element: Element(m.Words), Value: m.Typical(o.Level))).DistinctBy(x => x.Element)
            .Select(x => (x.Element, Gain: (int)Math.Min(w.Gap(x.Element), x.Value - has[x.Element]))).Where(x => x.Gain > 0).ToDictionary(x => x.Element, x => x.Gain);
    }

    /// <param name="baseType">Null: look it up</param>
    public static TradeLink ForUnique(string name, TradeOptions o, bool wearableOnly, string baseType = null)
    {
        var query = BaseQuery(null, "unique", o);
        query["name"] = name;
        if ((baseType ?? TradeMods.BaseOf(name)) is { } type) query["type"] = type;
        if (wearableOnly) ((JObject)query["filters"])["req_filters"] = new JObject { ["filters"] = new JObject { ["lvl"] = new JObject { ["max"] = o.Level } } };
        query["stats"] = new JArray(Group("and", null, []));
        return Done(new TradeLink { Title = name }, query, o);
    }

    /// <summary>Check the price: what do items cost that are similarly good in the sought-after mods?</summary>
    public static TradeLink Similar(ItemData item, TradeEstimate estimate, TradeOptions o)
    {
        if (!string.IsNullOrEmpty(item.UniqueName)) return ForUnique(item.UniqueName, o, false);
        if (TradeMods.From(item.ItemClass) is not { } k) return null;
        var query = BaseQuery(k.Category, "nonunique", o with { MaxPrice = 0 });
        var link = new TradeLink { Title = item.Name };
        var filter = new List<JObject>();
        var elemental = item.Mods.Select(GearLogic.Clean).Sum(Elemental);
        if (elemental >= 10) Fresh(ElementalId, "total Elemental Resistance", elemental);
        foreach (var t in estimate.Parts.Where(t => !SingleElement(t.Mod.Words) && !AllElements(t.Mod.Words)).OrderByDescending(t => t.Points).Take(5 - filter.Count))
            if (GearLogic.KindOf(t.Mod.Words) == ModKind.Life && !t.Mod.Words.Contains("increased")) Fresh(LifeId, "total maximum Life", t.Value);
            else Fresh(t.Mod.Id, t.Mod.Text, t.Value);

        var equipment = new JObject();
        if (Shield(item, true) is > 20 and var es) equipment["es"] = new JObject { ["min"] = (int)(es * 0.9) };
        if (IsMartialWeapon(item.ItemClass) && Dps(item, 1, true) is > 10 and var dps) equipment["dps"] = new JObject { ["min"] = (int)(dps * 0.9) };
        if (equipment.Count > 0) ((JObject)query["filters"])["equipment_filters"] = new JObject { ["filters"] = equipment };
        if (filter.Count == 0 && equipment.Count == 0) return null;
        // One may be missing, otherwise nothing comparable is ever found with many mods
        query["stats"] = new JArray(Group("count", filter.Count <= 2 ? filter.Count : filter.Count - 1, filter));
        return Done(link, query, o);

        void Fresh(string id, string text, double value)
        {
            var min = value < 5 ? Math.Floor(value) : Math.Floor(value * 0.85);
            filter.Add(Filter(id, "min", min));
            link.Required.Add($"{Short(text)} {min}+");
        }
    }

    /// <summary>"+#% to Chaos Resistance" gives "Chaos Resistance".</summary>
    public static string Short(string text)
    {
        text = text.TrimStart('+');
        if (text.StartsWith('#')) text = text.TrimStart('#', '%', ' ');
        return (text.StartsWith("to ") ? text[3..] : text).Replace("# to # ", "").Replace("+#% to ", "").Replace("+#% ", "").Replace("#% ", "").Replace("# ", "");
    }

    /// <summary>What can be spent on a single item at this level without saving for long. In Exalted Orbs.</summary>
    public static int TypicalBudget(int level) => level switch { <= 30 => 2, <= 50 => 5, <= 65 => 10, <= 75 => 20, <= 85 => 40, _ => 80 };

    #region Building blocks

    private static JObject BaseQuery(string category, string rarity, TradeOptions o)
    {
        var type = new JObject { ["rarity"] = new JObject { ["option"] = rarity } };
        if (category != null) type["category"] = new JObject { ["option"] = category };
        var filter = new JObject { ["type_filters"] = new JObject { ["filters"] = type } };
        if (o.MaxPrice > 0) filter["trade_filters"] = new JObject { ["filters"] = new JObject { ["price"] = new JObject { ["max"] = o.MaxPrice } } };
        return new JObject { ["status"] = new JObject { ["option"] = o.SaleType }, ["filters"] = filter };
    }

    private static JObject Group(string kind, double? min, IEnumerable<JObject> filter)
    {
        var g = new JObject { ["type"] = kind, ["filters"] = new JArray(filter) };
        if (min is { } m) g["value"] = new JObject { ["min"] = m };
        return g;
    }

    private static JObject Filter(string id, string kind, double value) => new() { ["id"] = id, ["value"] = new JObject { [kind] = value } };

    private static TradeLink Done(TradeLink link, JObject query, TradeOptions o)
    {
        link.Json = query.ToString(Formatting.None);
        link.Url = SiteUrl + Uri.EscapeDataString(o.League) + "/" + Pack(link.Json);
        return link;
    }

    public static string Pack(string json)
    {
        using var output = new MemoryStream();
        using (var zip = new GZipStream(output, CompressionLevel.SmallestSize)) zip.Write(Encoding.UTF8.GetBytes(json));
        return Convert.ToBase64String(output.ToArray()).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    public static string Unpack(string id)
    {
        var b64 = id.Replace('-', '+').Replace('_', '/');
        using var zip = new GZipStream(new MemoryStream(Convert.FromBase64String(b64.PadRight((b64.Length + 3) / 4 * 4, '='))), CompressionMode.Decompress);
        using var reader = new StreamReader(zip, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    // Without these mods the search is hardly worth it: skill levels if they decide the slot, and movement speed on boots
    private static bool IsRequired(TradeMods.Mod m, double share, double perTier, string itemClass) =>
        GearLogic.KindOf(m.Words) == ModKind.SkillLevel ? share >= 0.25 && perTier >= 5 : itemClass == "Boots" && m.Words.SetEquals(["increased", "movement", "speed"]);

    private const string ShieldPercent = "es%";

    // "% Armour and Energy Shield", "% Evasion and Energy Shield" etc. depend on the base, an item has only one of them
    public static string Family(TradeMods.Mod m) => GearLogic.KindOf(m.Words) == ModKind.EnergyShield && m.Words.Contains("increased") ? ShieldPercent : m.Id;

    private static bool SingleElement(HashSet<string> w) => w.Count == 2 && w.Contains("resistance") && Elements.Any(w.Contains);

    public static bool AllElements(HashSet<string> w) => w.SetEquals(["all", "elemental", "resistance"]);

    /// <summary>"fire" for "+#% to Fire Resistance", also chaos. Null if it is not a single resistance of your own.</summary>
    public static string Element(HashSet<string> w) => w.Count == 2 && w.Contains("resistance") ? Resistances.All.FirstOrDefault(w.Contains) : null;

    private static string PseudoId(string element) => $"pseudo.pseudo_total_{element}_resistance";

    private static double Elemental(string mod)
    {
        var w = GearLogic.Words(mod);
        if (w.Contains("max") || !w.Contains("resistance") || !w.IsSubsetOf(["resistance", "fire", "cold", "lightning", "all", "elemental"])) return 0;
        return (GearLogic.Number(mod) ?? 0) * (w.Contains("all") ? 3 : Elements.Count(w.Contains));
    }

    /// <summary>How many points the trade site would calculate for the worn item.</summary>
    private static double WeightedSum(List<TradeMod> mods, TradeMods.ItemClass k, List<string> lines)
    {
        var sum = 0.0;
        foreach (var line in lines.Select(GearLogic.Clean))
        {
            var single = mods.Any(x => x.Id.StartsWith("pseudo.pseudo_total_") && Resistances.All.Any(e => x.Id == PseudoId(e)));
            if (single && Resistances.On([line]) is var onItem && onItem.Values.Any(v => v != 0)) sum += onItem.Sum(x => x.Value * (mods.FirstOrDefault(m => m.Id == PseudoId(x.Key))?.Weight ?? 0));
            else if (Elemental(line) is > 0 and var e) sum += e * (mods.FirstOrDefault(x => x.Id == ElementalId)?.Weight ?? 0);
            else if (GearLogic.KindOf(GearLogic.Words(line)) == ModKind.Life && !line.Contains('%')) sum += (GearLogic.Number(line) ?? 0) * (mods.FirstOrDefault(x => x.Id == LifeId)?.Weight ?? 0);
            else if (k.Find(line) is { } m) sum += (GearLogic.Number(line) ?? 0) * (mods.FirstOrDefault(x => x.Id == m.Id)?.Weight ?? 0);
        }

        return sum;
    }

    public static bool IsMartialWeapon(string itemClass) => GearLogic.SlotNames(itemClass) is { Length: > 0 } p && p[0].StartsWith("Weapon") && itemClass is not ("Wand" or "Staff" or "Sceptre");

    public static bool IsWeaponDamage(HashSet<string> w) => w.Contains("add") && w.Contains("damage") && !w.Contains("attack") ||
        w.SetEquals(["increased", "physical", "damage"]) || w.SetEquals(["increased", "attack", "speed"]);

    /// <summary>Energy shield of an armour piece including its own mods, at full quality as on the trade site.</summary>
    public static double Shield(ItemData item, bool withRunes = false)
    {
        if (item.ShieldBase <= 0) return 0;
        double flat = 0, percent = 0;
        foreach (var mod in (withRunes ? item.Mods.Concat(item.Runes) : item.Mods).Select(GearLogic.Clean))
        {
            var w = GearLogic.Words(mod);
            if (GearLogic.KindOf(w) != ModKind.EnergyShield) continue;
            if (w.Contains("increased")) percent += GearLogic.Number(mod) ?? 0;
            else flat += GearLogic.Number(mod) ?? 0;
        }

        return (item.ShieldBase + flat) * (1 + percent / 100) * 1.2;
    }

    /// <param name="element">What a point of elemental damage is worth compared to physical, see BuildProfile.ElementOnWeapon</param>
    public static double Dps(ItemData item, double element = 1, bool withRunes = false) => DpsParts(item, withRunes) is var (phys, ele) ? phys + ele * element : 0;

    private static (double Phys, double Element) DpsParts(ItemData item, bool withRunes)
    {
        if (item.DamageMax <= 0 || item.AttackMs < 100) return (0, 0);
        double phys = (item.DamageMin + item.DamageMax) / 2, element = 0, percent = 0, speed = 0;
        foreach (var mod in (withRunes ? item.Mods.Concat(item.Runes) : item.Mods).Select(GearLogic.Clean))
        {
            var w = GearLogic.Words(mod);
            var value = GearLogic.Number(mod) ?? 0;
            if (w.Contains("add") && w.Contains("damage") && !w.Contains("attack"))
            {
                if (w.Contains("physical")) phys += value;
                else element += value;
            }
            else if (w.SetEquals(["increased", "physical", "damage"])) percent += value;
            else if (w.SetEquals(["increased", "attack", "speed"])) speed += value;
        }

        var perSecond = 1000.0 / item.AttackMs * (1 + speed / 100);
        return (phys * (1 + percent / 100) * 1.2 * perSecond, element * perSecond);
    }

    #endregion
}
