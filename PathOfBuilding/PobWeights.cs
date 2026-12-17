using System;
using System.Collections.Generic;
using System.Linq;

namespace EquipmentCheck;

/// <summary>
/// Measures every mod that can be on gear once on your own character, with Path of Building.
/// The result replaces estimates everywhere: colours, gear check and trade search. So the advice stays right
/// even if the guide is short, copied from someone's endgame gear or made for another build.
/// </summary>
public class PobWeights
{
    private record Probe(TradeMods.Mod Mod, double Value, string SlotId, string Carrier, string Text, List<string> Places);

    private static readonly string[] Jewellery = ["Amulet", "Ring", "Belt"];
    private string _owner, _key;
    private List<Probe> _probes = [];

    /// <summary>The last finished measurement. Stays until the next one is complete.</summary>
    public GearWeights Weights { get; private set; } = GearWeights.Empty;
    public int Pending { get; private set; }
    public int Total => _probes.Count;

    /// <summary>Call again and again. True: new weights have just been finished.</summary>
    /// <param name="fetch">Slot, new item, old item. Null while still calculating</param>
    /// <param name="owner">Name of the character. The numbers of another one are never used, not even for a moment</param>
    /// <param name="key">What the value of the mods depends on. Only if it changes, everything is measured again</param>
    public bool Update(Func<string, string, string, PobGain> fetch, IReadOnlyDictionary<string, ItemData> worn, int level, string owner, string key)
    {
        if (owner != _owner) (_owner, _key, Weights) = (owner, null, GearWeights.Empty);
        if (key != _key)
        {
            (_key, _probes) = (key, Probes(worn, level));
            Pending = _probes.Count;
        }

        if (Pending == 0) return false;
        var results = _probes.Select(p => (Probe: p, Gain: fetch(p.SlotId, p.Text, p.Carrier))).ToList();
        Pending = results.Count(r => r.Gain == null);
        if (Pending > 0) return false;
        // Mods Path of Building cannot read get no entry: then the estimate applies, not zero
        Weights = GearWeights.Measurement(results.Where(r => r.Gain.Error == null && r.Gain.Unread <= r.Gain.OldUnread)
            .Select(r => new GearWeights.Entry { Text = r.Probe.Mod.Text, Value = r.Probe.Value, Damage = r.Gain.Damage, Survival = r.Gain.Survival, Toughness = r.Gain.Minions, Places = r.Probe.Places }));
        return true;
    }

    private static List<Probe> Probes(IReadOnlyDictionary<string, ItemData> worn, int level)
    {
        // The mod is added to a worn piece of jewellery, there every mod affects the whole character
        var (slotId, item) = new[] { "Amulet1", "Ring1", "Ring2" }.Select(s => (s, worn.GetValueOrDefault(s))).FirstOrDefault(x => x.Item2 != null);
        if (item == null) (slotId, item) = ("Ring1", new ItemData("Ring", "Iron Ring", "", 0, []));
        var weapon = worn.GetValueOrDefault("Weapon1");
        var martial = weapon != null && TradeSearch.IsMartialWeapon(weapon.ItemClass);

        var result = new List<Probe>();
        foreach (var g in TradeMods.All.SelectMany(c => c.Value.Mods.Select(m => (Class: c.Key, Mod: m))).Where(x => x.Mod.Typical(level) > 0).GroupBy(x => x.Mod.Pattern))
        {
            var words = g.First().Mod.Words;
            if (!Measurable(words)) continue;
            // On armour pieces these only change the item itself, on jewellery they affect everything
            var classes = g.Select(x => x.Class).Where(c => !Defences.IsBaseValueMod(words) || Jewellery.Contains(c)).ToList();
            // Crit and the like on a weapon only affect the weapon, so they are measured there
            if (martial && classes.Remove(weapon.ItemClass) && !TradeSearch.IsWeaponDamage(words)) Add(g.First(x => x.Class == weapon.ItemClass).Mod, "Weapon1", weapon, [weapon.ItemClass]);
            if (TradeSearch.IsWeaponDamage(words)) classes.RemoveAll(TradeSearch.IsMartialWeapon); // counts through the damage per second
            if (classes.Count > 0) Add(g.Where(x => classes.Contains(x.Class)).MaxBy(x => x.Mod.Typical(level)).Mod, slotId, item, classes);
        }

        return result;

        void Add(TradeMods.Mod mod, string slot, ItemData carrier, List<string> places)
        {
            var value = mod.Typical(level);
            result.Add(new Probe(mod, value, slot, PobText.From(carrier), PobText.From(carrier with { Mods = [.. carrier.Mods, mod.Line(value)] }), places));
        }
    }

    /// <summary>Not measured: resistances (what counts is the gap), Spirit and Movement Speed (Path of Building sees no damage in them).</summary>
    private static bool Measurable(HashSet<string> w) => GearLogic.KindOf(w) is not (ModKind.Resistance or ModKind.Spirit) && !w.Contains("movement") && !(w.Contains("chaos") && w.Contains("resistance"));
}
