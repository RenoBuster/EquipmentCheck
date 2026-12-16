using System;
using System.Collections.Generic;
using System.Linq;
using PluginShared;
using static PluginShared.Texts;

namespace EquipmentCheck;

/// <summary>Resistances of the character, not cut off at the maximum. Keys: fire, cold, lightning, chaos.</summary>
public record Resistances(IReadOnlyDictionary<string, int> Has, IReadOnlyDictionary<string, int> Max)
{
    public static readonly string[] Elemental = ["fire", "cold", "lightning"];
    public static readonly string[] All = [.. Elemental, "chaos"];

    /// <summary>What is missing to the maximum.</summary>
    public int Gap(string element) => Math.Max(0, Max.GetValueOrDefault(element, 75) - Has.GetValueOrDefault(element));

    /// <summary>What works in combat, i.e. at most the maximum.</summary>
    public int Effective(string element) => Math.Min(Max.GetValueOrDefault(element, 75), Has.GetValueOrDefault(element));

    /// <summary>Which share of the damage gets through, averaged over all damage types. Shares from measurements with Path of Building.</summary>
    private double DamageTaken => 0.4 + 0.17 * Elemental.Sum(e => 1 - Math.Max(-60, Effective(e)) / 100.0);

    /// <summary>How many percent longer you survive when something is added to this element. Above the maximum it adds nothing.</summary>
    public double Survival(string element, double plus)
    {
        var applied = Math.Min(plus, Gap(element));
        if (applied <= 0) return 0;
        if (element == "chaos") return 0.2 * applied;
        var less = 0.17 * applied / 100;
        return 100 * less / (DamageTaken - less);
    }

    /// <summary>The same values after one item was taken off and another put on.</summary>
    public Resistances Swap(ItemData removed, ItemData worn)
    {
        var (minus, plus) = (On(removed?.Mods), On(worn?.Mods));
        return this with { Has = All.ToDictionary(e => e, e => Has.GetValueOrDefault(e) + (int)Math.Round(plus[e] - minus[e])) };
    }

    /// <summary>Resistances on an item. "+10% to all Elemental Resistances" counts for all three elements.</summary>
    public static Dictionary<string, double> On(IEnumerable<string> mods)
    {
        var sum = All.ToDictionary(e => e, _ => 0.0);
        foreach (var mod in (mods ?? []).Select(GearLogic.Clean))
        {
            var w = GearLogic.Words(mod);
            // Only your own resistances, not those of minions or the maximum
            if (w.Contains("max") || !w.Contains("resistance") || !w.IsSubsetOf(["resistance", "fire", "cold", "lightning", "chaos", "all", "elemental"])) continue;
            var value = (GearLogic.Number(mod) ?? 0) * (mod.TrimStart().StartsWith('-') ? -1 : 1);
            foreach (var e in All.Where(e => w.Contains(e) || w.Contains("all") && e != "chaos")) sum[e] += value;
        }

        return sum;
    }

    public static string Name(string element) => element switch { "fire" => L("Fire", "Feuer"), "cold" => L("Cold", "Kälte"), "lightning" => L("Lightning", "Blitz"), _ => "Chaos" };

    /// <summary>"Fire 42/75, Cold 75, ..."</summary>
    public string Display => string.Join(", ", All.Select(e => $"{Name(e)} {Effective(e)}" + (Gap(e) > 0 ? $"/{Max.GetValueOrDefault(e, 75)}" : "")));
}
