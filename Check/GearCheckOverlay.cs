using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;
using PluginShared;
using static PluginShared.Hud;
using RectangleF = ExileCore2.Shared.RectangleF;
using static PluginShared.Texts;

namespace EquipmentCheck;

// Gear check: compares everything worn with what the build would need at this level
public partial class EquipmentCheckCore
{
    private readonly Stopwatch _checkClock = new();
    private readonly Stopwatch _backgroundClock = Stopwatch.StartNew();
    private GearCheck _sortedCheck; // the check _checkSlots belong to
    private readonly Stopwatch _measureClock = Stopwatch.StartNew();
    private string _checkFingerprint;
    private GearCheck _check;
    private List<(SlotState State, Element Element, int Rank, bool Quick)> _checkSlots = [];
    private double _checkDuration;

    private bool CheckIsOpen => Settings.Check.IsOpen && _check != null;

    private void DrawCheck(IngameUIElements ui)
    {
        if (!IsOpen(ui.InventoryPanel))
        {
            _checkClock.Reset(); // immediately fresh next time it opens
            return;
        }

        if (Settings.Check.Button) DrawCheckButton(ui);
        if (!Settings.Check.IsOpen) return;
        if (!_checkClock.IsRunning || _checkClock.ElapsedMilliseconds > (_check is { Measured: true } ? 5000 : 3000))
        {
            _checkClock.Restart();
            CheckGearState();
            CalculateCheck(ui);
            _checkDuration = _checkClock.Elapsed.TotalMilliseconds;
        }

        // While answers from the calculation core are missing, keep looking. Once all are in, the order is settled again
        if (_check is { Measured: false } && PobEnabled && _measureClock.ElapsedMilliseconds > 250)
        {
            _measureClock.Restart();
            if (MeasureCheck(_check)) SortCheck(ui);
        }

        if (_check == null) return;
        TradeButton LinksFor(string slotId) => _tradeButtons.FirstOrDefault(k => k.SlotId == slotId);
        var slotIds = _checkSlots.Where(p => IsOpen(p.Element))
            .Select(p => new CheckSlot(p.State, p.Element.GetClientRect(), p.Rank, p.Quick, p.Quick ? LinksFor(p.State.SlotId)?.Exact : LinksFor(p.State.SlotId)?.Expensive, LinksFor(p.State.SlotId)?.Wide))
            .OrderBy(p => p.Rank == 0 ? 99 : p.Rank).ToList();
        foreach (var p in slotIds) DrawCheckSlot(p, _check.Measured);

        var inventory = ui.InventoryPanel.GetClientRect();
        var footer = PobFooter(Settings.Pob.Show ? _calculator?.State ?? PobCalculator.CoreState.Starting : null, _calculator?.Model, _check.Measured, _reader.ClientLanguage is null or "en");
        DrawCheckPanel(_check, slotIds, new Vector2(Math.Max(CheckWidth + 50, inventory.X - 12), Math.Max(60, inventory.Y + 60)), footer, MeasuringProgress());

        // Over an empty slot there is no item and therefore no tooltip of the game the comparison could attach to
        if (slotIds.FirstOrDefault(p => p.State.Item == null && IsUnderMouse(p.Rect)) is { } emptySlot) DrawNoteBox("gear", () => ComparisonContent(emptySlot.State));
    }

    private void CalculateCheck(IngameUIElements ui)
    {
        var worn = _reader.Worn().ToDictionary(x => x.Key, x => _reader.ReadGear(x.Value));
        if (worn.Count == 0)
        {
            _check = null; // nothing readable does not mean "naked"
            return;
        }

        var fresh = GearCheck.Evaluate(_slotWishes, worn, _reader.ClassOfBase, _weights, _profile, CurrentTradeOptions());
        var fingerprint = CheckFingerprint(worn);
        // Resistances vary with flasks and auras, then other sample items are measured. Until then the old result stays
        if (MeasureCheck(fresh) || _check is not { Measured: true } || fingerprint != _checkFingerprint) (_check, _checkFingerprint) = (fresh, fingerprint);
        if (_sortedCheck == _check) return;
        SortCheck(ui);
        // The links are needed here even if the trade buttons are switched off
        if (!Settings.Trade.Show) _tradeButtons = CreateTradeButtons(ui);
    }

