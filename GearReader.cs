using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExileCore2;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;
using PluginShared;

namespace EquipmentCheck;

/// <summary>Snapshot including everything gear is rated against.</summary>
public class EquippedCharacter : Character
{
    public Resistances Resistance; // null: not readable
    public Defences Defences; // null: not readable
    public int? FreeSpirit; // null: not readable
}

/// <summary>What the gear check needs on top of the common part: items with their mods, resistances, defences, Spirit.</summary>
public partial class GearReader(GameController gc, Action<string, Exception> error, Action<string> message) : CharacterReader(gc, error, message)
{
    private readonly HashSet<string> _unreadable = [];
    private readonly Action<string> _log = message;
    private Dictionary<string, string> _classes;

    public EquippedCharacter Read()
    {
        var c = new EquippedCharacter();
        if (!ReadInto(c)) return null;
        Attempt("Resistances", () => c.Resistance = ReadResistances());
        Attempt("Defences", () => c.Defences = ReadDefences());
        Attempt("Spirit", () => c.FreeSpirit = ReadFreeSpirit());
        return c;
    }

    private static readonly (string Element, GameStat Uncapped, GameStat Capped, GameStat Maximum)[] ResistanceStats =
    [
        ("fire", GameStat.UncappedFireDamageResistancePct, GameStat.FireDamageResistancePct, GameStat.MaximumFireDamageResistancePct),
        ("cold", GameStat.UncappedColdDamageResistancePct, GameStat.ColdDamageResistancePct, GameStat.MaximumColdDamageResistancePct),
        ("lightning", GameStat.UncappedLightningDamageResistancePct, GameStat.LightningDamageResistancePct, GameStat.MaximumLightningDamageResistancePct),
        ("chaos", GameStat.UncappedChaosDamageResistancePct, GameStat.ChaosDamageResistancePct, GameStat.MaximumChaosDamageResistancePct)
    ];

    private Resistances ReadResistances()
    {
        if (Game.Player?.Stats is not { Count: > 0 } values) return null;
        // The list only holds values other than 0. If everything is missing, resistances are unreadable and nothing is claimed
        if (!ResistanceStats.Any(x => values.ContainsKey(x.Uncapped) || values.ContainsKey(x.Capped))) return null;
        var has = ResistanceStats.ToDictionary(x => x.Element, x => values.TryGetValue(x.Uncapped, out var free) ? free : values.GetValueOrDefault(x.Capped));
        var max = ResistanceStats.ToDictionary(x => x.Element, x => values.TryGetValue(x.Maximum, out var m) && m is > 0 and <= 100 ? m : 75);
        return has.Values.All(x => x is > -400 and < 1000) ? new Resistances(has, max) : null;
    }

    private Defences ReadDefences()
    {
        if (Game.Player?.TryGetComponent<Life>(out var life) != true || life.MaxHP <= 0 || Game.Player.Stats is not { Count: > 0 } values) return null;
        double W(GameStat s) => Math.Clamp(values.GetValueOrDefault(s), 0, 500000);
        return new Defences(life.MaxHP, Math.Max(0, life.MaxES), W(GameStat.Armour), W(GameStat.EvasionRating));
    }

    /// <summary>Spirit not yet bound by auras and permanent minions. With two weapon sets the smaller value.</summary>
    private int? ReadFreeSpirit()
    {
        if (Game.Player?.TryGetComponent<Life>(out var life) != true) return null;
        if (life.SpiritPerWeaponSet is not { Count: > 0 } sets || !sets.Values.Any(s => s.Max is > 0 and < 5000))
            return Game.Player.Stats?.TryGetValue(GameStat.SpiritUnreserved, out var rest) == true && rest is >= 0 and < 5000 ? rest : null;
        var free = sets.Values.Where(s => s.Max is > 0 and < 5000)
            .Select(s => s.Max - s.ReservedFlat - s.Max * (s.ReservedFraction > 1 ? s.ReservedFraction / 100 : s.ReservedFraction)).ToList();
        return free.Count == 0 ? null : (int)Math.Max(0, free.Min());
    }

    private string RawDefences() => Game.Player?.TryGetComponent<Life>(out var l) == true
        ? $"life {l.MaxHP}, energy shield {l.MaxES}, armour {Game.Player.Stats?.GetValueOrDefault(GameStat.Armour)}, evasion {Game.Player.Stats?.GetValueOrDefault(GameStat.EvasionRating)}, spirit " +
          string.Join(" / ", (l.SpiritPerWeaponSet ?? []).Select(s => $"set {s.Key}: max {s.Value.Max} reserved {s.Value.ReservedFlat} + {s.Value.ReservedFraction}")) + $", stats reserved {Game.Player.Stats?.GetValueOrDefault(GameStat.SpiritReserved)} free {Game.Player.Stats?.GetValueOrDefault(GameStat.SpiritUnreserved)}"
        : "no life component";

