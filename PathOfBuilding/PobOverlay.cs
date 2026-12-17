using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ExileCore2.PoEMemory.MemoryObjects;
using PluginShared;
using static PluginShared.Texts;

namespace EquipmentCheck;

// Connects game and calculation core: keeps the rebuilt character up to date and queries items
public partial class EquipmentCheckCore
{
    private readonly Stopwatch _pobClock = new();
    private readonly Dictionary<(long Address, uint Id, long Hash), ItemData> _pobItems = [];
    private readonly List<CopiedItem> _copied = [];
    private Dictionary<string, ItemData> _pobWorn = [];
    private readonly PobWeights _measuredMods = new();
    private readonly PobUniques _measuredUniques = new();
    private readonly Stopwatch _uniqueClock = new();
    private PobCalculator _calculator;
    private ClipboardWatcher _clipboard;
    private string _pobFingerprint;
    private string _pobSent;
    private double _pobDuration;

    private bool PobEnabled => Settings.Pob.Show && _calculator != null && _calculator.State != PobCalculator.CoreState.Missing;

    private void UpdatePob()
    {
        if (!Settings.Pob.Show)
        {
            StopPob();
            return;
        }

        if (_calculator == null)
        {
            var folder = PobCore.Find(ConfigDirectory, DirectoryFullName);
            _calculator = new PobCalculator(folder, m => LogMessage(m), Path.Join(ConfigDirectory, "core"));
            if (_calculator.State == PobCalculator.CoreState.Missing) LogError($"The calculation core of Path of Building is missing in {folder}");
        }

        if (_calculator.State == PobCalculator.CoreState.Missing) return;
        if (Settings.Pob.CheckCopied) _clipboard ??= new ClipboardWatcher();
        else
        {
            _clipboard?.Dispose();
            _clipboard = null;
        }

        // Path of Building only understands English mods
        if (_reader.ClientLanguage is not (null or "en") || _character == null) return;
        if (_pobClock.IsRunning && _pobClock.ElapsedMilliseconds < Math.Clamp(_pobDuration * 100, 2500, 15000)) return;
        _pobClock.Restart();
        var worn = _reader.Worn().ToDictionary(x => x.Key, x => _reader.ReadGear(x.Value));
        if (worn.Count == 0) return;
        _pobWorn = worn;
        var wish = Settings.Pob.Skill.Value is { Length: > 0 } s && s != PobSettings.Automatic ? s : null;
        if (_reader.ReadForPob(_build, _character, worn, wish) is not { } data) return;
        // Only after the same was read twice: while swapping gear a slot is empty for a moment, and after loading values are still missing
        if (data.Fingerprint == _pobFingerprint)
        {
            _calculator.Character(data.Data, data.Fingerprint, data.Gems);
            _pobSent = data.Data.ToString();
        }

        _pobFingerprint = data.Fingerprint;
        _pobDuration = _pobClock.Elapsed.TotalMilliseconds;
        if (_calculator.Model is { Skills.Count: > 0 } m) Settings.Pob.Skill.SetListValues([PobSettings.Automatic, .. m.Skills.Order()]);
    }

    private readonly Stopwatch _collectClock = Stopwatch.StartNew();

    // Reading the character is expensive and happens rarely. Collecting results costs nothing, and the core must not wait for it
    private void CollectMeasurements()
    {
        if (_collectClock.ElapsedMilliseconds < 200 || !PobEnabled || _character == null || _pobWorn.Count == 0) return;
        _collectClock.Restart();
        MeasureMods(_pobWorn);
        MeasureUniques(_pobWorn);
    }

