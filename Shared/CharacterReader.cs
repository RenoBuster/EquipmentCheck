using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ExileCore2;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.Elements;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;

namespace PluginShared;

/// <summary>Reads what both plugins need from the game: name, level, passives, gems. Writes nothing and triggers no input.</summary>
public abstract partial class CharacterReader(GameController gc, Action<string, Exception> error, Action<string> message)
{
    private readonly Dictionary<int, string> _passiveIds = [];
    private readonly Dictionary<string, (string ItemClass, string Name)> _bases = [];
    private Dictionary<string, string> _gemNames;
    private Dictionary<string, string> _passiveNames;
    private BuildFile _reported;
    private string _lastCharacter;

    /// <summary>Supports per skill, filled from the sockets and, more accurately, from the skill panel.</summary>
    protected readonly Dictionary<string, HashSet<string>> SupportsBySkill = [];

    /// <summary>Skills the skill panel shows without a gem: from the ascendancy or an item.</summary>
    private readonly HashSet<string> _skillsWithoutGem = [];

    protected GameController Game => gc;

    /// <summary>Language of the game data: "en", "de", "other", or null while unknown.</summary>
    public string ClientLanguage { get; private set; }

    public void DetectLanguage() =>
        ClientLanguage ??= Texts.DetectClient(path => gc.Files.BaseItemTypes.Translate(path)?.BaseName);

    /// <summary>Fills the common part of a snapshot. False if there is no player yet.</summary>
    protected bool ReadInto(Character c)
    {
        if (gc.Player?.TryGetComponent<Player>(out var player) != true) return false;
        c.Name = player.PlayerName ?? "";
        c.Level = Math.Max(1, player.Level);
        if (c.Name != _lastCharacter)
        {
            SupportsBySkill.Clear(); // Sockets belong to the previous character
            _skillsWithoutGem.Clear();
            _lastCharacter = c.Name;
        }

        Attempt("Free points", () => c.FreePoints = Math.Clamp(gc.IngameState.IngameUi.GameUI?.UnusedPassivePointsAmount ?? 0, 0, 200));
        Attempt("Passives", () => c.Passives = ReadPassives());
        Attempt("Gems", () => c.Gems = ReadGems());
        c.SkillsWithKnownSupports = [.. SupportsBySkill.Keys];
        c.Gems?.AddRange(_skillsWithoutGem.Where(k => c.Gems.All(g => g.Key != k)).Select(k => new OwnedGem(k, 0, false)).ToList());
        if (c.Gems != null)
            foreach (var (skill, supports) in SupportsBySkill)
            foreach (var s in supports.Where(s => !c.Gems.Any(x => x.Key == s && x.Parent == skill)))
                c.Gems.Add(new OwnedGem(s, 0, false, skill));
        return true;
    }

    private HashSet<string> ReadPassives()
    {
        var ids = gc.IngameState.ServerData?.PassiveSkillIds;
        if (ids == null) return null;
        var result = new HashSet<string>(PassiveIds.Same);
        foreach (var id in ids)
        {
            if (!_passiveIds.TryGetValue(id, out var name))
            {
                name = gc.Files.PassiveSkills.GetPassiveSkillByPassiveId(id)?.Id;
                if (string.IsNullOrEmpty(name)) continue;
                _passiveIds[id] = name;
            }

            result.Add(name);
        }

        return result;
    }

    private List<OwnedGem> ReadGems()
    {
        var inventories = gc.IngameState.ServerData?.PlayerInventories;
        if (inventories == null) return null;
        var result = new List<OwnedGem>();
        foreach (var holder in inventories)
        {
            var inventory = holder?.Inventory;
            if (inventory == null || inventory.Address == 0 || inventory.ItemCount is <= 0 or > 500) continue;
            var loose = holder.TypeId is InventoryNameE.MainInventory1 or InventoryNameE.Cursor1;
            foreach (var item in inventory.Items ?? [])
            {
                if (item is not { Address: not 0 } || !IsGem(item.Path)) continue;
                var key = GemKey.From(item.Path);
                if (IsPlaceholder(key)) continue;
                result.Add(new OwnedGem(key, item.TryGetComponent<SkillGem>(out var gem) ? gem.Level : 0, loose));
                if (key.StartsWith("supportgem") || !item.TryGetComponent<Sockets>(out var sockets)) continue;
                var supports = (sockets.SocketedItems ?? []).Select(x => x?.ItemEntity)
                    .Where(x => x is { Address: not 0 } && IsGem(x.Path)).Select(x => GemKey.From(x.Path)).ToHashSet();
                // Do not take an empty answer for "no supports", the skill panel knows better
                if (supports.Count > 0 && !loose) SupportsBySkill[key] = supports;
                result.AddRange(supports.Select(x => new OwnedGem(x, 0, false, key)));
            }
        }

        // Finding nothing rather means "unreadable" than "not a single gem"
        return result.Count > 0 || SupportsBySkill.Count > 0 ? result : null;
    }

    /// <summary>Empty skill slots, the unarmed attack and uncut gems are nothing you have equipped.</summary>
    protected static bool IsPlaceholder(string key) => key == "skillgemunusable" || key.StartsWith("skillgemuncut") || key.StartsWith("skillgemplayerdefault");

    /// <summary>Reported by the skill panel while it is open. The most accurate source for support gems.</summary>
    public void RememberSockets(string skillKey, IEnumerable<string> supports) => SupportsBySkill[skillKey] = supports.Where(x => x.Length > 0).ToHashSet();

    /// <summary>Reported by the skill panel: the character has this skill, although no gem shows it.</summary>
    public void RememberSkill(string skillKey) => _skillsWithoutGem.Add(skillKey);