    private string RawResistances() => Game.Player?.Stats is { } values
        ? string.Join(", ", ResistanceStats.SelectMany(x => new[] { x.Uncapped, x.Capped, x.Maximum }).Select(s => $"{s}={(values.TryGetValue(s, out var v) ? v.ToString() : "-")}")) : "no stats";

    /// <summary>Reads class and mods of a piece of gear. Null if it is not gear.</summary>
    public ItemData ReadGear(Entity item)
    {
        if (item is not { Address: not 0 } || BaseType(item.Path) is not { } baseType) return null;
        var itemClass = GearLogic.SlotNames(baseType.ItemClass) != null ? baseType.ItemClass : ClassFromPath(item.Path);
        if (itemClass == null || !item.TryGetComponent<Mods>(out var mods)) return null;
        // On weapons and armour the enchantments come from runes. Jewellery has no sockets, there they are fixed mods
        var jewellery = itemClass is "Ring" or "Amulet" or "Belt";
        var lines = mods.Identified ? ModLines(mods, jewellery) : [];
        // The game also stores the name of rare items in UniqueName, only the rarity makes it a unique
        var unique = mods.ItemRarity == ItemRarity.Unique;
        var data = new ItemData(itemClass, baseType.Name, unique ? mods.UniqueName ?? "" : "", mods.RequiredLevel, lines) { Title = unique ? "" : mods.UniqueName ?? "", Identified = mods.Identified };
        if (item.TryGetComponent<Armour>(out var armour)) data = data with { ShieldBase = Plausible(armour.EnergyShieldScore), ArmourBase = Plausible(armour.ArmourScore), EvasionBase = Plausible(armour.EvasionScore) };
        if (item.TryGetComponent<Weapon>(out var weapon)) data = data with { DamageMin = Plausible(weapon.DamageMin), DamageMax = Plausible(weapon.DamageMax), AttackMs = Plausible(weapon.AttackTime) };
        if (item.TryGetComponent<AttributeRequirements>(out var a)) data = data with { Str = Plausible(a.strength), Dex = Plausible(a.dexterity), Int = Plausible(a.intelligence) };
        return data with
        {
            SocketsFilled = SocketsFilled(item), Runes = jewellery ? [] : Runes(item, mods, itemClass), Quality = item.TryGetComponent<Quality>(out var q) ? Math.Clamp(q.ItemQuality, 0, 50) : 0,
            Implicits = mods.Identified ? ModTexts(ListOf(() => mods.ImplicitMods)).SelectMany(x => x.Split('\n')).Select(x => x.Trim()).Where(x => lines.Contains(x)).Distinct().Concat(GrantedSkillLines(mods)).ToList() : []
        };

        static int Plausible(int x) => x is > 0 and < 10000 ? x : 0;
    }

    private static int SocketsFilled(Entity item)
    {
        try { return item.TryGetComponent<Sockets>(out var s) ? Math.Clamp((s.SocketedItems ?? []).Count(x => x?.ItemEntity is { Address: not 0 }), 0, 6) : 0; }
        catch (Exception) { return 0; }
    }

    /// <summary>What socketed runes add: from the enchantments of the item or, if there are none, from the names of the runes in the sockets.</summary>
    private List<string> Runes(Entity item, Mods mods, string itemClass)
    {
        try
        {
            var texts = ModTexts(ListOf(() => mods.EnchantedMods)).SelectMany(x => x.Split('\n')).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (texts.Count > 0 || !item.TryGetComponent<Sockets>(out var sockets)) return texts;
            return (sockets.SocketedItems ?? []).Select(x => x?.ItemEntity).Where(x => x is { Address: not 0 })
                .SelectMany(x => TradeMods.FromRune(x.TryGetComponent<Base>(out var b) ? b.Name : null, itemClass)).ToList();
        }
        catch (Exception) { return []; }
    }

    /// <summary>Skills granted by a sceptre, staff or shield. Only for Path of Building, therefore not among the mods. The calculation core fills in the name.</summary>
    private static IEnumerable<string> GrantedSkillLines(Mods mods) => ListOf(() => mods.GrantedSkills).Where(s => s is { Address: not 0, Path: not null })
        .Select(s => $"GrantsSkillId: {s.Path.Split('@')[0]}|{(s.TryGetComponent<SkillGem>(out var g) ? Math.Clamp(g.Level, 1, 40) : 0)}").Distinct();

    [GeneratedRegex(@"(?<=\d),(?=\d)")]
    private static partial Regex CommaRegex();

