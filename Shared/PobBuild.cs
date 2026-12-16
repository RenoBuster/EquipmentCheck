using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using static PluginShared.Texts;

namespace PluginShared;

/// <summary>
/// A Path of Building build. Many contain several trees, gem and gear sets for different levels. Where the levels are known,
/// they become one guide that covers all of them. The writing is in PobBuildWriter.cs.
/// </summary>
public partial class PobBuild
{
    private record Gem(string Id, string Name, bool IsSupport, string Note);
    private record GemSet(string Title, List<List<Gem>> Groups);
    private record GearSet(string Title, Dictionary<string, (int Item, string Note)> Slots);
    private record Part<T>(T Set, int From, int To);

    private record Tree(string Title, List<int> Nodes, HashSet<int> Set1, HashSet<int> Set2, Dictionary<int, string> Notes, Dictionary<int, int> Jewels, Dictionary<int, string> Attributes, string Ascendancy)
    {
        /// <summary>Points from levels and quests. The points of both weapon sets come from the same quests, so only the larger set counts.</summary>
        public int Points(PassiveTreeTable table) =>
            Nodes.Count(n => !Set1.Contains(n) && !Set2.Contains(n) && table.Find(n) is not ({ IsAscendancy: true } or { Kind: PassiveTreeTable.Kind.Start })) + Math.Max(Set1.Count, Set2.Count);
    }

    /// <summary>What can be made of the build.</summary>
    /// <param name="Tree">Index of the tree. -1: all that are steps of one guide</param>
    public record Choice(string Title, int Tree, bool IsActive);

    private readonly PassiveTreeTable _table;
    private readonly List<Tree> _trees = [];
    private readonly List<GemSet> _gems = [];
    private readonly List<GearSet> _gear = [];
    private readonly Dictionary<int, string> _items = [];
    private int _activeTree, _activeGems, _activeGear;

    public string ClassName { get; private set; } = "";
    public int Level { get; private set; }
    public string Notes { get; private set; } = "";
    public string MainSkill { get; private set; } = "";
    public List<Choice> Choices { get; } = [];
    /// <summary>What could not be taken over, in words for the player. Filled by <see cref="ToBuildFile"/>.</summary>
    public List<string> Remarks { get; } = [];

    public string AscendancyName => _table.AscendancyName(AscendancyOf(_trees[_activeTree])) ?? ClassName;
    public string SuggestedName => MainSkill.Length > 0 ? $"{AscendancyName} {MainSkill}" : AscendancyName;

    private PobBuild(PassiveTreeTable table) => _table = table;

    #region Reading

