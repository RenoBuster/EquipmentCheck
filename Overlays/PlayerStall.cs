using System;
using System.Collections.Generic;
using System.Linq;
using PluginShared;

namespace EquipmentCheck;

/// <summary>
/// In another player's stall only the item you travelled to from the trade site matters.
/// This is how it is recognised. The reading is in ShopOverlay.cs.
/// </summary>
public static class PlayerStall
{
    /// <param name="Shiny">The game makes the item shine</param>
    /// <param name="Mark">The game has coloured the cell. Confirmed in the game: exactly the item you came for</param>
    /// <param name="Searched">Match of the search in the window</param>
    /// <param name="Copied">The same item was copied on the trade site before</param>
    public readonly record struct Signs(bool Shiny, bool Mark, bool Searched, bool Copied);

    /// <summary>Which items are meant. A sign only counts if it singles out a few: if everything lights up, it says nothing. Empty: not recognisable.</summary>
    public static List<int> Targets(IReadOnlyList<Signs> parts)
    {
        if (parts.Count == 1) return [0];
        foreach (var applies in new Func<Signs, bool>[] { z => z.Mark, z => z.Shiny, z => z.Copied, z => z.Searched })
        {
            var hits = Enumerable.Range(0, parts.Count).Where(i => applies(parts[i])).ToList();
            if (hits.Count is 1 or 2 || hits.Count == 3 && parts.Count > 6) return hits;
        }

        return [];
    }

    /// <summary>Sale price of a player, e.g. "~b/o 2 chaos" or "~price 5 exalted".</summary>
    public static bool IsPrice(string note) => note != null && note.TrimStart().StartsWith('~');

    /// <summary>Is the item in the stall the same as the copied one? Same base and (almost) all mods.</summary>
    public static bool IsSame(PobText.CopiedText copy, ItemData item)
    {
        if (copy == null || item == null || copy.ItemClass != item.ItemClass || !copy.Name.Contains(item.Name, StringComparison.Ordinal)) return false;
        var mods = item.Mods.Select(GearLogic.Clean).ToList();
        if (mods.Count == 0) return false;
        var lines = copy.Text.Split('\n').Select(z => z.Split(" (")[0].Trim()).ToHashSet();
        return mods.Count(lines.Contains) >= Math.Max(1, mods.Count * 0.8);
    }
}
