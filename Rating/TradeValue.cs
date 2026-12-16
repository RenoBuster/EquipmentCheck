using System;
using System.Collections.Generic;
using System.Linq;
using PluginShared;

namespace EquipmentCheck;

/// <summary>Estimate whether an item can be sold. Tier 0: no, 1: maybe, 2: good, 3: very good.</summary>
public record TradeEstimate(int Tier, double Points, List<TradeEstimate.Part> Parts, double? PriceExalted = null, bool LevelOnly = false)
{
    /// <param name="Height">Roll compared to the highest tier in the game, 0 to above 1</param>
    public record Part(TradeMods.Mod Mod, string Line, double Value, double Height, double Points);

    public static readonly TradeEstimate Nothing = new(0, 0, []);
    public string Signs => new('$', Tier);
}

/// <summary>
/// Estimates without a price query whether other players want an item: many sought-after mods with high rolls.
/// This is not a price. Only the search for similar items on the trade site shows that.
/// </summary>
public static class TradeValue
{
    public static TradeEstimate Estimate(ItemData item, double priceExalted = 0)
    {
        if (item == null) return TradeEstimate.Nothing;
        if (!string.IsNullOrEmpty(item.UniqueName) || priceExalted > 0)
            return new TradeEstimate(priceExalted >= 100 ? 3 : priceExalted >= 10 ? 2 : priceExalted >= 1 ? 1 : 0, priceExalted, [], priceExalted > 0 ? priceExalted : null);
        if (TradeMods.From(item.ItemClass) is not { } k) return TradeEstimate.Nothing;

        var parts = new List<TradeEstimate.Part>();
        double end = 0, now = 0;
        foreach (var line in item.Mods.Select(GearLogic.Clean))
        {
            if (k.Find(line) is not { } m || GearLogic.Number(line) is not (> 0 and var value)) continue;
            var soughtAfter = SoughtAfter(m.Words, item.ItemClass);
            if (soughtAfter == 0) continue;
            var height = value / m.BestValue;
            var points = soughtAfter * Curve(height);
            end += points;
            if (m.Highest(Math.Max(1, item.RequiredLevel)) is > 0 and var here) now += soughtAfter * Curve(value / here);
            if (points > 0 || value / Math.Max(0.1, m.Highest(Math.Max(1, item.RequiredLevel))) > 0.6) parts.Add(new TradeEstimate.Part(m, line, value, height, Math.Max(points, soughtAfter * 0.1)));
        }

        var tier = end >= 5.2 ? 3 : end >= 3.6 ? 2 : end >= 2.2 ? 1 : 0;
        // Gear for levelling: strong for its level, but not an endgame item
        var levelOnly = tier == 0 && now >= 4.5;
        return new TradeEstimate(levelOnly ? 1 : tier, end, parts.OrderByDescending(t => t.Points).ToList(), null, levelOnly);
    }

    // Below half of the top tier nobody pays anything, above it the value rises quickly
    private static double Curve(double height) => Math.Clamp((height - 0.5) / 0.4, 0, 1.25);

    private static double SoughtAfter(HashSet<string> w, string itemClass)
    {
        bool Has(params string[] x) => x.All(w.Contains);
        switch (GearLogic.KindOf(w))
        {
            case ModKind.SkillLevel: return w.Overlaps(["fire", "cold", "lightning", "chaos", "physical"]) ? 2.2 : 3;
            case ModKind.Spirit: return 2.5;
            case ModKind.Life: return 1.6;
            case ModKind.EnergyShield: return w.Contains("increased") ? 1.6 : 1.2;
            case ModKind.Resistance: return w.Contains("all") ? 2 : w.Contains("chaos") ? 1.3 : 1.1;
            case ModKind.Mana: return 0.6;
            case ModKind.Attribute: return 0.5;
        }

        if (w.Contains("resistance")) return Has("chaos") && w.Count == 2 ? 1.3 : 0;
        if (w.SetEquals(["increased", "movement", "speed"])) return 3;
        if (Has("rarity", "item")) return 1.8;
        if (w.SetEquals(["all", "attribute"])) return 0.8;
        if (Has("gain", "damage", "extra")) return 2.2;
        if (w.Contains("regeneration") || w.Contains("light") || w.Contains("leech") || w.Contains("killed") || w.Contains("reduced")) return 0;
        if (w.SetEquals(["increased", "attack", "speed"]) || w.SetEquals(["increased", "cast", "speed"])) return 1.8;
        if (w.Contains("critical")) return 1.3;
        if (Has("increased", "spell", "damage")) return 1.6;
        if (w.SetEquals(["increased", "physical", "damage"])) return 2;
        if (w.Contains("add") && w.Contains("damage")) return 1.5;
        if (Has("deal", "damage")) return 1.3; // Minions and allies
        if (Has("increased", "damage")) return 0.9;
        return Has("increased") && w.Overlaps(["armour", "evasion"]) && itemClass is "Body Armour" or "Helmet" or "Boots" or "Gloves" or "Shield" ? 0.5 : 0;
    }
}
