using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static PluginShared.Texts;

namespace PluginShared;

// Writes a Path of Building build in the game's .build format: https://www.pathofexile.com/developer/docs/game
public partial class PobBuild
{
    // From src/Data/InventorySlots.lua of Path of Building. Charms are in the row of the flasks
    private static readonly Dictionary<string, (string Id, int X)> Slots = new()
    {
        ["Weapon 1"] = ("Weapon1", 0), ["Weapon 2"] = ("Offhand1", 0), ["Weapon 1 Swap"] = ("Weapon2", 0), ["Weapon 2 Swap"] = ("Offhand2", 0), ["Helmet"] = ("Helm1", 0), ["Body Armour"] = ("BodyArmour1", 0),
        ["Gloves"] = ("Gloves1", 0), ["Boots"] = ("Boots1", 0), ["Amulet"] = ("Amulet1", 0), ["Ring 1"] = ("Ring1", 0), ["Ring 2"] = ("Ring2", 0), ["Belt"] = ("Belt1", 0),
        ["Flask 1"] = ("Flask1", 0), ["Flask 2"] = ("Flask1", 1), ["Charm 1"] = ("Flask1", 2), ["Charm 2"] = ("Flask1", 3), ["Charm 3"] = ("Flask1", 4)
    };

    /// <param name="link">Where the build comes from. Null: pasted as a code</param>
    public string ToBuildFile(Choice choice, string name, string link)
    {
        Remarks.Clear();
        List<Part<Tree>> trees;
        List<Part<GemSet>> gems;
        List<Part<GearSet>> gear;
        if (choice.Tree < 0)
        {
            trees = Steps();
            gems = Along(_gems, x => x.Title, _activeGems, trees, "Gems");
            gear = Along(_gear, x => x.Title, _activeGear, trees, L("Gear", "Ausrüstung"));
        }
        else
        {
            var tree = _trees[choice.Tree];
            List<Part<T>> Matching<T>(List<T> sets, Func<T, string> title, int active) => sets.Count == 0 ? []
                : [new(sets.Find(s => SameTitle(title(s), tree.Title)) ?? sets[Math.Min(active, sets.Count - 1)], 1, 100)];
            (trees, gems, gear) = ([new(tree, 1, 100)], Matching(_gems, x => x.Title, _activeGems), Matching(_gear, x => x.Title, _activeGear));
        }

        var file = new JObject { ["name"] = name, ["author"] = "Path of Building" };
        if (!string.IsNullOrEmpty(link)) file["link"] = link;
        if (Notes.Length > 0) file["description"] = Notes.Length > 4000 ? Notes[..4000] + " ..." : Notes;
        if (trees.Select(t => AscendancyOf(t.Set)).LastOrDefault(x => x != null) is { } ascendancy) file["ascendancy"] = ascendancy;
        file["passives"] = WritePassives(trees);
        file["skills"] = WriteSkills(gems);
        file["inventory_slots"] = WriteGear(gear);
        return file.ToString(Formatting.Indented);
    }

    private static JArray Interval(int from, int to) => [from, to];
    private static string Lines(params string[] parts) => string.Join("\n", parts.Where(x => !string.IsNullOrEmpty(x)));

