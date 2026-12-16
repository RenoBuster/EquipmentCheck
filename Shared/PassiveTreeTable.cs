using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;

namespace PluginShared;

/// <summary>
/// The passive tree as Path of Building numbers it: what the game calls each point and how they are connected.
/// Source: game data from PathOfBuilding-PoE2, generated with tools/export_passive_tree.py of the Build Guide.
/// </summary>
public class PassiveTreeTable
{
    public enum Kind { Small, Notable, Keystone, Socket, Start }

    public record Node(int Number, string Id, Kind Kind, List<int> Neighbours)
    {
        public bool IsAscendancy => Id.StartsWith("Ascendancy", StringComparison.Ordinal);
    }

    private class Data
    {
        [JsonProperty("acts")] public List<int[]> Acts = [];
        [JsonProperty("starts")] public Dictionary<string, int> Starts = [];
        [JsonProperty("classes")] public Dictionary<string, Dictionary<string, string>> Classes = [];
        [JsonProperty("nodes")] public Dictionary<int, object[]> Nodes = [];
    }

    private static readonly Lazy<PassiveTreeTable> Loaded = new(Load);
    public static PassiveTreeTable Current => Loaded.Value;

    private readonly Dictionary<int, Node> _nodes = [];
    private readonly Dictionary<string, int> _starts;
    private readonly Dictionary<string, Dictionary<string, string>> _classes;
    private readonly List<int[]> _acts;

    private PassiveTreeTable(Data data)
    {
        (_starts, _classes, _acts) = (data.Starts, data.Classes, data.Acts);
        foreach (var (number, n) in data.Nodes) _nodes[number] = new Node(number, (string)n[0], (Kind)Convert.ToInt32(n[1]), []);
        // Each connection is only stored at one end
        foreach (var (number, n) in data.Nodes)
            foreach (var other in ((Newtonsoft.Json.Linq.JArray)n[2]).Select(x => (int)x))
                if (_nodes.TryGetValue(other, out var o))
                {
                    _nodes[number].Neighbours.Add(other);
                    o.Neighbours.Add(number);
                }
    }

    private static PassiveTreeTable Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("passive-tree.json");
        if (stream == null) return new PassiveTreeTable(new Data());
        using var reader = new StreamReader(stream);
        return new PassiveTreeTable(JsonConvert.DeserializeObject<Data>(reader.ReadToEnd()) ?? new Data());
    }

    public int Count => _nodes.Count;
    public Node Find(int number) => _nodes.GetValueOrDefault(number);
    public int? StartOf(string className) => className != null && _starts.TryGetValue(className, out var n) ? n : null;

    /// <summary>"Lich" of "Witch" gives "Witch3". Null: no ascendancy.</summary>
    public string AscendancyId(string className, string ascendancy) =>
        className != null && ascendancy != null && _classes.TryGetValue(className, out var list) ? list.GetValueOrDefault(ascendancy) : null;

    public string AscendancyName(string id) => id == null ? null : _classes.Values.SelectMany(x => x).Where(x => x.Value == id).Select(x => x.Key).FirstOrDefault();

    /// <summary>The level at which a character has this many passive points, from levels and quests.</summary>
    public int LevelFor(int points)
    {
        for (var level = 1; level < 100; level++)
            if (level - 1 + _acts.Where(a => a[0] <= level).Select(a => a[1]).DefaultIfEmpty().Max() >= points) return level;
        return 100;
    }

    /// <summary>
    /// An order in which the points can really be allocated. Always heads for the nearest notable, keystone or socket, so one
    /// cluster is finished before the next one is started. Where the connection is missing it goes on with the next island.
    /// </summary>
    /// <param name="reached">Where to start from. Not part of the result</param>
    public List<int> Walk(IEnumerable<int> reached, IEnumerable<int> wanted)
    {
        var taken = reached.ToHashSet();
        var open = wanted.Where(n => !taken.Contains(n)).ToHashSet();
        var order = new List<int>();
        while (open.Count > 0)
        {
            // Breadth first search from everything that is allocated, only through points that are still wanted
            var from = new Dictionary<int, int>();
            var queue = new Queue<int>(taken.Order());
            int? goal = null, farthest = null;
            while (goal == null && queue.TryDequeue(out var n))
                foreach (var next in Find(n)?.Neighbours.Order() ?? Enumerable.Empty<int>())
                {
                    if (!open.Contains(next) || !from.TryAdd(next, n)) continue;
                    farthest = next;
                    queue.Enqueue(next);
                    if (Find(next)?.Kind is null or Kind.Small) continue;
                    goal = next;
                    break;
                }

            if ((goal ?? farthest) is not { } target)
            {
                // Nothing is connected any more: points allocated through a unique jewel, or the tree has changed since
                target = open.MinBy(n => (Find(n)?.Neighbours.Count(open.Contains) ?? 0, n));
                order.Add(target);
                taken.Add(target);
                open.Remove(target);
                continue;
            }

            var path = new List<int>();
            for (var n = target; open.Contains(n) && from.TryGetValue(n, out var before); n = before) path.Add(n);
            path.Reverse();
            order.AddRange(path);
            taken.UnionWith(path);
            open.ExceptWith(path);
        }

        return order;
    }
}
