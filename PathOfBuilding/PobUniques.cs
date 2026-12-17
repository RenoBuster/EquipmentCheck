using System;
using System.Collections.Generic;
using System.Diagnostics;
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
/// What has been measured stays, also if the character is rebuilt in the middle of it.
/// </summary>
public class PobUniques
{
    private record Candidate(UniqueItem Item, bool OtherHand, string Text);

    private class Slot
    {
        public string Key, Old;
        public IReadOnlyCollection<string> Runes;
        public List<Candidate> Candidates = [];
        public readonly Dictionary<(string Name, bool OtherHand), PobGain> Answers = [];
        public List<UniqueGain> Gains;
        public bool Finished => Gains != null;
    }

    private readonly Dictionary<string, Slot> _slots = [];
    private readonly Stopwatch _clock = new();
    private int _answered;
    private string _owner, _key;
    private object _worn, _uniques;

    /// <summary>Slots that are still being measured.</summary>
    public int Pending => _slots.Values.Count(s => !s.Finished);

    /// <summary>Measured and all uniques of the slots that are under way. Total 0: nothing to do, or the list is not there yet.</summary>
    public (int Done, int Total) Progress { get; private set; }

    /// <summary>At the speed so far. Null: too early to tell.</summary>
    public TimeSpan? Left => _answered < 10 || Progress.Done >= Progress.Total ? null : _clock.Elapsed * ((double)(Progress.Total - Progress.Done) / _answered);

    /// <summary>Best first. Empty while the slot is being measured.</summary>
    public IReadOnlyList<UniqueGain> For(string slotId) => _slots.GetValueOrDefault(slotId)?.Gains ?? [];

    /// <summary>Call often, it only asks for what is missing. True: another slot has just been finished.</summary>
    /// <param name="fetch">Slot, new item, old item. Null while still calculating</param>
    /// <param name="uniques">Null: the list is not there yet</param>
    /// <param name="worn">The same object as long as nothing changed</param>
    /// <param name="key">What the value of an item depends on besides the worn one</param>
    public bool Update(Func<string, string, string, PobGain> fetch, IReadOnlyList<UniqueItem> uniques, IReadOnlyDictionary<string, ItemData> worn, string owner, string key)
    {
        if (owner != _owner) _slots.Clear();
        if (owner != _owner || key != _key || !ReferenceEquals(worn, _worn) || !ReferenceEquals(uniques, _uniques)) Prepare(uniques, worn, key);
        (_owner, _key, _worn, _uniques) = (owner, key, worn, uniques);
        if (uniques == null) return false;

        var finished = false;
        // A few at a time, so the core always has the next one waiting
        foreach (var (slotId, slot) in _slots.Where(s => !s.Value.Finished).Take(3).ToList())
        {
            foreach (var c in slot.Candidates.Where(c => !slot.Answers.ContainsKey((c.Item.Name, c.OtherHand))))
                if (fetch(c.OtherHand ? PobText.OtherHand : slotId, c.Text, slot.Old) is { } gain)
                {
                    slot.Answers[(c.Item.Name, c.OtherHand)] = gain;
                    _answered++;
                }

            if (slot.Candidates.Any(c => !slot.Answers.ContainsKey((c.Item.Name, c.OtherHand)))) continue;
            slot.Gains = slot.Candidates.Select(c => (Candidate: c, Gain: slot.Answers[(c.Item.Name, c.OtherHand)])).Where(x => x.Gain.Error == null)
                .Select(x => new UniqueGain(x.Candidate.Item, slotId, x.Candidate.OtherHand, x.Gain)).OrderByDescending(u => u.Points).DistinctBy(u => u.Item.Name).ToList();
            finished = true;
        }

        Count();
        return finished;
    }

    private void Prepare(IReadOnlyList<UniqueItem> uniques, IReadOnlyDictionary<string, ItemData> worn, string key)
    {
        foreach (var slotId in GearCheck.SlotNames)
        {
            var item = worn.GetValueOrDefault(slotId);
            var old = PobText.From(item);
            var slotKey = key + "|" + old + (slotId is "Weapon1" ? "|" + worn.GetValueOrDefault("Offhand1")?.ItemClass : "");
            if (!_slots.TryGetValue(slotId, out var slot) || slot.Key != slotKey)
                // Runes belong to the piece of armour. On weapons they do something else depending on the type
                _slots[slotId] = slot = new Slot { Key = slotKey, Old = old, Runes = slotId is "Helm1" or "BodyArmour1" or "Gloves1" or "Boots1" ? item?.Runes : null };
            if (slot.Finished || uniques == null) continue;
            slot.Candidates = uniques.SelectMany(u => u.SlotIds.Where(s => s == slotId || s == PobText.OtherHand && slotId == "Weapon1")
                .Select(s => new Candidate(u, s == PobText.OtherHand, PobText.WithRunes(u.Text, slot.Runes)))).ToList();
        }

        if (Pending == 0) return;
        _answered = 0;
        _clock.Restart();
        Count();
    }

    private void Count()
    {
        var open = _slots.Values.Where(s => !s.Finished).ToList();
        if (open.Count == 0)
        {
            Progress = (0, 0);
            return;
        }

        // Finished slots stay in the count until all are done, otherwise the bar would jump back
        var all = _slots.Values.Where(s => s.Candidates.Count > 0).ToList();
        Progress = (all.Sum(s => s.Finished ? s.Candidates.Count : s.Candidates.Count(c => s.Answers.ContainsKey((c.Item.Name, c.OtherHand)))), all.Sum(s => s.Candidates.Count));
    }
}
