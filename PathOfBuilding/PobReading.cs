using System;
using System.Collections.Generic;
using System.Linq;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PluginShared;

namespace EquipmentCheck;

// What the calculation core needs to know about the character: passives, gems with supports, gear, jewels and the values it has to match
public partial class GearReader
{
    public record PobData(JObject Data, string Fingerprint, string Gems);

    // Kind ("spectre", "beast") to the monsters last seen. They stay known while they are dead or the player is in town
    private readonly Dictionary<string, List<string>> _summoned = [];
    private string _summonedFor;

    /// <summary>Null if something important is unreadable right now. Then the last state stays valid.</summary>
    /// <param name="skill">Wanted main skill, null: the one with the most damage</param>
    public PobData ReadForPob(BuildFile build, EquippedCharacter c, Dictionary<string, ItemData> worn, string skill)
    {
        if (c?.Passives is not { Count: > 0 } || worn is not { Count: > 0 }) return null;
        var gems = PobGems();
        if (gems.Count == 0) return null;

        var data = new JObject
        {
            ["level"] = c.Level,
            ["passives"] = new JArray(c.Passives.Where(p => !p.StartsWith("QuestFlag", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)),
            ["weaponSets"] = WeaponSets(build, c.Passives),
            ["class"] = ClassOf(Game.Player?.Path),
            ["ascendancy"] = string.IsNullOrEmpty(build?.Ascendancy) ? null : build.Ascendancy,
            ["weaponSet"] = worn.ContainsKey("Weapon1") || !worn.ContainsKey("Weapon2") ? 1 : 2,
            ["gems"] = gems,
            ["monsters"] = Monsters(gems),
            ["items"] = new JArray(worn.Where(x => x.Value != null && PobText.SlotNames.ContainsKey(x.Key)).OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => new JObject { ["slot"] = PobText.SlotNames[x.Key], ["text"] = PobText.From(x.Value) })),
            ["jewels"] = PobJewels(),
            ["main"] = skill,
            ["export"] = true
        };
        // Life, resistances and attributes vary in combat. They are therefore not part of the fingerprint
        var fingerprint = data.ToString(Formatting.None);
        data["stats"] = PobStats(c);
        return new PobData(data, fingerprint, gems.ToString(Formatting.None) + skill);
    }

    // Which point belongs to which weapon set is only in the build, not in the game. The guide must be about this character for that
    private static JObject WeaponSets(BuildFile build, ISet<string> own)
    {
        var planned = (build?.Passives ?? []).Where(p => own.Contains(p.Id)).DistinctBy(p => p.Id).ToList();
        return planned.Count < own.Count * 0.7 ? [] : new JObject(planned.Where(p => p.WeaponSet is 1 or 2).Select(p => new JProperty(p.Id, p.WeaponSet)));
    }

    /// <summary>The figure reveals the class, also before the first ascendancy point. Null: unknown.</summary>
    private static string ClassOf(string figure) => figure?.Split('@')[0].Split('/')[^1].ToLowerInvariant() switch
    {
        "intfour" => "Witch", "intfourb" => "Sorceress", "dexfour" => "Ranger", "dexfourb" => "Huntress", "strfour" or "strfourb" => "Warrior",
        "strdexfour" or "strdexfourb" => "Mercenary", "dexintfour" or "dexintfourb" => "Monk", "strintfour" or "strintfourb" => "Druid", _ => null
    };

    private JArray PobGems()
    {
        var list = new JArray();
        foreach (var holder in Game.IngameState.ServerData?.PlayerInventories ?? [])
        {
            if (holder?.Inventory is not { Address: not 0, ItemCount: > 0 and < 500 } inventory || holder.TypeId is InventoryNameE.MainInventory1 or InventoryNameE.Cursor1) continue;
            foreach (var item in inventory.Items ?? [])
            {
                if (item is not { Address: not 0 } || !IsGem(item.Path)) continue;
                var key = GemKey.From(item.Path);
                if (key.StartsWith("supportgem") || IsPlaceholder(key)) continue;
                var supports = item.TryGetComponent<Sockets>(out var sockets)
                    ? (sockets.SocketedItems ?? []).Select(x => x?.ItemEntity).Where(x => x is { Address: not 0 } && IsGem(x.Path)).Select(PobGem).ToList() : [];
                // The skill panel knows the supports even when the sockets read as empty
                if (supports.Count == 0 && SupportsBySkill.TryGetValue(key, out var remembered)) supports = remembered.Order(StringComparer.Ordinal).Select(s => new JObject { ["id"] = s, ["level"] = 1 }).ToList();
                var gem = PobGem(item);
                gem["supports"] = new JArray(supports);
                list.Add(gem);
            }
        }

        return list;
    }