    public static PobBuild Parse(string xml, PassiveTreeTable table = null)
    {
        XElement root;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false });
            root = XDocument.Load(reader).Root;
        }
        catch (XmlException)
        {
            throw new ImportException(L("The Path of Building code is damaged.", "Der Path-of-Building-Code ist beschädigt."));
        }

        if (root?.Name.LocalName == "PathOfBuilding") throw new ImportException(L("This build is for Path of Exile 1.", "Dieser Build ist für Path of Exile 1."));
        if (root?.Element("Build") is not { } head || root.Element("Tree") is not { } tree) throw new ImportException(L("There is no build in this code.", "In diesem Code steckt kein Build."));

        var b = new PobBuild(table ?? PassiveTreeTable.Current) { ClassName = Text(head, "className"), Level = Number(head, "level") ?? 1, Notes = Plain(root.Element("Notes")?.Value) };
        foreach (var spec in tree.Elements("Spec")) b._trees.Add(ReadTree(spec));
        if (b._trees.Count == 0) throw new ImportException(L("There is no passive tree in this build.", "In diesem Build steckt kein Passivbaum."));
        b._activeTree = Math.Clamp((Number(tree, "activeSpec") ?? 1) - 1, 0, b._trees.Count - 1);

        // Old builds have their only set directly in the parent element
        static List<XElement> Sets(XElement parent, string name) => parent == null ? [] : parent.Elements(name).ToList() is { Count: > 0 } list ? list : [parent];
        static int Active(List<XElement> sets, XElement parent, string attribute) => Math.Max(0, sets.FindIndex(x => Text(x, "id") == Text(parent, attribute)));

        var skills = root.Element("Skills");
        var gems = Sets(skills, "SkillSet");
        b._gems.AddRange(gems.Select(set => new GemSet(Text(set, "title"), ReadGroups(set))));
        b._activeGems = Active(gems, skills, "activeSkillSet");

        var items = root.Element("Items");
        foreach (var item in items?.Elements("Item") ?? [])
            if (Number(item, "id") is { } id) b._items[id] = string.Concat(item.Nodes().OfType<XText>().Select(x => x.Value));
        var gear = Sets(items, "ItemSet");
        b._gear.AddRange(gear.Select(set => new GearSet(Text(set, "title"), set.Elements("Slot").Where(s => Slots.ContainsKey(Text(s, "name"))).DistinctBy(s => Text(s, "name"))
            .ToDictionary(s => Text(s, "name"), s => (Number(s, "itemId") ?? 0, Plain(Text(s, "note")))))));
        b._activeGear = Active(gear, items, "activeItemSet");

        b.MainSkill = b.FindMainSkill(gems.ElementAtOrDefault(b._activeGems)?.Elements("Skill").ElementAtOrDefault((Number(head, "mainSocketGroup") ?? 1) - 1));
        b.FindChoices();
        return b;
    }

    private static Tree ReadTree(XElement spec)
    {
        static HashSet<int> Numbers(string list) => (list ?? "").Split(',').Select(x => int.TryParse(x, out var n) ? n : -1).Where(n => n > 0).ToHashSet();
        Dictionary<int, T> ByNode<T>(string parent, string name, Func<XElement, T> value) => (spec.Element(parent)?.Elements(name) ?? [])
            .Where(x => Number(x, "nodeId") is > 0).DistinctBy(x => Number(x, "nodeId")).ToDictionary(x => Number(x, "nodeId")!.Value, value);

        var (set1, set2) = (Numbers(Text(spec.Element("WeaponSet1"), "nodes")), Numbers(Text(spec.Element("WeaponSet2"), "nodes")));
        var attributes = new Dictionary<int, string>();
        foreach (var choice in spec.Element("Overrides")?.Elements("AttributeOverride") ?? [])
            foreach (var (name, value) in new[] { ("strNodes", "<red>{Choose Strength}"), ("dexNodes", "<green>{Choose Dexterity}"), ("intNodes", "<blue>{Choose Intelligence}") })
                foreach (var n in Numbers(Text(choice, name))) attributes[n] = value;
        var ascendancy = Text(spec, "ascendancyInternalId");
        return new Tree(Text(spec, "title"), [.. Numbers(Text(spec, "nodes")).Union(set1).Union(set2)], set1, set2, ByNode("Notes", "Note", x => Plain(x.Value)),
            ByNode("Sockets", "Socket", x => Number(x, "itemId") ?? 0), attributes, ascendancy is "" or "nil" or "None" ? null : ascendancy);
    }

    private static List<List<Gem>> ReadGroups(XElement set) => ReadGroups(set.Elements("Skill"));
    private static List<List<Gem>> ReadGroups(IEnumerable<XElement> groups) => groups
        // Skills granted by items and by the tree come with them, nobody has to socket those
        .Where(s => Text(s, "enabled") != "false" && s.Attribute("source") == null && Text(s, "removed") != "true")
        .Select(s => s.Elements("Gem").Where(g => Text(g, "enabled") != "false" && Text(g, "gemId").StartsWith("Metadata/", StringComparison.Ordinal))
            .Select(g => new Gem(Text(g, "gemId"), Text(g, "nameSpec"), Text(g, "skillId").StartsWith("Support", StringComparison.Ordinal) || GemKey.From(Text(g, "gemId")).StartsWith("supportgem"), Plain(Text(g, "note")))).ToList())
        .Where(g => g.Any(x => !x.IsSupport)).ToList();

    private string FindMainSkill(XElement marked)
    {
        // The marked group may be an aura or one that an item grants. Then the one with the most supports is the best guess
        var main = marked == null ? null : ReadGroups([marked]).FirstOrDefault(g => g.Count(x => x.IsSupport) >= 2);
        main ??= _gems.ElementAtOrDefault(_activeGems)?.Groups.MaxBy(g => g.Count(x => x.IsSupport));
        return main?.First(x => !x.IsSupport).Name ?? "";
    }

    private string AscendancyOf(Tree tree) => tree.Ascendancy ??
        tree.Nodes.Select(_table.Find).Where(n => n is { IsAscendancy: true }).Select(n => AscendancyRegex().Match(n.Id).Groups[1].Value).FirstOrDefault(x => x.Length > 0);

    #endregion

    #region Levels

    // "Act 2" without a level: the last level of each act for somebody who plays it normally
    private static readonly int[] ActEnds = [0, 14, 28, 42, 50, 58, 64];

    /// <summary>What a title says about the level: "Lv. 15-28", "Level 34", "65+", "Act 4-6". Only To: the state at that level.</summary>
    public static (int? From, int? To) LevelsIn(string title)
    {
        title = LinkRegex().Replace(title ?? "", " ");
        static int? Valid(Group g) => g.Success && int.Parse(g.Value) is var n and >= 1 and <= 100 ? n : null;
        if (RangeRegex().Match(title) is { Success: true } r && Valid(r.Groups[1]) is { } a && Valid(r.Groups[2]) is { } b && a < b) return (a, b);
        if (LevelRegex().Match(title) is { Success: true } l && Valid(l.Groups[1]) is { } level) return l.Groups[2].Success ? (level, null) : (null, level);
        if (FromRegex().Match(title) is { Success: true } f && Valid(f.Groups[1]) is { } start) return (start, null);
        if (ActRegex().Match(title) is { Success: true } act)
        {
            var first = int.Parse(act.Groups[1].Value);
            var last = act.Groups[3].Success ? int.Parse(act.Groups[3].Value) : first;
            if (first is < 1 or > 6 || last < first || last > 6) return (null, null);
            return (ActEnds[first - 1] + 1, act.Groups[2].Value == "+" && !act.Groups[3].Success ? null : ActEnds[last]);
        }

        return InterludeRegex().IsMatch(title) ? (null, ActEnds[6]) : (null, null);
    }

    /// <summary>The trees as steps of one guide. Empty: they are variants, or there is only one.</summary>
    private List<Part<Tree>> Steps()
    {
        var steps = new List<Part<Tree>>();
        foreach (var tree in _trees)
        {
            var (from, to) = LevelsIn(tree.Title);
            var before = steps.Count == 0 ? 0 : steps[^1].To;
            if (from is { } f && steps.Count > 0 && f <= before && f > steps[^1].From) steps[^1] = steps[^1] with { To = before = f - 1 }; // "15-22", then "22 - Swap"
            var start = Math.Max(before + 1, from ?? 0);
            // Without a level in the title the number of points tells it
            var end = Math.Min(100, to ?? Math.Max(_table.LevelFor(tree.Points(_table)), from ?? 0));
            if (end < start || from == null && to == null && end < before + 3) continue; // about as many points as the step before: a variant
            steps.Add(new Part<Tree>(tree, start, end));
        }

        // A guide for levelling starts early. Two endgame trees are a choice and not a sequence
        if (steps.Count < 2 || steps[0].To > 70) return [];
        steps[0] = steps[0] with { From = 1 };
        return Connected(steps);
    }

    /// <summary>Each part lasts until the next one starts, the last one to the end.</summary>
    private static List<Part<T>> Connected<T>(List<Part<T>> parts) => parts.Select((p, i) => p with { To = i + 1 < parts.Count ? parts[i + 1].From - 1 : 100 }).Where(p => p.To >= p.From).ToList();

    /// <summary>Gem or gear sets on the same time line. If their levels are unknown, the selected set applies throughout.</summary>
    private List<Part<T>> Along<T>(List<T> sets, Func<T, string> title, int active, List<Part<Tree>> steps, string what)
    {
        if (sets.Count == 0) return [];
        List<Part<T>> always = [new(sets[Math.Min(active, sets.Count - 1)], 1, 100)];
        if (sets.Count == 1) return always;

        var parts = new List<(T Set, int From, int To)>();
        foreach (var set in sets)
        {
            var (from, to) = LevelsIn(title(set));
            if (steps.FirstOrDefault(s => SameTitle(s.Set.Title, title(set))) is { } step) (from, to) = (step.From, step.To);
            if (from != null || to != null) parts.Add((set, from ?? 0, to ?? 100));
        }

        if (parts.Count < 2 && sets.Count == _trees.Count) parts = steps.Select(s => (sets[_trees.IndexOf(s.Set)], s.From, s.To)).ToList();
        if (parts.Count < 2)
        {
            Remarks.Add(L($"{what}: no levels given, the selected set counts from level 1 on", $"{what}: ohne Level-Angaben, der gewählte Satz gilt ab Level 1"));
            return always;
        }

        // Of "Level 34" only the end is known: it starts where the one before ends
        var result = new List<Part<T>>();
        foreach (var (set, from, to) in parts.OrderBy(p => p.From > 0 ? p.From : p.To).ThenBy(p => p.To))
        {
            var start = result.Count == 0 ? 1 : from > 0 ? Math.Max(from, result[^1].From + 1) : result[^1].To + 1;
            if (start <= 100) result.Add(new Part<T>(set, start, Math.Max(start, to)));
        }

        return Connected(result);
    }

    // Path of Building connects sets by equal titles or by a mark such as "{3}"
    private static bool SameTitle(string a, string b)
    {
        static string Simple(string x) => LettersRegex().Replace(x ?? "", "").ToLowerInvariant();
        return LinkRegex().Match(a ?? "") is { Success: true } m1 && LinkRegex().Match(b ?? "") is { Success: true } m2 ? m1.Value == m2.Value : Simple(a).Length > 0 && Simple(a) == Simple(b);
    }

    private void FindChoices()
    {
        var steps = Steps();
        if (steps.Count > 0) Choices.Add(new Choice(L($"Guide for all levels, {steps.Count} steps", $"Guide für alle Level, {steps.Count} Stufen"), -1, true));
        for (var i = 0; i < _trees.Count; i++)
        {
            var title = Plain(LinkRegex().Replace(_trees[i].Title, ""));
            if (title.Length == 0) title = L("Build", "Build") + (_trees.Count > 1 ? $" {i + 1}" : "");
            Choices.Add(new Choice(title + L($" ({_trees[i].Points(_table)} points)", $" ({_trees[i].Points(_table)} Punkte)"), i, steps.Count == 0 && i == _activeTree));
        }
    }

    #endregion

    private static string Text(XElement e, string attribute) => e?.Attribute(attribute)?.Value ?? "";
    private static int? Number(XElement e, string attribute) => int.TryParse(Text(e, attribute), out var n) ? n : null;

    /// <summary>Without the colour codes of Path of Building ("^7", "^xAABBCC") and without braces, which are markup in the game.</summary>
    private static string Plain(string text) => ColourRegex().Replace(text ?? "", "").Replace("{", "(").Replace("}", ")").Replace("\r", "").Trim();

    [GeneratedRegex(@"\^(?:x[0-9A-Fa-f]{6}|\d)")] private static partial Regex ColourRegex();
    [GeneratedRegex(@"\{[^{}]*\}")] private static partial Regex LinkRegex();
    [GeneratedRegex(@"[^\p{L}\d]+")] private static partial Regex LettersRegex();
    [GeneratedRegex(@"^Ascendancy([A-Za-z]+\d+b?)(?=Start|Notable|Small|Style|Choice)")] private static partial Regex AscendancyRegex();
    [GeneratedRegex(@"(?<![\d.])(?<!\bacts?\s?)(\d{1,3})\s*(?:-|–|\bto\b|\bbis\b)\s*(\d{1,3})(?![\d.])", RegexOptions.IgnoreCase)] private static partial Regex RangeRegex();
    [GeneratedRegex(@"(?:lvl?|level)\.?\s*(\d{1,3})(?!\d)\s*(\+)?", RegexOptions.IgnoreCase)] private static partial Regex LevelRegex();
    [GeneratedRegex(@"^\s*(\d{1,3})\s*(?:\+|-\s*\D)")] private static partial Regex FromRegex();
    [GeneratedRegex(@"\bacts?\s*(\d)(?!\d)(?:\s*(\+|-|–|&|and|und)\s*(\d)?)?", RegexOptions.IgnoreCase)] private static partial Regex ActRegex();
    [GeneratedRegex(@"\binterludes?\b|\bend of campaign\b", RegexOptions.IgnoreCase)] private static partial Regex InterludeRegex();
}
