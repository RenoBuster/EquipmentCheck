using System;
using System.Collections.Generic;
using System.Linq;
using PluginShared;

namespace EquipmentCheck;

/// <summary>
/// What a build relies on, derived from its skills alone: minions, spells or attacks, and which damage types.
/// From this the value of every mod can be estimated, without Path of Building and without gear hints in the file.
/// The magnitudes come from measurements on five builds.
/// </summary>
public class BuildProfile
{
    public static readonly BuildProfile Empty = new();

    private static readonly string[] Elements = ["fire", "cold", "lightning"];
    private static readonly string[] DamageTypes = ["fire", "cold", "lightning", "physical", "chaos"];

    // These skills deal hardly any damage themselves. They must not decide what the build relies on
    private static readonly string[] SupportTraits = ["buff", "curse", "mark", "warcry", "aura", "banner", "travel", "meta", "link", "invocation", "active_blocking"];

    private readonly List<(HashSet<string> Traits, double Weight)> _skills = [];
    private double _strongest = 1;

    /// <summary>Life, shield and armour of the character. Null: unknown, then averages for the level apply.</summary>
    public Defences Defences { get; set; }

    public double Minion { get; private set; }
    public double Spell { get; private set; }
    public double Attack { get; private set; }
    /// <summary>How much of the attack damage comes from the weapon. "Shield Wall" hits with the shield, so the weapon hardly matters.</summary>
    public double Weapon { get; private set; } = 1;
    /// <summary>What fire, cold and lightning damage on the weapon is worth compared to physical. Attacks without an element get only half out of it.</summary>
    public double ElementOnWeapon { get; private set; } = 1;
    public bool Known => _skills.Count > 0;

    /// <summary>Profile for one level. Skills with many supports are the important ones.</summary>
    public static BuildProfile From(BuildFile build, int level)
    {
        var p = new BuildProfile();
        var activeOnes = build.Skills.Where(s => s.IsActive(level)).ToList();
        if (activeOnes.Count == 0) activeOnes = build.Skills; // Gap in the build: better the overall picture than nothing
        foreach (var s in activeOnes)
        {
            var traits = GemTiers.Traits(s.Key);
            if (traits.Count == 0) continue;
            var minion = traits.Contains("minion") || traits.Contains("companion");
            var fallback = !minion && (SupportTraits.Any(traits.Contains) || traits.Contains("persistent"));
            var weight = (1 + s.Supports.Count(u => u.IsActive(level))) * (fallback ? 0.15 : 1);
            p._skills.Add((traits, weight));
        }

        if (p._skills.Count == 0) return p;
        double WeightedSum(Func<HashSet<string>, bool> what) => p._skills.Where(x => what(x.Traits)).Sum(x => x.Weight);
        var m = WeightedSum(IsMinion);
        var z = WeightedSum(x => !IsMinion(x) && x.Contains("spell"));
        var a = WeightedSum(x => !IsMinion(x) && x.Contains("attack"));
        p._strongest = Math.Max(0.01, Math.Max(m, Math.Max(z, a)));
        // Squared: a side skill with half as many supports brings far less than half
        p.Minion = Share(m);
        p.Spell = Share(z);
        p.Attack = Share(a);
        p.ElementOnWeapon = a <= 0 ? 1 : 0.5 + 0.5 * Math.Min(1, 2 * WeightedSum(x => !IsMinion(x) && x.Contains("attack") && Elements.Any(x.Contains)) / a);
        p.Weapon = a > 0 ? WeightedSum(x => !IsMinion(x) && x.Contains("attack") && !x.Contains("no_weapon")) / a : 1;
        return p;

        double Share(double x) => Math.Pow(x / p._strongest, 2);
    }

