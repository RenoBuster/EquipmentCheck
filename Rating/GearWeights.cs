using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using PluginShared;

namespace EquipmentCheck;

/// <summary>
/// What a mod brings, in percent: more damage, more survival of the character, tougher minions.
/// Other: wanted but not measurable (e.g. Movement Speed), estimated in the same points.
/// </summary>
public readonly record struct ModValue(double Damage, double Survival, double Toughness, double Other, bool Measured)
{
    /// <summary>Formula of Path of Building's item search: damage in full, survival half. Minions that live longer, a quarter.</summary>
    public double Points => Damage + 0.5 * Survival + 0.25 * Toughness + Other;

    public static ModValue operator *(ModValue w, double f) => new(w.Damage * f, w.Survival * f, w.Toughness * f, w.Other * f, w.Measured);
}

/// <summary>Optional measured values for a build. If the file is missing, values are estimated.</summary>
public partial class GearWeights
{
    public class Entry
    {
        [JsonProperty("t")] public string Text;
        [JsonProperty("v")] public double Value; // Height of the measured roll
        [JsonProperty("d")] public double Damage;
        [JsonProperty("e")] public double Survival;
        [JsonProperty("m")] public double Toughness;
        [JsonProperty("o")] public List<string> Places = [];
        [JsonIgnore] public HashSet<string> Words;
        [JsonIgnore] public string Pattern;
        [JsonIgnore] public ModValue Full => new(Damage, Survival, Toughness, 0, true);
    }

    public class Section
    {
        [JsonProperty("from")] public int From;
        [JsonProperty("to")] public int To;
        [JsonProperty("mods")] public List<Entry> Mods = [];
    }

    [JsonProperty("build")] public string Build;
    [JsonProperty("date")] public string State;
    [JsonProperty("sections")] public List<Section> Sections = [];

    public static readonly GearWeights Empty = new();
    public bool Measured => Sections.Count > 0;

    /// <summary>Measured on this very character while playing, not read from a file. Then zero means: brings nothing, whatever the guide says.</summary>
    [JsonIgnore] public bool Live { get; private init; }

    /// <summary>Weights from measurements on the own character. Places are item classes here.</summary>
    public static GearWeights Measurement(IEnumerable<Entry> entries)
    {
        var g = new GearWeights { Live = true, Build = "your character", State = "just now", Sections = [new Section { From = 0, To = 100, Mods = entries.ToList() }] };
        g.Prepare();
        return g;
    }

