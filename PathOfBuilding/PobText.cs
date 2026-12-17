using System;
using System.Collections.Generic;
using System.Linq;
using PluginShared;
using static PluginShared.Texts;

namespace EquipmentCheck;

/// <summary>Items in the notation Path of Building understands, and the other way round: recognising copied items.</summary>
public static class PobText
{
    /// <summary>Slot in the game ("Helm1") to slot in PoB ("Helmet").</summary>
    public static readonly IReadOnlyDictionary<string, string> SlotNames = new Dictionary<string, string>
    {
        ["Weapon1"] = "Weapon 1", ["Offhand1"] = "Weapon 2", ["Weapon2"] = "Weapon 1 Swap", ["Offhand2"] = "Weapon 2 Swap", ["Helm1"] = "Helmet", ["Amulet1"] = "Amulet",
        ["BodyArmour1"] = "Body Armour", ["Ring1"] = "Ring 1", ["Ring2"] = "Ring 2", ["Gloves1"] = "Gloves", ["Belt1"] = "Belt", ["Boots1"] = "Boots"
    };

    /// <summary>The weapon slot, with the worn sceptre moved to the other hand. Only for questions to the calculation core.</summary>
    public const string OtherHand = "Weapon1+Sceptre", OtherHandPob = "Weapon 1 + Sceptre";

    /// <summary>
    /// "+14 to Spirit per Socket filled" with three runes is "+42 to Spirit". Path of Building counts them by the names of the runes,
    /// which the item text does not have, and would add nothing.
    /// </summary>
    public static string Sockets(string line, int filled)
    {
        const string end = " per Socket filled";
        if (!line.EndsWith(end, StringComparison.OrdinalIgnoreCase)) return line;
        // Not the numbers in tags such as {variant:3} or {range:0.5}
        return System.Text.RegularExpressions.Regex.Replace(line[..^end.Length], @"\{[^}]*\}|\d+", m => m.Value[0] == '{' ? m.Value : (int.Parse(m.Value) * filled).ToString());
    }

    /// <summary>The same item text with runes added, as if it were equipped like the worn one.</summary>
    public static string WithRunes(string text, IReadOnlyCollection<string> runes)
    {
        // Two sockets are what any piece of armour can have
        var lines = text.Split('\n').Select(z => Sockets(z, Math.Max(2, runes?.Count ?? 0))).ToList();
        var i = lines.FindIndex(z => z.StartsWith("Implicits: ", StringComparison.Ordinal));
        if (runes is not { Count: > 0 } || i < 0 || !int.TryParse(lines[i]["Implicits: ".Length..], out var count)) return string.Join("\n", lines);
        lines[i] = $"Implicits: {count + runes.Count}";
        lines.InsertRange(i + 1, runes.Select(r => "{enchant}{rune}" + GearLogic.Clean(r)));
        return string.Join("\n", lines);
    }

    /// <param name="runes">Instead of the item's own runes, e.g. those of the worn item</param>
    /// <param name="quality">Instead of the item's own quality</param>
    public static string From(ItemData i, List<string> runes = null, int? quality = null)
    {
        if (i == null) return null;
        runes ??= i.Runes;
        var flat = i.Implicits.Select(GearLogic.Clean).ToList();
        var rest = i.Mods.Select(GearLogic.Clean).Select(z => Sockets(z, Math.Max(i.SocketsFilled, i.Runes.Count))).ToList();
        foreach (var f in flat) rest.Remove(f);
        var lines = new List<string> { string.IsNullOrEmpty(i.UniqueName) ? "Rarity: RARE" : "Rarity: UNIQUE", string.IsNullOrEmpty(i.UniqueName) ? "Item" : i.UniqueName, i.Name, "Item Level: 80", $"Quality: {quality ?? i.Quality}" };
        lines.Add($"Implicits: {runes.Count + flat.Count}");
        lines.AddRange(runes.Select(r => "{enchant}{rune}" + GearLogic.Clean(r)));
        lines.AddRange(flat);
        lines.AddRange(rest);
        return string.Join("\n", lines);
    }

    /// <summary>The same item with runes and quality of the old one: what it brings when equipped the same way. Null if nothing changes.</summary>
    public static string LikeOld(ItemData fresh, ItemData old)
    {
        if (old == null || fresh == null || !HasQuality(fresh.ItemClass)) return null;
        var runes = fresh.Runes.Count > 0 || !string.IsNullOrEmpty(fresh.UniqueName) && old.ItemClass != fresh.ItemClass ? fresh.Runes : old.Runes;
        var quality = Math.Max(fresh.Quality, old.Quality);
        return quality == fresh.Quality && runes.SequenceEqual(fresh.Runes) ? null : From(fresh, runes, quality);
    }

