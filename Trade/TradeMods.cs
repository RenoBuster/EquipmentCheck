using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using PluginShared;

namespace EquipmentCheck;

/// <summary>
/// Which mods exist per gear class, how high they roll at which level and what they are called on the trade site.
/// Source: game data from PathOfBuilding-PoE2, generated with tools/export_trade_mods.py.
/// </summary>
public static class TradeMods
{
    /// <param name="Id">Id on the trade site, e.g. explicit.stat_3299347043</param>
    /// <param name="Text">"+# to maximum Life"</param>
    /// <param name="Tiers">Level of the mod and average roll, ascending</param>
    /// <param name="Special">Only exists on special items (Genesis tree). Such an item can be bought, but hardly found.</param>
    public record Mod(string Id, string Text, bool Suffix, (int Level, double Value)[] Tiers, bool Special = false)
    {
        public string Pattern { get; } = GearWeights.PatternOf(Text);
        public HashSet<string> Words { get; } = GearLogic.Words(Text);
        public double BestValue => Tiers[^1].Value;

        /// <summary>A good but not perfect roll that can be worn at this level. 0: the mod does not exist there yet.</summary>
        public double Typical(int level)
        {
            // A mod raises the requirement of the item to 80 % of its own level
            var n = Tiers.Count(s => (int)(s.Level * 0.8) <= level);
            return n == 0 ? 0 : Tiers[Math.Max(0, n >= 3 ? n - 2 : n - 1)].Value;
        }

        public double Highest(int level) => Tiers.Where(s => (int)(s.Level * 0.8) <= level).Select(s => s.Value).DefaultIfEmpty().Max();

        /// <summary>Line as it would appear on an item.</summary>
        public string Line(double value) => Text.Replace("#", Math.Round(value, 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>A base type that is the best of its kind at its level.</summary>
    public record BaseType(int Level, string Name, int Armour, int Evasion, int Shield, int Min, int Max, int Ms);

    public record ItemClass(string Category, List<Mod> Mods, List<BaseType> Bases)
    {
        /// <summary>Per kind (armour, evasion, hybrids ...) the best base that can be worn at this level.</summary>
        public IEnumerable<BaseType> BestBases(int level) => Bases.Where(b => b.Level <= level).GroupBy(b => (b.Armour > 0, b.Evasion > 0, b.Shield > 0)).Select(g => g.MaxBy(b => b.Level));

        public Mod Find(string modLine)
        {
            var pattern = GearWeights.PatternOf(modLine);
            return Mods.FirstOrDefault(m => m.Pattern == pattern);
        }
    }

    private class Data
    {
        [JsonProperty("stats")] public List<string[]> Stats = [];
        [JsonProperty("classes")] public Dictionary<string, RawClass> Classes = [];
        [JsonProperty("bases")] public Dictionary<string, List<object[]>> Bases = [];
        [JsonProperty("uniques")] public Dictionary<string, string> Uniques = [];
        [JsonProperty("runes")] public Dictionary<string, Dictionary<string, List<string>>> Runes = [];
    }

    private class RawClass
    {
        [JsonProperty("k")] public string Category = "";
        [JsonProperty("m")] public List<object[]> Mods = [];
    }

    private static readonly Lazy<(Dictionary<string, ItemClass> Classes, Dictionary<string, string> Uniques, Dictionary<string, Dictionary<string, List<string>>> Runes)> Table = new(Load);

    public static IReadOnlyDictionary<string, ItemClass> All => Table.Value.Classes;

    private static readonly Lazy<List<HashSet<string>>> AllPatterns = new(() => All.Values.SelectMany(c => c.Mods).DistinctBy(m => m.Pattern).Select(m => m.Words).ToList());
    /// <summary>The words of every mod that exists on gear.</summary>
    public static IReadOnlyList<HashSet<string>> Patterns => AllPatterns.Value;

    public static ItemClass From(string itemClass) => itemClass == null ? null : Table.Value.Classes.GetValueOrDefault(itemClass);

    /// <summary>Base of a unique ("Goldrim" gives "Felt Cap"). Null if unknown.</summary>
    public static string BaseOf(string unique) => unique == null ? null : Table.Value.Uniques.GetValueOrDefault(unique);

    /// <summary>What a socketed rune changes on the base values of the item, e.g. "18% increased Physical Damage". Empty if it changes nothing there.</summary>
    public static IEnumerable<string> FromRune(string runeName, string itemClass)
    {
        if (runeName == null || itemClass == null || Table.Value.Runes.GetValueOrDefault(runeName) is not { } slotIds) return [];
        var kind = From(itemClass)?.Category.Split('.')[0];
        var slotId = itemClass == "Warstaff" ? "quarterstaff" : itemClass.ToLowerInvariant();
        // Wands and sceptres take the same rune but get something else from it
        if (itemClass is "Wand" or "Staff" or "Sceptre") kind = null;
        return slotIds.Where(x => x.Key == slotId || x.Key == kind).SelectMany(x => x.Value);
    }

    private static (Dictionary<string, ItemClass>, Dictionary<string, string>, Dictionary<string, Dictionary<string, List<string>>>) Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("trade-mods.json");
        if (stream == null) return ([], [], []);
        using var reader = new StreamReader(stream);
        var data = JsonConvert.DeserializeObject<Data>(reader.ReadToEnd()) ?? new Data();
        var classes = data.Classes.ToDictionary(x => x.Key, x => new ItemClass(x.Value.Category, x.Value.Mods.Select(m =>
        {
            var stat = data.Stats[Convert.ToInt32(m[0])];
            var tiers = ((Newtonsoft.Json.Linq.JArray)m[2]).Select(s => ((int)s[0], (double)s[1])).ToArray();
            return new Mod("explicit.stat_" + stat[0], stat[1], (string)m[1] == "S", tiers, m.Length > 3);
        }).ToList(), (data.Bases.GetValueOrDefault(x.Key) ?? []).Select(b =>
        {
            int Number(int i) => Convert.ToInt32(b[i]);
            return new BaseType(Number(0), (string)b[1], Number(2), Number(3), Number(4), Number(5), Number(6), Number(7));
        }).ToList()));
        return (classes, new Dictionary<string, string>(data.Uniques, StringComparer.OrdinalIgnoreCase), new(data.Runes, StringComparer.OrdinalIgnoreCase));
    }
}