    /// <summary>What the core is busy with and how far it is, for the bar in the gear check. Null: nothing the player waits for.</summary>
    private (string Text, float Share)? MeasuringProgress()
    {
        if (!PobEnabled || _reader.ClientLanguage is not (null or "en")) return null;
        if (!_calculator.Ready) return (L("Rebuilding your character", "Dein Charakter wird nachgebaut"), 0.02f);
        if (_check is { Measured: false } check && check.Parts is { Total: > 0 } parts) return (L($"Measuring your gear: {parts.Done} of {parts.Total}", $"Deine Ausrüstung wird gemessen: {parts.Done} von {parts.Total}"), (float)parts.Done / parts.Total);
        if (_measuredMods.Pending > 0) return (L($"Measuring mods: {_measuredMods.Total - _measuredMods.Pending} of {_measuredMods.Total}", $"Mods werden gemessen: {_measuredMods.Total - _measuredMods.Pending} von {_measuredMods.Total}"), 1 - (float)_measuredMods.Pending / _measuredMods.Total);
        if (!Settings.Check.Uniques || _measuredUniques.Progress is not { Total: > 0 } u) return null;
        var left = _measuredUniques.Left is { } t ? t.TotalSeconds < 10 ? L(", almost done", ", gleich fertig") : t.TotalSeconds < 90 ? L($", about {Math.Ceiling(t.TotalSeconds / 10) * 10:0} s", $", noch etwa {Math.Ceiling(t.TotalSeconds / 10) * 10:0} s")
            : L($", about {Math.Ceiling(t.TotalMinutes):0} min", $", noch etwa {Math.Ceiling(t.TotalMinutes):0} min") : "";
        return (L($"Measuring uniques: {u.Done} of {u.Total}{left}", $"Uniques werden gemessen: {u.Done} von {u.Total}{left}"), (float)u.Done / u.Total);
    }

    // What every mod is worth to this character. Runs in the background, again only after something important has changed
    private void MeasureMods(Dictionary<string, ItemData> worn)
    {
        if (!_calculator.UpToDate) return;
        // A single level or a new ring hardly shifts the values. Minion builds need up to a minute, so not more often than necessary
        var key = $"{Level / 3}|{_ownGems}|{_calculator.Model?.Skill}|{worn.GetValueOrDefault("Weapon1")?.Name}";
        if (!_measuredMods.Update((slotId, fresh, old) => _calculator.Fetch(slotId, fresh, old, later: true), worn, Level, _character.Name, key)) return;
        _gearState = default; // rate everything anew
        LogMessage($"Path of Building: {_measuredMods.Weights.Sections[0].Mods.Count} mods measured on your character");
    }

    // Comes after the mods, they are needed everywhere. The uniques only matter in the gear check
    private void MeasureUniques(Dictionary<string, ItemData> worn)
    {
        if (!Settings.Check.Uniques || !Settings.Check.IsOpen || !_calculator.UpToDate || _measuredMods.Pending > 0) return;
        var key = $"{Level / 3}|{_ownGems}|{_calculator.Model?.Skill}";
        if (_measuredUniques.Progress.Total == 0) _uniqueClock.Restart();
        if (!_measuredUniques.Update((slotId, fresh, old) => _calculator.Fetch(slotId, fresh, old, later: true), _calculator.Uniques(), worn, _character.Name, key)) return;
        if (_check != null) SuggestUniques(_check);
        if (_measuredUniques.Pending == 0) LogMessage($"Path of Building: unique items measured on your character, {_uniqueClock.Elapsed.TotalSeconds:0} s");
    }

    private void StopPob()
    {
        _calculator?.Dispose();
        _clipboard?.Dispose();
        (_calculator, _clipboard, _pobFingerprint) = (null, null, null);
    }

    public override void OnClose() => CloseDown();
    public override void OnPluginDestroyForHotReload() => CloseDown();

    private void CloseDown()
    {
        StopPob();
        Safely("Font", () => _font?.Closed());
    }

    public override void Dispose()
    {
        StopPob();
        base.Dispose();
    }

    private ItemData PobItem(Entity item)
    {
        if (item is not { Address: not 0 }) return null;
        var key = (item.Address, item.Id, _reader.ModHash(item));
        if (_pobItems.TryGetValue(key, out var data)) return data;
        if (_pobItems.Count > 500) _pobItems.Clear();
        return _pobItems[key] = _reader.ReadGear(item) is { Mods.Count: > 0 } d ? d : null;
    }

