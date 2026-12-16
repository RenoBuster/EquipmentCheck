using System;
using System.Collections.Generic;
using System.Linq;
using PluginShared;

namespace EquipmentCheck;

/// <summary>
/// What a character lives off: life, energy shield, armour or evasion. From this follows what a mod adds to survival, in percent.
/// Calibrated on 25 publicly shared builds, measured mod by mod with Path of Building.
/// </summary>
public record Defences(double Life, double Shield, double Armour, double Evasion)
{
    private double Pool => Math.Max(100, Life + Shield);
    private bool ShieldOnly => Life <= 1; // Chaos Inoculation

    /// <summary>Survival per point on a piece of gear.</summary>
    public double PerLife => ShieldOnly ? 0 : 110 / Pool;
    // Whoever relies on shield has a lot of "% increased Energy Shield" in the passive tree: every point counts several times there
    public double PerShield => (1 + 4.5 * Math.Pow(Shield / Pool, 2)) * 100 / Pool;
    public double PerArmour => 0.002 + 0.03 * Armour / (Armour + 8000);
    public double PerEvasion => 0.012 + 0.025 * Evasion / (Evasion + 6000);

    /// <summary>What armour, evasion and shield of an item bring together.</summary>
    public double Part(double armour, double evasion, double shield) => armour * PerArmour + evasion * PerEvasion + shield * PerShield;

    /// <summary>Null: not a mod that has to do with this.</summary>
    public double? Value(HashSet<string> w, double v, int level, ItemData item)
    {
        if (w.SetEquals(["life"])) return v * PerLife;
        if (w.SetEquals(["increased", "life"])) return ShieldOnly ? 0 : v * 0.55 * Life / Pool;
        if (w.SetEquals(["chaos", "resistance"])) return ShieldOnly ? 0 : v * 0.2;
        if (w.SetEquals(["strength"]) || w.SetEquals(["all", "attribute"])) return v * 2 * PerLife;

        var (ar, ev, es) = (w.Contains("armour"), w.Contains("evasion"), w.Contains("energy") && w.Contains("shield"));
        if (!ar && !ev && !es || w.Contains("recharge") || w.Contains("minion") || w.Contains("ally")) return null;
        if (w.Contains("gain") && w.Contains("deflection")) return v * 0.25 * Evasion / (Evasion + 4000);
        if (w.Contains("applie") || w.Contains("apply")) return v * 0.2 * Armour / (Armour + 8000);
        if (!w.IsSubsetOf(["increased", "armour", "evasion", "rating", "energy", "shield"])) return null;
        if (!w.Contains("increased")) return v * (es ? PerShield : ev ? PerEvasion : PerArmour);

        // "% increased" on armour pieces only affects the item itself, i.e. its base value. On jewellery it affects everything
        if (IsArmourPiece(item?.ItemClass))
        {
            var (a, b, c) = item.ArmourBase + item.EvasionBase + item.ShieldBase > 0 ? (item.ArmourBase, item.EvasionBase, item.ShieldBase) : TypicalBase(item.ItemClass, level, ar, ev, es);
            return Part(ar ? a : 0, ev ? b : 0, es ? c : 0) * v / 100;
        }

        return v * ((es ? 0.28 * Shield / Pool : 0) + (ev ? 0.2 * Evasion / (Evasion + 4000) : 0) + (ar ? 0.12 * Armour / (Armour + 6000) : 0));
    }

    public static bool IsArmourPiece(string itemClass) => itemClass is "Helmet" or "Body Armour" or "Gloves" or "Boots" or "Shield" or "Buckler" or "Focus";

    /// <summary>"+50 to Armour", "20% increased Evasion and Energy Shield": contained in the total value of an armour piece.</summary>
    public static bool IsBaseValueMod(HashSet<string> w) => (w.Contains("armour") || w.Contains("evasion") || w.Contains("energy") && w.Contains("shield")) &&
        w.IsSubsetOf(["increased", "armour", "evasion", "rating", "energy", "shield"]);

    private static (int, int, int) TypicalBase(string itemClass, int level, bool ar, bool ev, bool es)
    {
        var b = TradeMods.From(itemClass)?.BestBases(level).FirstOrDefault(x => x.Armour > 0 == ar && x.Evasion > 0 == ev && x.Shield > 0 == es);
        return b == null ? (0, 0, 0) : (b.Armour, b.Evasion, b.Shield);
    }

    /// <summary>Armour, evasion and shield of an item including its own mods, at full quality.</summary>
    public static (double Armour, double Evasion, double Shield) Total(ItemData item, bool withRunes = false)
    {
        double[] flat = [0, 0, 0], percent = [0, 0, 0];
        foreach (var mod in (withRunes ? item.Mods.Concat(item.Runes) : item.Mods).Select(GearLogic.Clean))
        {
            var w = GearLogic.Words(mod);
            if (!IsBaseValueMod(w)) continue;
            bool[] affects = [w.Contains("armour"), w.Contains("evasion"), w.Contains("shield")];
            for (var i = 0; i < 3; i++)
                if (affects[i]) (w.Contains("increased") ? percent : flat)[i] += GearLogic.Number(mod) ?? 0;
        }

        double T(int i, int baseType) => baseType <= 0 ? 0 : (baseType + flat[i]) * (1 + percent[i] / 100) * 1.2;
        return (T(0, item.ArmourBase), T(1, item.EvasionBase), T(2, item.ShieldBase));
    }
}