    /// <summary>
    /// The profile that fits the character. The guide decides, because it also knows what comes next. If it names no skills,
    /// or none of its damage skills is socketed, it does not describe this character: then the socketed gems count.
    /// </summary>
    /// <param name="socketed">Build made from the socketed gems, see <see cref="BuildFile.FromGems"/>. Null: unreadable</param>
    public static BuildProfile For(BuildFile guide, BuildFile socketed, int level)
    {
        var fromGuide = From(guide, level);
        if (socketed == null || ReferenceEquals(guide, socketed)) return fromGuide;
        var fromGems = From(socketed, level);
        if (!fromGems.Known || fromGems._strongest < 1) return fromGuide;
        if (!fromGuide.Known) return fromGems;
        var own = socketed.Skills.Where(DealsDamage).Select(s => s.Key).ToHashSet();
        var planned = guide.Skills.Where(DealsDamage).ToList();
        return own.Count == 0 || planned.Count == 0 || planned.Any(s => own.Contains(s.Key)) ? fromGuide : fromGems;
    }

    private static bool DealsDamage(SkillEntry s) => GemTiers.Traits(s.Key) is { Count: > 0 } t && (IsMinion(t) || !t.Contains("persistent") && !SupportTraits.Any(t.Contains));

    private static bool IsMinion(HashSet<string> m) => m.Contains("minion") || m.Contains("companion");

    /// <summary>Share of the damage dealt by skills with all these traits, 0 to 1.</summary>
    private double Share(IEnumerable<string> traits)
    {
        var wantedWords = traits.ToList();
        var sum = _skills.Where(s => wantedWords.All(g => s.Traits.Contains(g) && (g == "minion" || !IsMinion(s.Traits)))).Sum(s => s.Weight);
        return Math.Min(1, Math.Pow(sum / _strongest, 1.5));
    }

    // A spell gains more per level than an attack that lives off the weapon
    private double PerLevel(int level) => Spell >= Attack ? ByLevel(level, 12, 11, 13, 14) : ByLevel(level, 12, 10, 8, 6);

    private double Own => Math.Min(1, Spell + Attack);

    public string Describe()
    {
        var parts = new List<string>();
        if (Minion >= 0.3) parts.Add("minions");
        if (Spell >= 0.3) parts.Add("spells");
        if (Attack >= 0.3) parts.Add("attacks");
        foreach (var e in DamageTypes.Where(e => Share([e]) >= 0.35)) parts.Add(e);
        return parts.Count == 0 ? "-" : string.Join(", ", parts);
    }

    private static double ByLevel(int level, double l13, double l42, double l64, double l82) =>
        level <= 13 ? l13 : level <= 42 ? Lerp(level, 13, 42, l13, l42) : level <= 64 ? Lerp(level, 42, 64, l42, l64) : Lerp(Math.Min(level, 82), 64, 82, l64, l82);

    private static double Lerp(int x, int a, int b, double va, double vb) => va + (vb - va) * (x - a) / (b - a);

