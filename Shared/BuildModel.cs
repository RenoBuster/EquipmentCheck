using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static PluginShared.Texts;

namespace PluginShared;

/// <summary>Ids of passives. Some end in underscores that other tables and files leave out, so these do not count.</summary>
public static class PassiveIds
{
    public static readonly IEqualityComparer<string> Same = new Comparer();

    private sealed class Comparer : IEqualityComparer<string>
    {
        public bool Equals(string a, string b) => string.Equals(a?.TrimEnd('_'), b?.TrimEnd('_'), StringComparison.OrdinalIgnoreCase);
        public int GetHashCode(string id) => StringComparer.OrdinalIgnoreCase.GetHashCode(id.TrimEnd('_'));
    }
}

// Mirror of the game's .build file, format: https://www.pathofexile.com/developer/docs/game. It is only read, never written.
// Passives, skills and supports may be an object or just the id, a level may be a range or a single number.
public partial class BuildFile
{
    [JsonProperty("name")] public string Name = "";
    [JsonProperty("author")] public string Author = "";
    [JsonProperty("description")] public string Description = "";
    [JsonProperty("ascendancy")] public string Ascendancy = "";
    [JsonProperty("passives")] public List<PassiveEntry> Passives = [];
    [JsonProperty("skills")] public List<SkillEntry> Skills = [];
    [JsonProperty("inventory_slots")] public List<SlotEntry> Slots = [];

    [JsonIgnore] public List<PassiveEntry> MainTree = [];
    [JsonIgnore] public List<PassiveEntry> AscendancyPoints = [];
    [JsonIgnore] public Dictionary<string, PassiveEntry> PassiveById = new(PassiveIds.Same);
    [JsonIgnore] public Dictionary<string, SkillEntry> SkillByKey = [];
    [JsonIgnore] public Dictionary<string, List<(SkillEntry Skill, SupportEntry Support)>> SupportByKey = [];
    /// <summary>Set once the skills that come from passives have been added.</summary>
    [JsonIgnore] public bool HasGrantedSkills;