    /// <summary>Which monsters the player bound to Spectre and beast gems. The gem does not tell, only the monsters that are there.</summary>
    private JObject Monsters(JArray gems)
    {
        var name = Game.Player?.TryGetComponent<Player>(out var p) == true ? p.PlayerName : null;
        if (name != _summonedFor) _summoned.Clear();
        _summonedFor = name;
        if (!gems.Any(g => KindOfSummon((string)g["id"]) != null)) return [];
        foreach (var g in Summons().Where(x => x.Kind != null).GroupBy(x => x.Kind))
            _summoned[g.Key] = g.Select(x => x.Path).Distinct().Order(StringComparer.Ordinal).ToList();
        return new JObject(_summoned.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new JProperty(x.Key, new JArray(x.Value))));
    }

    private IEnumerable<(string Skill, string Kind, string Path)> Summons()
    {
        if (Game.Player?.TryGetComponent<Actor>(out var actor) != true) yield break;
        foreach (var skill in ListOf(() => actor.ActorSkills))
        {
            var skillName = $"{skill?.InternalName} {skill?.Name}";
            foreach (var one in ListOf(() => skill?.DeployedObjects))
                if (one?.Entity is { Address: not 0, Path: { Length: > 0 } path }) yield return (skillName.Trim(), KindOfSummon(skillName), path.Split('@')[0]);
        }
    }

    private static string KindOfSummon(string name) => name == null ? null : name.Contains("spectre", StringComparison.OrdinalIgnoreCase) ? "spectre"
        : name.Contains("beast", StringComparison.OrdinalIgnoreCase) || name.Contains("companion", StringComparison.OrdinalIgnoreCase) ? "beast" : null;

    private static JObject PobGem(Entity item) => new()
    {
        ["id"] = item.Path.Split('@')[0], ["level"] = item.TryGetComponent<SkillGem>(out var g) ? Math.Max(1, g.Level) : 1,
        ["quality"] = item.TryGetComponent<Quality>(out var q) ? Math.Clamp(q.ItemQuality, 0, 50) : 0
    };

    private JArray PobJewels()
    {
        var list = new JArray();
        foreach (var holder in (Game.IngameState.ServerData?.PlayerInventories ?? []).Where(h => h?.TypeId == InventoryNameE.PassiveJewels1 && h.Inventory is { Address: not 0, ItemCount: > 0 and < 100 }))
            foreach (var slotId in holder.Inventory.InventorySlotItems ?? [])
            {
                if (slotId?.Item is not { Address: not 0 } item || BaseType(item.Path) is not { } baseType || !item.TryGetComponent<Mods>(out var mods) || !mods.Identified) continue;
                var text = PobText.From(new ItemData("Jewel", baseType.Name, mods.ItemRarity == ItemRarity.Unique ? mods.UniqueName ?? "" : "", 0, ModLines(mods, true)));
                // The column in the jewel inventory tells which socket of the tree the jewel is in
                list.Add(new JObject { ["x"] = slotId.PosX, ["text"] = text });
            }

        return list;
    }

    private JObject PobStats(EquippedCharacter c)
    {
        var values = new JObject();
        if (Game.Player?.TryGetComponent<Player>(out var p) == true && p.Strength + p.Dexterity + p.Intelligence is > 0 and < 10000) (values["str"], values["dex"], values["int"]) = (p.Strength, p.Dexterity, p.Intelligence);
        if (c.Defences is { } w) (values["life"], values["es"]) = (w.Life, w.Shield);
        if (c.Resistance is { } r)
            foreach (var e in Resistances.All) values[e] = r.Has.GetValueOrDefault(e);
        if (Game.Player?.TryGetComponent<Life>(out var l) == true && l.SpiritPerWeaponSet is { Count: > 0 } sets && sets.Values.Select(s => s.Max).Max() is > 0 and < 5000 and var spirit) values["spirit"] = spirit;
        else if (Game.Player?.Stats is { } s && s.GetValueOrDefault(GameStat.SpiritReserved) + s.GetValueOrDefault(GameStat.SpiritUnreserved) is > 0 and < 5000 and var sum) values["spirit"] = sum;
        return values;
    }
}