    public static bool IsGem(string path) =>
        path != null && (path.Contains("/SkillGem", StringComparison.OrdinalIgnoreCase) || path.Contains("/SupportGem", StringComparison.OrdinalIgnoreCase));

    public string GemName(string key)
    {
        if (_gemNames == null)
        {
            gc.Files.SkillGems.ReloadIfEmptyOrZero();
            var names = new Dictionary<string, string>();
            foreach (var gem in gc.Files.SkillGems.EntriesList)
                if (gem?.ItemType is { Metadata: { Length: > 0 } path, BaseName: { Length: > 0 } name })
                    names.TryAdd(GemKey.From(path), name);
            if (names.Count == 0) return null;
            _gemNames = names;
        }

        return _gemNames.GetValueOrDefault(key);
    }

    public void NameBuild(BuildFile build)
    {
        foreach (var p in build.Passives) p.Name ??= GameName(p.Id);
        ReportMissingNames(build);
        foreach (var s in build.Skills)
        {
            s.Name ??= GemName(s.Key);
            foreach (var u in s.Supports) u.Name ??= GemName(u.Key);
        }
    }

    public string PassiveName(string id) => GameName(id) ?? PassiveNames.Substitute(id, null);

    private string GameName(string id)
    {
        if (NullIfEmpty(gc.Files.PassiveSkills.GetPassiveSkillById(id)?.Name) is { } direct) return direct;
        if (_passiveNames == null)
        {
            gc.Files.PassiveSkills.ReloadIfEmptyOrZero();
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in gc.Files.PassiveSkills.EntriesList)
                if (p?.Id is { Length: > 0 } pid && NullIfEmpty(p.Name) is { } name)
                    names.TryAdd(pid.TrimEnd('_'), name);
            if (names.Count == 0) return null; // Table not loaded yet, try again later
            _passiveNames = names;
        }

        return _passiveNames.GetValueOrDefault(id.TrimEnd('_'));
    }

    // Once per build into the log, so missing names can be traced without asking
    private void ReportMissingNames(BuildFile build)
    {
        if (_passiveNames == null || build == _reported) return;
        _reported = build;
        var missing = build.Passives.Where(x => x.Name == null).Select(x => x.Id).ToList();
        if (missing.Count > 0) message($"{missing.Count} passives have no name in the game data ({_passiveNames.Count} names known): {string.Join(", ", missing.Take(30))}");
    }

    public Entity ItemUnderMouse()
    {
        var hover = gc.IngameState.UIHover is { Address: not 0 } h ? h : gc.IngameState.UIHoverElement;
        if (hover is not { Address: not 0 }) return null;
        var item = hover.AsObject<HoverItemIcon>()?.Item;
        if (item is { Address: not 0, IsValid: true } && item.Path?.StartsWith("Metadata/Items", StringComparison.OrdinalIgnoreCase) == true) return item;
        var ground = gc.IngameState.IngameUi.ItemsOnGroundLabelElement?.ItemOnHover;
        return ground is { Address: not 0 } && ground.TryGetComponent<WorldItem>(out var w) && w.ItemEntity is { Address: not 0 } i ? i : null;
    }

    protected (string ItemClass, string Name)? BaseType(string path)
    {
        if (string.IsNullOrEmpty(path) || !path.StartsWith("Metadata/Items", StringComparison.OrdinalIgnoreCase)) return null;
        if (_bases.TryGetValue(path, out var baseType)) return baseType;
        var type = gc.Files.BaseItemTypes.Translate(path);
        if (type == null) return null;
        return _bases[path] = (type.ClassName ?? "", type.BaseName ?? "");
    }

    protected void DiagnoseCharacter(StringBuilder sb, BuildFile build, Character c)
    {
        sb.AppendLine($"Level {c?.Level}, free points {c?.FreePoints}, allocated passives {c?.Passives?.Count.ToString() ?? "unreadable"}, gems {c?.Gems?.Count.ToString() ?? "unreadable"}, client language {ClientLanguage ?? "unknown"}, gem tiers known {GemTiers.Count}");
        sb.AppendLine($"Tables: passives {gc.Files.PassiveSkills.EntriesList?.Count}, gems {_gemNames?.Count.ToString() ?? "empty"}");
        if (build != null)
        {
            sb.AppendLine("Passives without name: " + string.Join(", ", build.Passives.Where(x => x.Name == null).Select(x => x.Id).Take(20)));
            sb.AppendLine("Gems without name: " + string.Join(", ", build.Skills.Cast<GemEntry>().Concat(build.Skills.SelectMany(x => x.Supports)).Where(x => x.Name == null).Select(x => x.Id).Distinct().Take(20)));
        }

        foreach (var gem in c?.Gems ?? []) sb.AppendLine($"Gem {gem.Key} Level {gem.Level} {(gem.InInventory ? "in inventory" : "socketed")} {(gem.Parent == null ? "" : "in " + gem.Parent)}");
        Attempt("Diagnostics inventories", () =>
        {
            foreach (var h in gc.IngameState.ServerData.PlayerInventories.Where(x => x?.Inventory is { Address: not 0, ItemCount: > 0 and < 500 }))
                sb.AppendLine($"Inventory {h.Id}/{h.TypeId} type {h.Inventory.InventType} slot {h.Inventory.InventSlot}: {h.Inventory.ItemCount} items, e.g. {h.Inventory.Items?.FirstOrDefault()?.Path}");
        });
    }

    protected void Attempt(string area, Action action)
    {
        try { action(); }
        catch (Exception ex) { error(area, ex); }
    }

    private static string NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