    private JArray WritePassives(List<Part<Tree>> steps)
    {
        var unknown = new HashSet<int>();
        var (main, ascendancy) = (new List<int>(), new List<int>());
        var start = _table.StartOf(ClassName) ?? 0;
        foreach (var step in steps)
        {
            var known = step.Set.Nodes.Where(n => _table.Find(n) is { Kind: not PassiveTreeTable.Kind.Start }).ToList();
            unknown.UnionWith(step.Set.Nodes.Where(n => _table.Find(n) == null));
            var ordinary = known.Where(n => !_table.Find(n).IsAscendancy).ToHashSet();

            // First what both weapon sets share, the points of a single set branch off from that
            var here = main.Where(ordinary.Contains).Append(start).ToHashSet();
            void Add(Func<int, bool> which)
            {
                var order = _table.Walk(here, ordinary.Where(which));
                here.UnionWith(order);
                main.AddRange(order.Where(n => !main.Contains(n)));
            }

            Add(n => !step.Set.Set1.Contains(n) && !step.Set.Set2.Contains(n));
            Add(step.Set.Set1.Contains);
            Add(step.Set.Set2.Contains);

            var points = known.Where(n => _table.Find(n).IsAscendancy).ToList();
            var starts = points.SelectMany(n => _table.Find(n).Neighbours).Where(n => _table.Find(n).Kind == PassiveTreeTable.Kind.Start);
            ascendancy.AddRange(_table.Walk([.. starts, .. ascendancy], points).Where(n => !ascendancy.Contains(n)));
        }

        if (unknown.Count > 0) Remarks.Add(L($"{unknown.Count} passives do not exist in the current tree", $"{unknown.Count} Passivpunkte gibt es im aktuellen Baum nicht"));
        var result = new JArray();
        foreach (var n in main.Concat(ascendancy))
        {
            var with = steps.Where(s => s.Set.Nodes.Contains(n)).ToList();
            var tree = with[^1].Set;
            var entry = new JObject { ["id"] = _table.Find(n).Id, ["level_interval"] = Interval(with[0].From, with[^1].To) };
            if (tree.Set1.Contains(n) != tree.Set2.Contains(n)) entry["weapon_set"] = tree.Set1.Contains(n) ? 1 : 2;
            var note = Lines(tree.Attributes.GetValueOrDefault(n), tree.Notes.GetValueOrDefault(n), tree.Jewels.TryGetValue(n, out var jewel) ? ItemNote(jewel).Text : null);
            if (note.Length > 0) entry["additional_text"] = note;
            result.Add(entry);
        }

        return result;
    }

    private static JArray WriteSkills(List<Part<GemSet>> steps)
    {
        // The same skill in several steps is one skill whose supports change
        var skills = new List<(Gem Gem, string With, List<Part<Gem>> Supports, List<Part<GemSet>> Steps)>();
        foreach (var step in steps)
            foreach (var group in step.Set.Groups)
            {
                var first = group.First(g => !g.IsSupport);
                foreach (var gem in group.Where(g => !g.IsSupport).DistinctBy(g => g.Id))
                {
                    var index = skills.FindIndex(s => s.Gem.Id == gem.Id);
                    if (index < 0)
                    {
                        index = skills.Count;
                        skills.Add((gem, gem == first ? null : first.Name, [], []));
                    }

                    var skill = skills[index];
                    if (skill.Steps.LastOrDefault() != step) skill.Steps.Add(step);
                    if (gem != first) continue; // supports are listed at the first gem, the others are used by it
                    foreach (var support in group.Where(g => g.IsSupport).DistinctBy(g => g.Id))
                    {
                        var known = skill.Supports.FindIndex(s => s.Set.Id == support.Id);
                        if (known < 0) skill.Supports.Add(new Part<Gem>(support, step.From, step.To));
                        else skill.Supports[known] = skill.Supports[known] with { To = step.To };
                    }
                }
            }

        var result = new JArray();
        foreach (var (gem, with, supports, where) in skills)
        {
            var entry = new JObject { ["id"] = gem.Id, ["level_interval"] = Interval(where[0].From, where[^1].To) };
            var note = Lines(gem.Note, with == null ? null : $"<gold>{{Used together with {with}}}");
            if (note.Length > 0) entry["additional_text"] = note;
            if (supports.Count > 0)
                entry["support_skills"] = new JArray(supports.Select(s =>
                {
                    var support = new JObject { ["id"] = s.Set.Id, ["level_interval"] = Interval(s.From, s.To) };
                    if (s.Set.Note.Length > 0) support["additional_text"] = s.Set.Note;
                    return support;
                }));
            result.Add(entry);
        }

        return result;
    }