    /// <summary>Estimated benefit of a mod for this build. Null: the profile has nothing to say about it.</summary>
    public ModValue? Value(HashSet<string> w, double v, int level, bool weapon, ItemData item = null)
    {
        if (Defences?.Value(w, v, level, item) is { } defensive) return new ModValue(0, defensive, 0, 0, false);
        if (!Known) return null;
        ModValue S(double points) => new(points, 0, 0, 0, false);
        ModValue Z(double points) => new(0, 0, points, 0, false);
        bool Has(params string[] x) => x.All(w.Contains);

        if (GearLogic.KindOf(w) == ModKind.SkillLevel)
        {
            var condition = w.Except(["level", "all", "skill", "gem"]).ToList();
            if (condition.Count == 0) return S(v * Math.Max(Minion * ByLevel(level, 22, 26, 17, 19), PerLevel(level) * Own));
            if (condition.Contains("minion")) return S(v * Minion * ByLevel(level, 22, 26, 17, 19));
            return S(v * Share(condition) * (condition.Contains("spell") ? ByLevel(level, 12, 11, 13, 14) : condition.Contains("melee") || condition.Contains("attack") ? ByLevel(level, 12, 10, 8.5, 7.5) : PerLevel(level)));
        }

        if (w.SetEquals(["spirit"]) || w.SetEquals(["increased", "spirit"])) return S(v * (0.33 * Minion + 0.07 * (1 - Minion)));

        // Mods for minions, including those on sceptres ("Allies in your Presence ...")
        if (w.Contains("minion") || Has("ally", "presence") || Has("allie", "presence"))
        {
            if (w.Contains("resistance")) return Z(Minion * v * 3);
            if (Has("increased", "life")) return Z(Minion * v * 0.6);
            if (w.Contains("added") && w.Contains("attack")) return S(Minion * (w.Contains("physical") ? 9 : 7) * v / ByLevel(level, 3, 9, 18, 28));
            if (w.Contains("critical") && w.Contains("bonus")) return S(Minion * v * 0.06);
            if (w.Contains("critical")) return S(Minion * v * 0.075);
            if (w.Contains("speed") && !w.Contains("movement")) return S(Minion * v * (w.Contains("cast") && !w.Contains("attack") ? 0.05 : 0.6));
            if (Has("deal", "increased", "damage")) return S(Minion * v * (w.Contains("command") ? 0.1 : ByLevel(level, 0.2, 0.2, 0.2, 0.21)));
            return null;
        }

        if (Has("gain", "damage", "extra")) return S(Own * v * ByLevel(level, 0.8, 0.75, 0.65, 0.55));
        if (Has("more", "spell", "damage")) return S(Spell * v);
        if (w.SetEquals(["accuracy", "rating"])) return S(Attack * ByLevel(level, 5, 4, 2.5, 1.5) * v / ByLevel(level, 30, 90, 200, 350));

        // Weapon damage and flat damage only count for attacks
        if (w.Contains("add") && w.Contains("damage"))
        {
            var toAttacks = w.Contains("attack");
            var phys = w.Contains("physical");
            if (toAttacks) return S(Attack * (phys ? ByLevel(level, 6.5, 6.5, 6, 5.4) / ByLevel(level, 2, 5, 10, 20) : ByLevel(level, 6.5, 6, 5, 4.2) / ByLevel(level, 2.5, 6, 14, 28)) * v);
            return weapon ? S(Attack * ByLevel(level, 18, 18, 24, 30) * v / (phys ? ByLevel(level, 3, 9, 20, 42) : ByLevel(level, 5, 20, 45, 90))) : null;
        }

        if (w.SetEquals(["increased", "physical", "damage"])) return S(weapon ? Attack * v * ByLevel(level, 0.45, 0.5, 0.6, 0.7) : Share(["physical"]) * v * 0.15);
        if (w.Contains("critical"))
        {
            var purpose = w.Contains("spell") ? Spell : w.Contains("attack") ? Attack : Own;
            return S(purpose * v * ByLevel(level, 1, 1, 0.85, 0.75) * (w.Contains("bonus") || w.Contains("damage") ? 0.09 : w.Contains("spell") ? 0.1 : 0.08));
        }

        if (w.SetEquals(["increased", "attack", "speed"])) return S(Attack * v);
        if (w.SetEquals(["increased", "cast", "speed"])) return S(Spell * v * ByLevel(level, 0.8, 0.75, 0.6, 0.45));
        if (Has("increased", "damage") && !w.Contains("taken"))
        {
            if (w.SetEquals(["increased", "spell", "damage"])) return S(Spell * v * ByLevel(level, 0.8, 0.6, 0.35, 0.18)); // the more of it there already is, the less it adds
            if (w.Contains("elemental")) return S(Math.Min(1, Elements.Sum(e => Share([e]))) * v * 0.15 * (w.Contains("attack") ? Attack : 1));
            var kind = DamageTypes.FirstOrDefault(w.Contains);
            if (kind != null) return S(Share(w.Contains("spell") ? [kind, "spell"] : [kind]) * v * ByLevel(level, 0.6, 0.4, 0.28, 0.17));
            if (w.Contains("skill") || w.Contains("attack")) return S(Attack * v * 0.2); // "with Bow Skills", "Attack Damage"
        }

        return null;
    }
}