    /// <summary>"Vaal Guard Battery.json" also applies to "Vaal Guard Battery TEST". The longest matching name wins.</summary>
    public static GearWeights Load(string folder, string build)
    {
        if (string.IsNullOrEmpty(build) || !Directory.Exists(folder)) return Empty;
        var file = Directory.EnumerateFiles(folder, "*.json").Where(x => build.StartsWith(Path.GetFileNameWithoutExtension(x), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => Path.GetFileName(x).Length).FirstOrDefault();
        return file == null ? Empty : Parse(File.ReadAllText(file));
    }

    public static GearWeights Parse(string json)
    {
        var g = JsonConvert.DeserializeObject<GearWeights>(json) ?? Empty;
        g.Prepare();
        return g;
    }

    private void Prepare()
    {
        foreach (var e in Sections.SelectMany(x => x.Mods))
        {
            e.Words = GearLogic.Words(e.Text);
            e.Pattern = PatternOf(e.Text);
        }
    }

    private Section For(int level) => Sections.FirstOrDefault(x => level >= x.From && level <= x.To);

    /// <summary>Measured entry for a mod. Null: not measured.</summary>
    public Entry Find(string mod, HashSet<string> words, int level, string itemClass)
    {
        if (For(level) is not { } a) return null;
        var kind = GearLogic.KindOf(words);
        if (Live)
        {
            var same = PatternOf(mod);
            var here = a.Mods.Where(x => x.Places.Contains(itemClass)).ToList();
            return here.FirstOrDefault(x => x.Pattern == same) ?? (kind != ModKind.SkillLevel ? null
                : here.Concat(a.Mods).Where(x => GearLogic.KindOf(x.Words) == ModKind.SkillLevel && words.IsSubsetOf(x.Words)).MaxBy(x => x.Full.Points / x.Value));
        }

        // Measurements are taken against the bottleneck, so one element is high and the others are at zero.
        // Which one you lack depends on the rest of your gear: all count like the most important one.
        if (kind == ModKind.Resistance && !words.Contains("all") && !words.Contains("elemental") && !words.Contains("max"))
            return a.Mods.Where(x => GearLogic.KindOf(x.Words) == ModKind.Resistance && !x.Words.Contains("all") && x.Words.Count == 2).MaxBy(x => x.Full.Points);

        var pattern = PatternOf(mod);
        if (a.Mods.FirstOrDefault(x => x.Pattern == pattern) is { } exact) return exact;
        // "+1 to Level of all Skills" helps all skills, so the measured ones too
        if (kind == ModKind.SkillLevel) return a.Mods.Where(x => GearLogic.KindOf(x.Words) == ModKind.SkillLevel && words.IsSubsetOf(x.Words)).MaxBy(x => x.Full.Points);
        return a.Mods.Where(x => x.Words.SetEquals(words)).MaxBy(x => x.Full.Points);
    }

    /// <summary>The most valuable mod that can exist on this slot.</summary>
    public Entry BestFor(string inventoryId, int level, string itemClass) => (Live ? itemClass : Place(inventoryId)) is { } place
        ? For(level)?.Mods.Where(x => x.Places.Contains(place) && x.Full.Points >= 5).MaxBy(x => x.Full.Points) : null;

    private static string Place(string inventoryId) => inventoryId switch
    {
        "Weapon1" or "Weapon2" => "Weapon 1", "Offhand1" or "Offhand2" => "Weapon 2", "BodyArmour1" => "Body Armour", "Helm1" => "Helmet",
        "Amulet1" => "Amulet", "Ring1" or "Ring2" => "Ring 1", "Belt1" => "Belt", "Gloves1" => "Gloves", "Boots1" => "Boots", _ => null
    };

    /// <summary>"+14% to [Resistances|Fire Resistance]" and "+#% to Fire Resistance" give the same.</summary>
    public static string PatternOf(string mod) =>
        WhitespaceRegex().Replace(Numbers().Replace(GearLogic.Clean(mod).ToLowerInvariant(), "#"), " ").TrimStart('+').Trim();

    #region Estimate

    private static readonly HashSet<string> Comfort = ["rarity", "stun", "threshold", "thorn", "regeneration", "regenerate", "killed", "flask", "charm", "radiu", "radius", "requirement", "duration", "glory", "recovery", "mana"];

    // Usual height of a decent roll by level, from the measured builds
    private static readonly (int Level, double Life, double Shield, double ShieldPercent, double Resistance)[] Typical =
        [(1, 10, 8, 15, 6), (13, 15, 14, 21, 8), (42, 70, 33, 35, 18), (64, 130, 54, 74, 28), (82, 212, 77, 86, 38)];

    private static double TypicalRoll(int level, Func<(int, double, double, double, double), double> what)
    {
        for (var i = 1; i < Typical.Length; i++)
            if (level <= Typical[i].Level)
            {
                var (a, b) = (Typical[i - 1], Typical[i]);
                return what(a) + (what(b) - what(a)) * Math.Clamp((level - a.Level) / (double)(b.Level - a.Level), 0, 1);
            }

        return what(Typical[^1]);
    }

    /// <summary>Value without measurement, following the ratios of the measured builds: skill levels and Spirit far ahead of everything defensive.</summary>
    public static ModValue Estimate(HashSet<string> words, double value, int level, double wishWeight, double? goal)
    {
        var kind = GearLogic.KindOf(words);
        var percent = words.Contains("increased");
        switch (kind)
        {
            case ModKind.SkillLevel: return new ModValue(25 * value, 0, 0, 0, false);
            case ModKind.Spirit: return new ModValue(0.33 * value, 0, 0, 0, false);
            case ModKind.Life: return new ModValue(0, percent ? 0.4 * value : 5 * value / TypicalRoll(level, x => x.Item2), 0, 0, false);
            case ModKind.EnergyShield: return new ModValue(0, 8 * value / TypicalRoll(level, x => percent ? x.Item4 : x.Item3), 0, 0, false);
            case ModKind.Resistance:
                var typical = TypicalRoll(level, x => x.Item5);
                return words.Contains("all") ? new ModValue(0, 5 * value / (0.4 * typical), 0, 0, false) : new ModValue(0, 8 * value / typical, 0, 0, false);
        }

        if (words.SetEquals(["increased", "movement", "speed"])) return new ModValue(0, 0, 0, 0.8 * value, false);
        // Pleasant, but neither damage nor survival: such a wish must not push aside what makes the character stronger
        var full = kind is ModKind.Mana or ModKind.Attribute || Comfort.Overlaps(words) ? 1 : wishWeight >= 3 ? 7 : wishWeight >= 2 ? 4.5 : 1;
        return new ModValue(0, 0, 0, full * (goal is > 0 ? Math.Min(2, value / goal.Value) : 1), false);
    }

    #endregion

    [GeneratedRegex(@"\d+(?:\.\d+)?")] private static partial Regex Numbers();
    [GeneratedRegex(@"\s+")] private static partial Regex WhitespaceRegex();
}