    public static BuildFile Load(string path)
    {
        // Generous sharing, so the game can write or delete the file at any time
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static BuildFile Parse(string json)
    {
        var build = JsonConvert.DeserializeObject<BuildFile>(json, new EntryReader(), new LevelReader()) ?? throw new InvalidDataException("File is empty");
        build.Passives = (build.Passives ?? []).Where(x => !string.IsNullOrEmpty(x?.Id)).ToList();
        build.Skills = (build.Skills ?? []).Where(x => !string.IsNullOrEmpty(x?.Id)).ToList();
        build.Slots = (build.Slots ?? []).Where(x => !string.IsNullOrEmpty(x?.InventoryId)).ToList();

        // The order in the file is the order of the steps, the start level comes first
        build.MainTree = build.Passives.Where(x => !x.IsAscendancy).OrderBy(x => x.From).ToList();
        build.AscendancyPoints = build.Passives.Where(x => x.IsAscendancy).OrderBy(x => x.From).ToList();
        foreach (var list in new[] { build.MainTree, build.AscendancyPoints })
            for (var i = 0; i < list.Count; i++)
                list[i].Step = StepFromNote(list[i].Note) is > 0 and var nr ? nr : i + 1;

        foreach (var p in build.Passives) build.PassiveById.TryAdd(p.Id, p);
        foreach (var p in build.Passives) p.FromLevel = PassiveNames.LevelFromNote(p.Note) is > 0 and var removed ? removed : p.From;
        for (var i = 1; i < build.Passives.Count; i++)
            build.Passives[i].NameFromNote = PassiveNames.NextFromNote(build.Passives[i - 1].Note);
        foreach (var s in build.Skills)
        {
            s.Supports = (s.Supports ?? []).Where(x => !string.IsNullOrEmpty(x?.Id)).ToList();
            build.Register(s);
        }

        return build;
    }

    /// <summary>Makes a skill and its supports known by their keys.</summary>
    public void Register(SkillEntry s)
    {
        SkillByKey.TryAdd(s.Key, s);
        foreach (var u in s.Supports)
        {
            if (!SupportByKey.TryGetValue(u.Key, out var list)) SupportByKey[u.Key] = list = [];
            list.Add((s, u));
        }
    }

    /// <summary>A stand-in for players without a build file: the skills and supports they have socketed.</summary>
    public static BuildFile FromGems(string name, IEnumerable<OwnedGem> gems)
    {
        var all = (gems ?? []).Where(g => !g.InInventory).ToList();
        var skills = all.Where(g => g.Parent == null && !g.Key.StartsWith("supportgem")).DistinctBy(g => g.Key)
            .Select(g => new { id = g.Key, level_interval = new[] { 1, 100 }, support_skills = all.Where(s => s.Parent == g.Key).Select(s => new { id = s.Key, level_interval = new[] { 1, 100 } }) });
        return Parse(JsonConvert.SerializeObject(new { name, skills, passives = Array.Empty<object>(), inventory_slots = Array.Empty<object>() }));
    }

    private static int StepFromNote(string note) => StepRegex().Match(Markup.PlainText(note)) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

    [GeneratedRegex(@"^(?:Allocation )?Step #?(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex StepRegex();
}

/// <summary>An entry that is only an id ("melee17") means the same as an object with nothing but this id.</summary>
public class EntryReader : JsonConverter
{
    public override bool CanWrite => false;
    public override bool CanConvert(Type type) => type == typeof(PassiveEntry) || type == typeof(SkillEntry) || type == typeof(SupportEntry);
    public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();

    public override object ReadJson(JsonReader reader, Type type, object existing, JsonSerializer serializer)
    {
        var entry = Activator.CreateInstance(type);
        if (reader.TokenType == JsonToken.StartObject) serializer.Populate(reader, entry);
        else if (reader.TokenType != JsonToken.String) reader.Skip(); // without an id the entry is dropped later
        else if (entry is PassiveEntry p) p.Id = (string)reader.Value;
        else if (entry is GemEntry g) g.Id = (string)reader.Value;
        return entry;
    }
}

/// <summary>[10, 40] or just 10, which means from level 10 on. Anything unreadable means: always.</summary>
public class LevelReader : JsonConverter<int[]>
{
    public override bool CanWrite => false;
    public override void WriteJson(JsonWriter writer, int[] value, JsonSerializer serializer) => throw new NotSupportedException();

    public override int[] ReadJson(JsonReader reader, Type type, int[] existing, bool hasExisting, JsonSerializer serializer)
    {
        var token = JToken.Load(reader);
        var numbers = (token is JArray list ? list : new JArray(token)).Select(x => double.TryParse((x as JValue)?.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, out var v) ? (int?)Math.Clamp(v, 0, 1000) : null).ToArray();
        return numbers.Length == 0 || numbers.Any(x => x == null) ? null : numbers.Select(x => x.Value).ToArray();
    }
}

public abstract class LevelEntry
{
    [JsonProperty("level_interval")] public int[] Level;
    [JsonProperty("additional_text")] public string Note = "";

    [JsonIgnore] public int From => Level is { Length: > 0 } ? Level[0] : 1;
    [JsonIgnore] public int To => Level is { Length: > 1 } ? Level[1] : 100;
    public bool IsActive(int level) => level >= From && level <= To;
    [JsonIgnore] public string Range => To >= 100 ? From <= 1 ? L("always", "immer") : L($"from level {From}", $"ab Level {From}") : $"Level {From}-{To}";
}

public class PassiveEntry : LevelEntry
{
    [JsonProperty("id")] public string Id = "";
    [JsonProperty("weapon_set")] public int? WeaponSet;
    [JsonIgnore] public int Step;
    [JsonIgnore] public string Name;
    [JsonIgnore] public bool IsAscendancy => Id.StartsWith("Ascendancy", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public string NameFromNote;

    /// <summary>Real level of the point. The interval in the file often starts earlier, so the next step is visible in time.</summary>
    [JsonIgnore] public int FromLevel;

    [JsonIgnore]
    public string LevelHint => FromLevel <= 1 ? L("planned", "geplant") : IsAscendancy
        ? L($"trial, area level {FromLevel}", $"Prüfung, Gebietslevel {FromLevel}")
        : L($"level {FromLevel}", $"Level {FromLevel}");

    private (string Name, bool German, string Text) _display;

    [JsonIgnore]
    public string Display
    {
        get
        {
            if (_display.Text == null || _display.Name != Name || _display.German != German) _display = (Name, German, CreateDisplay());
            return _display.Text;
        }
    }

    private string CreateDisplay()
    {
        var name = !string.IsNullOrWhiteSpace(Name) ? Name : NameFromNote;
        if (string.IsNullOrWhiteSpace(name)) return PassiveNames.Substitute(Id, Note);
        return PassiveNames.Choice(Markup.PlainText(Note)) is { } choice && !name.Contains(choice, StringComparison.OrdinalIgnoreCase) ? $"{name}: {choice}" : name;
    }

    [JsonIgnore] public string WeaponSetText => WeaponSet is > 0 ? L($" (weapon set {WeaponSet})", $" (Waffenset {WeaponSet})") : "";
}

public abstract class GemEntry : LevelEntry
{
    private string _key;
    [JsonProperty("id")] public string Id = "";
    [JsonIgnore] public string Key => _key ??= GemKey.From(Id);
    [JsonIgnore] public string Name;
    [JsonIgnore] public string Display => string.IsNullOrEmpty(Name) ? GemKey.Readable(Id) : Name;
}

public class SkillEntry : GemEntry
{
    [JsonProperty("support_skills")] public List<SupportEntry> Supports = [];
    [JsonIgnore] public bool IsFromAscendancy => FromPassive != null || Key.StartsWith("skillgemascendancy");
    /// <summary>The file does not list the skill, only the passive that grants it. What its note does not mention is not wrong.</summary>
    [JsonIgnore] public PassiveEntry FromPassive;
}

public class SupportEntry : GemEntry;

public class SlotEntry : LevelEntry
{
    [JsonProperty("inventory_id")] public string InventoryId = "";
    [JsonProperty("slot_x")] public int X;
    [JsonProperty("unique_name")] public string UniqueName;

    [JsonIgnore]
    public string Display => InventoryId switch
    {
        "Weapon1" => L("Weapon", "Waffe"), "Offhand1" => L("Off hand", "Nebenhand"),
        "Weapon2" => L("Weapon (set 2)", "Waffe (Set 2)"), "Offhand2" => L("Off hand (set 2)", "Nebenhand (Set 2)"),
        "Helm1" => L("Helmet", "Helm"), "BodyArmour1" => L("Body armour", "Rüstung"), "Gloves1" => L("Gloves", "Handschuhe"),
        "Boots1" => L("Boots", "Stiefel"), "Belt1" => L("Belt", "Gürtel"),
        "Amulet1" => L("Amulet", "Amulett"), "Ring1" => L("Left ring", "Ring links"), "Ring2" => L("Right ring", "Ring rechts"),
        "Flask1" => X == 0 ? L("Life flask", "Lebensflask") : L("Mana flask", "Manaflask"),
        "Flask2" => L("Mana flask", "Manaflask"),
        "Trinket1" => L("Charm", "Talisman") + $" {Math.Max(1, X - 1)}",
        "Charm1" => L("Charm", "Talisman") + $" {X + 1}",
        _ => InventoryId
    };
}

public static partial class GemKey
{
    // The files mix "Items/Gem/", "Items/Gems/" and "items/Gems/": only the last part counts
    public static string From(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        var end = path.IndexOf('@');
        if (end >= 0) path = path[..end];
        return path[(path.LastIndexOf('/') + 1)..].ToLowerInvariant();
    }

    public static string Readable(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        foreach (var prefix in new[] { "SkillGemAscendancy", "SkillGem", "SupportGem" })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { name = name[prefix.Length..]; break; }
        name = Separator().Replace(name, " ");
        return Regex.Replace(Regex.Replace(Regex.Replace(name, " One$", " I"), " Two$", " II"), " Three$", " III");
    }

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex Separator();
}
