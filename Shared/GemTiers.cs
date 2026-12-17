using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace PluginShared;

/// <summary>
/// Which level an uncut gem needs at least to be cut into a certain gem.
/// The roman numeral in the name does not help: "Feeding Frenzy I" needs level 3, "Rapid Attacks II" level 4.
/// Source: gem data from PathOfBuilding-PoE2, generated with tools/export_gem_tiers.py.
/// </summary>
public static partial class GemTiers
{
    private class Data
    {
        [JsonProperty("tiers")] public Dictionary<string, int> Tiers = [];
        [JsonProperty("predecessors")] public Dictionary<string, string> Predecessors = [];
        [JsonProperty("traits")] public Dictionary<string, HashSet<string>> Traits = [];
        [JsonProperty("supports")] public Dictionary<string, string> Supports = [];
        [JsonProperty("grants")] public Dictionary<string, List<string>> Grants = [];
    }

    private static readonly Lazy<Data> Table = new(Load);

    /// <summary>0 if unknown. Then nothing may be claimed.</summary>
    public static int From(string key) => key == null ? 0 : Table.Value.Tiers.GetValueOrDefault(key);

    /// <summary>Weaker version of a support gem ("Elemental Armament I" for "II"), otherwise null.</summary>
    public static string Predecessor(string key) => key == null ? null : Table.Value.Predecessors.GetValueOrDefault(key);

    private static readonly HashSet<string> None = [];

    /// <summary>Traits of a skill from the game data: minion, spell, attack, lightning, projectile ...</summary>
    public static HashSet<string> Traits(string key) => key == null ? None : Table.Value.Traits.GetValueOrDefault(key) ?? None;

    /// <summary>Skill gems an ascendancy passive gives. Several: the player chooses.</summary>
    public static List<string> GrantedBy(string passiveId) => Table.Value.Grants.GetValueOrDefault(passiveId ?? "") ?? Table.Value.Grants.FirstOrDefault(x => PassiveIds.Same.Equals(x.Key, passiveId)).Value ?? [];

    private static readonly Lazy<(Regex Pattern, Dictionary<string, string> Keys)> SupportNames = new(() =>
    {
        // "Feeding Frenzy" without a number means the best version, weaker ones count as a start
        var keys = new Dictionary<string, string>();
        foreach (var (key, name) in Table.Value.Supports.OrderBy(x => x.Value.Length).ThenBy(x => x.Value, StringComparer.Ordinal))
        {
            keys[name] = key;
            keys[NumeralRegex().Replace(name, "")] = key;
        }

        foreach (var (key, name) in Table.Value.Supports) keys[name] = key;
        return (new Regex(@"\b(" + string.Join("|", keys.Keys.OrderByDescending(x => x.Length).Select(Regex.Escape)) + @")(?![\w'])"), keys);
    });

    /// <summary>
    /// Supports a note names, in its order: "It takes supports in this order: Feeding Frenzy, Heft." Many are ordinary words (Pin, Shock),
    /// so only what follows the word "support" in the same sentence counts.
    /// </summary>
    public static List<string> SupportsNamedIn(string text)
    {
        var found = new List<string>();
        foreach (Match sentence in SupportSentenceRegex().Matches(text ?? ""))
            foreach (Match m in SupportNames.Value.Pattern.Matches(sentence.Groups[1].Value))
                if (SupportNames.Value.Keys.TryGetValue(m.Value, out var key) && !found.Contains(key)) found.Add(key);
        return found;
    }

    [GeneratedRegex(@" (I|II|III|IV|V)$")] private static partial Regex NumeralRegex();
    [GeneratedRegex(@"\bsupports?\b([^.\n]*)", RegexOptions.IgnoreCase)] private static partial Regex SupportSentenceRegex();

    public static int Count => Table.Value.Tiers.Count;

    private static Data Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("gem-tiers.json");
        if (stream == null) return new Data();
        using var reader = new StreamReader(stream);
        return JsonConvert.DeserializeObject<Data>(reader.ReadToEnd()) ?? new Data();
    }
}