    // Every mod on its own: the translation of the tool fails for mods it does not know yet (game newer than tool).
    // Such a mod is skipped, all others are kept.
    private List<string> ModLines(Mods mods, bool withEnchants)
    {
        var lines = ModTexts(ListOf(() => mods.ImplicitMods).Concat(ListOf(() => mods.ExplicitMods)).Concat(withEnchants ? ListOf(() => mods.EnchantedMods) : []).Concat(ListOf(() => mods.CorruptionImplicitMods)));

        if (lines.Count == 0) // second way: finished texts
            lines = new[] { ListOf(() => mods.HumanImpStats), ListOf(() => mods.HumanStats), withEnchants ? ListOf(() => mods.EnchantedStats) : [], ListOf(() => mods.FracturedStats) }.SelectMany(x => x).ToList();
        return lines.Where(x => !string.IsNullOrWhiteSpace(x)).SelectMany(x => x.Split('\n')).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
    }

    private List<string> ModTexts(IEnumerable<ItemMod> mods)
    {
        var lines = new List<string>();
        foreach (var mod in mods)
        {
            try
            {
                // On a German Windows the tool writes "1,2" instead of "1.2"
                if (mod?.Translation is { } text) lines.Add(CommaRegex().Replace(text, "."));
            }
            catch (Exception)
            {
                if (_unreadable.Add(mod.RawName ?? "?")) _log($"Mod skipped, the tool cannot translate it: {mod.RawName}");
            }
        }

        return lines;
    }

    private static List<T> ListOf<T>(Func<List<T>> read)
    {
        try { return read() ?? []; }
        catch (Exception) { return []; }
    }

    public long ModHash(Entity item) => item.TryGetComponent<Mods>(out var mods) ? mods.Hash : 0;

    /// <summary>Whether this item, found under the mouse, lies on the ground.</summary>
    public bool IsOnGround(Entity item) =>
        Game.IngameState.IngameUi.ItemsOnGroundLabelElement?.ItemOnHover is { Address: not 0 } ground && ground.TryGetComponent<WorldItem>(out var w) && w.ItemEntity?.Address == item.Address;

    /// <summary>Worn items by slot ("Helm1", "Ring2"). The names are the same as in the build file.</summary>
    public Dictionary<string, Entity> Worn()
    {
        var result = new Dictionary<string, Entity>();
        foreach (var h in Game.IngameState.ServerData?.PlayerInventories ?? [])
            if (h is { TypeId: >= InventoryNameE.BodyArmour1 and <= InventoryNameE.Belt1 or InventoryNameE.Weapon2 or InventoryNameE.Offhand2 } &&
                h.Inventory is { Address: not 0 } inv && inv.ItemCount is > 0 and < 5 && inv.Items?.FirstOrDefault() is { Address: not 0 } item)
                result.TryAdd(h.TypeId.ToString(), item);
        return result;
    }

    public string ClassOfBase(string name)
    {
        if (_classes == null)
        {
            var classes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var type in Game.Files.BaseItemTypes.Contents.Values)
                if (type is { BaseName.Length: > 0, ClassName.Length: > 0 } && GearLogic.SlotNames(type.ClassName) != null)
                    classes.TryAdd(type.BaseName, type.ClassName);
            if (classes.Count == 0) return null;
            _classes = classes;
        }

        return _classes.GetValueOrDefault(name);
    }

    private static string ClassFromPath(string path) =>
        path.Contains("/Helmets/") ? "Helmet" : path.Contains("/Gloves/") ? "Gloves" : path.Contains("/Boots/") ? "Boots"
        : path.Contains("/BodyArmours/") ? "Body Armour" : path.Contains("/Shields/") ? "Shield" : path.Contains("/Foci") ? "Focus"
        : path.Contains("/Rings/") ? "Ring" : path.Contains("/Amulets/") ? "Amulet" : path.Contains("/Belts/") ? "Belt" : null;

    public string Diagnose(BuildFile build, EquippedCharacter c)
    {
        var sb = new StringBuilder("Diagnostics\n");
        DiagnoseCharacter(sb, build, c);
        Attempt("Diagnostics resistances", () => sb.AppendLine("Resistances: " + RawResistances()));
        Attempt("Diagnostics defences", () => sb.AppendLine("Defences: " + RawDefences()));
        Attempt("Diagnostics minions", () => sb.AppendLine("Summoned: " + string.Join(", ", Summons().GroupBy(x => x).Select(g => $"{g.Count()} x {g.Key.Path} by '{g.Key.Skill}' ({g.Key.Kind ?? "not bound"})"))));
        Attempt("Diagnostics gear", () =>
        {
            foreach (var h in Game.IngameState.ServerData.PlayerInventories.Where(x => x?.TypeId == InventoryNameE.MainInventory1))
            foreach (var item in (h.Inventory?.Items ?? []).Take(12))
                if (BaseType(item?.Path) is { } b && item.TryGetComponent<Mods>(out var m))
                    sb.AppendLine($"Item {b.Name} class '{b.ItemClass}' level {m.RequiredLevel} identified {m.Identified}: {string.Join(" | ", ModLines(m, true))}");
        });
        return sb.ToString();
    }
}