    /// <summary>What the result depends on. The same items under another build guide or with other mod weights are another check.</summary>
    private string CheckFingerprint(Dictionary<string, ItemData> worn) =>
        string.Join("|", worn.OrderBy(x => x.Key).Select(x => x.Key + PobText.From(x.Value))) + $"|{_calculator?.Version}|{_build?.Name}|{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_weights)}";

    /// <summary>
    /// The gear check in the background while the inventory is closed, so it is ready when it opens. It uses the items the
    /// calculator was handed anyway, reads nothing from the game, and starts anew only when they, the character or the guide
    /// change. The work itself is done by the core, below normal priority; here jobs are handed over and answers picked up.
    /// </summary>
    private void PrepareCheck()
    {
        if (!Settings.Check.IsOpen || !PobEnabled || !_calculator.UpToDate || _pobWorn.Count == 0 || _backgroundClock.ElapsedMilliseconds < 1000) return;
        _backgroundClock.Restart();
        if (IsOpen(GameController.IngameState.IngameUi.InventoryPanel)) return; // then DrawCheck does it
        var fingerprint = CheckFingerprint(_pobWorn);
        if (fingerprint != _checkFingerprint)
        {
            CheckGearState();
            var fresh = GearCheck.Evaluate(_slotWishes, _pobWorn, _reader.ClassOfBase, _weights, _profile, CurrentTradeOptions());
            MeasureCheck(fresh);
            (_check, _checkFingerprint) = (fresh, fingerprint);
        }
        else if (_check is { Measured: false }) MeasureCheck(_check);
    }

    private bool MeasureCheck(GearCheck check)
    {
        if (!PobEnabled || !_calculator.Ready || !check.Measure((slotId, fresh, old) => _calculator.Fetch(slotId, fresh, old), WantedUniques())) return false;
        SuggestUniques(check);
        return true;
    }

    private HashSet<string> WantedUniques() => _slotWishes.Where(s => s.Slot.IsActive(Level)).Select(s => s.Slot.UniqueName).Where(u => !string.IsNullOrEmpty(u)).ToHashSet();

    private void SuggestUniques(GearCheck check)
    {
        var skip = (Settings.Check.UniquesToSkip.Value ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        check.SuggestUniques(slotId => !Settings.Check.Uniques ? [] : _measuredUniques.For(slotId).Where(u => !skip.Contains(u.Item.Name) && (Settings.Check.BossDrops || u.Item.Boss == null)).ToList(), WantedUniques());
    }

    private void SortCheck(IngameUIElements ui)
    {
        _sortedCheck = _check;
        var rank = _check.Quick.Concat(_check.Big).ToList();
        _checkSlots = [];
        foreach (var (slotId, index) in TradeSlots)
            if (_check.States.FirstOrDefault(s => s.SlotId == slotId) is { } state && ui.InventoryPanel[index] is { Address: not 0 } element)
                _checkSlots.Add((state, element, rank.IndexOf(state) + 1, _check.Quick.Contains(state)));
    }

    private SlotState CheckUnderMouse() => !CheckIsOpen ? null : _checkSlots.FirstOrDefault(p => IsOpen(p.Element) && IsUnderMouse(p.Element.GetClientRect())).State;

    private void DrawCheckButton(IngameUIElements ui)
    {
        if (ui.InventoryPanel[InventoryIndex.LWeapon] is not { Address: not 0 } weapon) return;
        var r = weapon.GetClientRect();
        if (r.Width < 20) return;
        ButtonWindow("check_button", new RectangleF(r.X, r.Y - 36, r.Width, 30), () =>
        {
            if (Style.Button(L("Gear check", "Ausrüstungs-Check") + "##checkbutton", Settings.Check.IsOpen)) Settings.Check.IsOpen.Value = !Settings.Check.IsOpen.Value;
        });
    }
}