    private JArray WriteGear(List<Part<GearSet>> steps)
    {
        var result = new JArray();
        foreach (var (slot, (id, x)) in Slots)
        {
            JObject last = null;
            foreach (var step in steps)
            {
                var (item, note) = step.Set.Slots.GetValueOrDefault(slot);
                var (text, unique) = item > 0 ? ItemNote(item) : (null, null);
                if (!string.IsNullOrEmpty(note)) text = note;
                if (string.IsNullOrEmpty(text))
                {
                    last = null;
                    continue;
                }

                if (last != null && (string)last["additional_text"] == text && (string)last["unique_name"] == unique)
                {
                    last["level_interval"] = Interval((int)last["level_interval"]![0], step.To); // unchanged: the same entry goes on
                    continue;
                }

                last = new JObject { ["inventory_id"] = id, ["slot_x"] = x, ["slot_y"] = 0, ["level_interval"] = Interval(step.From, step.To) };
                if (unique != null) last["unique_name"] = unique;
                last["additional_text"] = text;
                result.Add(last);
            }
        }

        return result;
    }

    /// <summary>Base and mods, numbered like in other guides so people and plugins can read them.</summary>
    private (string Text, string Unique) ItemNote(int number)
    {
        if (!_items.TryGetValue(number, out var raw)) return default;
        var lines = raw.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).SkipWhile(x => !x.StartsWith("Rarity:", StringComparison.Ordinal)).ToList();
        var names = lines.Skip(1).TakeWhile(x => !x.Contains(':') && !x.StartsWith('{')).Take(2).Select(Plain).ToList();
        if (names.Count == 0) return default;
        var rarity = lines[0][7..].Trim().ToUpperInvariant();
        if (rarity is "UNIQUE" or "RELIC") return ($"<unique>{{{names[0]}}}" + (names.Count > 1 ? "\n" + names[1] : ""), names[0]);

        // Rare items have a name of their own in front of the base, magic and normal ones do not
        var text = new List<string> { rarity == "RARE" && names.Count > 1 ? names[1] : names[0] };
        var from = lines.FindIndex(x => x.StartsWith("Implicits:", StringComparison.Ordinal));
        if (from < 0) return (text[0], null);
        var fixedCount = int.TryParse(lines[from][10..].Trim(), out var n) ? n : 0;
        // Runes are among the fixed mods. They are what the author socketed, not what the item has to bring
        text.AddRange(lines.Skip(from + 1).Take(fixedCount).Where(x => !x.Contains("{rune}") && !x.Contains("{enchant}")).Select(x => $"<grey>{{{ModText(x)}}}"));
        var count = 0;
        text.AddRange(lines.Skip(from + 1 + fixedCount).Where(x => !StateRegex().IsMatch(x)).Select(x => $"{++count}. {ModText(x)}"));
        var runes = lines.Where(x => x.StartsWith("Rune:", StringComparison.Ordinal)).Select(x => Plain(x[5..])).Where(x => x is not ("" or "None")).GroupBy(x => x)
            .Select(g => g.Count() > 1 ? $"{g.Count()}x {g.Key}" : g.Key).ToList();
        if (runes.Count > 0) text.Add($"<grey>{{Runes: {string.Join(", ", runes)}}}");
        return (string.Join("\n", text), null);
    }

    /// <summary>"{range:0.5}(10-20)% increased Damage" gives "15% increased Damage".</summary>
    public static string ModText(string line)
    {
        static double Parse(string x) => double.Parse(x, CultureInfo.InvariantCulture);
        var share = RollRegex().Match(line) is { Success: true } m && double.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var s) ? s : 0.5;
        return Plain(BetweenRegex().Replace(LinkRegex().Replace(line, ""), x =>
        {
            var (a, b) = (Parse(x.Groups[1].Value), Parse(x.Groups[2].Value));
            return Math.Round(a + (b - a) * share, x.Value.Contains('.') ? 2 : 0).ToString(CultureInfo.InvariantCulture);
        }));
    }

    [GeneratedRegex(@"\{range:(\d+(?:\.\d+)?)\}")] private static partial Regex RollRegex();
    [GeneratedRegex(@"\((-?\d+(?:\.\d+)?)-(-?\d+(?:\.\d+)?)\)")] private static partial Regex BetweenRegex();
    [GeneratedRegex(@"^(Corrupted|Mirrored|Sanctified|Unidentified|Split|Desecrated|Twice Corrupted)$|^(Requires|Radius|Limited to)\b", RegexOptions.IgnoreCase)] private static partial Regex StateRegex();
}