    /// <summary>What an item brings. For rings the slot where it helps most counts. Null if there is nothing to say about it.</summary>
    private PobAnswer PobFor(ItemData fresh, bool urgent)
    {
        if (!PobEnabled || fresh == null || !_calculator.Ready) return null;
        PobAnswer best = null;
        var running = false;
        foreach (var slotId in PobSlots(fresh.ItemClass))
        {
            var oldItem = _pobWorn.GetValueOrDefault(slotId);
            var old = PobText.From(oldItem);
            var g = _calculator.Fetch(slotId, PobText.From(fresh), old, urgent);
            var same = PobText.LikeOld(fresh, oldItem) is { } t ? _calculator.Fetch(slotId, t, old, urgent) : null;
            if (g == null) running = true;
            else if (best == null || g.Points > best.Gain.Points) best = new PobAnswer(slotId, g, same);
        }

        return running ? PobAnswer.Running : best;
    }

    private static IEnumerable<string> PobSlots(string itemClass) => (GearLogic.SlotNames(itemClass) ?? []).Where(p => p is not ("Weapon2" or "Offhand2"));

    /// <summary>The "better" arrow is based on an estimate. If the exact calculation disagrees, it is dropped.</summary>
    private bool PobConfirms(ItemData item) => PobFor(item, false) is not { Gain: { Error: null } g } answer || Math.Max(g.Points, answer.LikeOld?.Points ?? g.Points) > 0.5;

    private void CheckCopies()
    {
        while (_clipboard != null && _clipboard.TryTake(out var text))
            if (PobText.Recognise(text) is { } k && _copied.All(x => x.Part.Text != k.Text))
            {
                _copied.Insert(0, new CopiedItem(k));
                if (_copied.Count > 8) _copied.RemoveAt(8);
            }

        if (_calculator is not { Ready: true }) return;
        foreach (var k in _copied.Where(k => k.Answer == null || k.Version != _calculator.Version))
        {
            PobAnswer best = null;
            var finished = true;
            foreach (var slotId in PobSlots(k.Part.ItemClass))
            {
                var oldItem = _pobWorn.GetValueOrDefault(slotId);
                var old = PobText.From(oldItem);
                var g = _calculator.Fetch(slotId, k.Part.Text, old);
                var equipped = PobText.CopyLikeOld(k.Part, oldItem);
                var same = equipped == null ? null : _calculator.Fetch(slotId, equipped, old);
                finished &= g != null && (equipped == null || same != null);
                if (g != null && (best == null || g.Points > best.Gain.Points)) best = new PobAnswer(slotId, g, same);
            }

            if (finished && best != null) (k.Answer, k.Version) = (best, _calculator.Version);
        }
    }

    /// <summary>Save your own character as a file: to import into Path of Building and for checking.</summary>
    private void SavePob()
    {
        if (_calculator?.Model?.Xml is not { Length: > 0 } xml)
        {
            LogMessage("Path of Building has not calculated your character yet");
            return;
        }

        var folder = Directory.CreateDirectory(Path.Join(ConfigDirectory, "export")).FullName;
        File.WriteAllText(Path.Join(folder, "character.xml"), xml);
        File.WriteAllText(Path.Join(folder, "character.json"), _pobSent ?? "");
        LogMessage($"Character saved to {folder}. Path of Building can open character.xml.");
    }

    private string DiagnosticsPob() => _calculator == null ? "Path of Building: off" : $"Path of Building: {_calculator.State} {_calculator.Error}, reading takes {_pobDuration:0.0} ms" + (_calculator.Model is not { } m ? ""
        : $"\n{m.ItemClass}, {m.Skill}, {m.Stat} {m.Damage:0}, survival {m.Survival:0}, match {m.MatchQuality * 100:0}%\n" + string.Join(", ", m.Comparison.Select(a => $"{a.Name} game {a.Game:0} / pob {a.Pob:0}")) + "\nSkills: " + string.Join(", ", m.Skills) +
          (m.Notes.Count > 0 ? "\nNotes: " + string.Join(", ", m.Notes) : ""));
}
