using System;
using System.Collections.Generic;
using System.Linq;

namespace EquipmentCheck;

/// <summary>What a unique would bring in a slot.</summary>
/// <param name="OtherHand">The worn sceptre moves to the other hand for it</param>
public record UniqueGain(UniqueItem Item, string SlotId, bool OtherHand, PobGain Gain)
{
    public double Points => Gain.Careful.Points;
}

/// <summary>
/// Measures every unique the character could wear, slot by slot, in the background. Several hundred calculations,
/// so a slot is only measured again when the item in it or something important about the character has changed.
/// </summary>
public class PobUniques
{
    private readonly Dictionary<string, (string Key, List<UniqueGain> Gains)> _slots = [];
    private string _owner;

    /// <summary>Slots that are still being measured.</summary>
    public int Pending { get; private set; }

    /// <summary>Best first. Empty while the slot is being measured.</summary>
    public IReadOnlyList<UniqueGain> For(string slotId) => _slots.GetValueOrDefault(slotId).Gains ?? [];

    /// <summary>Call again and again. True: another slot has just been finished.</summary>
    /// <param name="fetch">Slot, new item, old item. Null while still calculating</param>
    /// <param name="uniques">Null: the list is not there yet</param>
    /// <param name="key">What the value of an item depends on besides the worn one</param>
    public bool Update(Func<string, string, string, PobGain> fetch, IReadOnlyList<UniqueItem> uniques, IReadOnlyDictionary<string, ItemData> worn, string owner, string key)
    {
        if (owner != _owner) _slots.Clear();
        _owner = owner;
        string KeyOf(string slotId) => key + "|" + PobText.From(worn.GetValueOrDefault(slotId)) + (slotId is "Weapon1" ? "|" + worn.GetValueOrDefault("Offhand1")?.ItemClass : "");
        var open = GearCheck.SlotNames.Where(s => !_slots.TryGetValue(s, out var known) || known.Key != KeyOf(s)).ToList();
        Pending = open.Count;
        foreach (var slotId in open) _slots.Remove(slotId); // measured against another item: not even for a moment
        if (uniques == null) return false;

        var finished = false;
        // Two at a time: the next one is under way while the first waits to be collected
        foreach (var slotId in open.Take(2))
        {
            var item = worn.GetValueOrDefault(slotId);
            var old = PobText.From(item);
            // Runes belong to the piece of armour. On weapons they do something else depending on the type
            var runes = slotId is "Helm1" or "BodyArmour1" or "Gloves1" or "Boots1" ? item?.Runes : null;
            var answers = uniques.SelectMany(u => u.SlotIds.Where(s => s == slotId || s == PobText.OtherHand && slotId == "Weapon1").Select(s => (Unique: u, Slot: s)))
                .Select(x => (x.Unique, OtherHand: x.Slot == PobText.OtherHand, Gain: fetch(x.Slot, PobText.WithRunes(x.Unique.Text, runes), old))).ToList();
            if (answers.Any(a => a.Gain == null)) continue;
            _slots[slotId] = (KeyOf(slotId), answers.Where(a => a.Gain.Error == null).Select(a => new UniqueGain(a.Unique, slotId, a.OtherHand, a.Gain)).OrderByDescending(u => u.Points).DistinctBy(u => u.Item.Name).ToList());
            Pending--;
            finished = true;
        }

        return finished;
    }
}