    /// <summary>The same for a copied item: add the runes of the old one if it has none, and at least its quality.</summary>
    public static string CopyLikeOld(CopiedText fresh, ItemData old)
    {
        if (old == null || !HasQuality(fresh.ItemClass)) return null;
        var lines = fresh.Text.Split('\n').ToList();
        var q = lines.FindIndex(z => z.StartsWith("Quality:", StringComparison.Ordinal));
        var quality = q < 0 ? 0 : (int)(GearLogic.Number(lines[q]) ?? 0);
        var runes = fresh.Text.Contains("(rune)") ? [] : old.Runes;
        if (quality >= old.Quality && runes.Count == 0) return null;
        if (quality < old.Quality)
        {
            if (q >= 0) lines[q] = $"Quality: +{old.Quality}% (augmented)";
            else
            {
                var line = lines.FindIndex(z => z.StartsWith("----"));
                lines.InsertRange(line < 0 ? lines.Count : line, ["--------", $"Quality: +{old.Quality}% (augmented)"]);
            }
        }

        if (runes.Count > 0)
        {
            var tier = lines.FindIndex(z => z.StartsWith("Item Level:", StringComparison.Ordinal));
            lines.InsertRange(tier < 0 ? lines.Count : tier + 1, ["--------", .. runes.Select(r => GearLogic.Clean(r) + " (rune)")]);
        }

        return string.Join("\n", lines);
    }

    public static bool HasQuality(string itemClass) => itemClass is not ("Ring" or "Amulet" or "Belt");

    private static readonly Dictionary<string, string> Classes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Rings"] = "Ring", ["Amulets"] = "Amulet", ["Belts"] = "Belt", ["Helmets"] = "Helmet", ["Body Armours"] = "Body Armour", ["Gloves"] = "Gloves", ["Boots"] = "Boots", ["Shields"] = "Shield",
        ["Bucklers"] = "Buckler", ["Foci"] = "Focus", ["Quivers"] = "Quiver", ["Wands"] = "Wand", ["Staves"] = "Staff", ["Quarterstaves"] = "Warstaff", ["Sceptres"] = "Sceptre", ["Bows"] = "Bow",
        ["Crossbows"] = "Crossbow", ["Spears"] = "Spear", ["Flails"] = "Flail", ["Talismans"] = "Talisman", ["Daggers"] = "Dagger", ["Claws"] = "Claw", ["One Hand Maces"] = "One Hand Mace",
        ["One Hand Swords"] = "One Hand Sword", ["One Hand Axes"] = "One Hand Axe", ["Two Hand Maces"] = "Two Hand Mace", ["Two Hand Swords"] = "Two Hand Sword", ["Two Hand Axes"] = "Two Hand Axe"
    };

    /// <summary>A piece of gear copied in the game (Ctrl+C) or on the trade site.</summary>
    public record CopiedText(string ItemClass, string Name, string Text);

    /// <summary>Null if the text is not a piece of gear.</summary>
    public static CopiedText Recognise(string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 8000 || !text.StartsWith("Item Class:", StringComparison.Ordinal)) return null;
        var lines = text.Replace("\r", "").Split('\n').Select(z => z.TrimEnd()).ToList();
        if (Classes.GetValueOrDefault(lines[0]["Item Class:".Length..].Trim()) is not { } itemClass) return null;
        var rarity = lines.FindIndex(z => z.StartsWith("Rarity:", StringComparison.Ordinal));
        if (rarity < 0 || rarity + 1 >= lines.Count || lines.Contains("Unidentified")) return null;
        // For display: name and base up to the first separator
        var names = lines.Skip(rarity + 1).TakeWhile(z => !z.StartsWith("----")).Where(z => z.Length > 0).ToList();
        if (names.Count == 0) return null;
        return new CopiedText(itemClass, string.Join(", ", names.Take(2)), string.Join("\n", lines.Skip(rarity)));
    }

    /// <summary>"+12% damage, -3% survival"</summary>
    public static string Short(PobGain g)
    {
        if (g == null) return "";
        var parts = new List<string>();
        void Part(double value, string name)
        {
            if (Math.Abs(value) >= 0.5) parts.Add($"{(value > 0 ? "+" : "-")}{Math.Min(999, Math.Abs(value)):0}% {name}");
        }

        Part(g.Damage, L("damage", "Schaden"));
        Part(g.Survival, L("survival", "Überleben"));
        Part(g.Minions, L("minion toughness", "Minion-Zähigkeit"));
        return parts.Count == 0 ? L("no difference", "kein Unterschied") : string.Join(", ", parts);
    }
}
