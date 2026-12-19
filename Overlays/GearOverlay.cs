using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;
using PluginShared;
using static PluginShared.Hud;

namespace EquipmentCheck;

public partial class EquipmentCheckCore
{
    private readonly record struct GearMark(Element Element, Rating Rating, bool Better);

    private readonly Dictionary<(long Address, uint Id, long Hash), Rating> _gearCache = [];
    private readonly Stopwatch _gearClock = new();
    private readonly Stopwatch _gearCacheClock = new();
    private readonly Stopwatch _wornClock = new();
    private List<SlotWish> _slotWishes = [];
    private List<GearMark> _gear = [];
    private Dictionary<string, Rating> _wornState;
    private GearWeights _fileWeights = GearWeights.Empty;
    /// <summary>Measured on the own character. Until that is done or without the core: from a file, otherwise estimates apply.</summary>
    private GearWeights _weights => PobEnabled && _measuredMods.Weights.Measured ? _measuredMods.Weights : _fileWeights;
    private BuildProfile _profile = BuildProfile.Empty;
    private HashSet<long> _wornAddresses = [];
    private (BuildFile Build, int Level, int Percent) _gearState;

    private void DrawGear(IngameUIElements ui)
    {
        if (!IsOpen(ui.InventoryPanel)) return;
        if (!_gearClock.IsRunning || _gearClock.ElapsedMilliseconds > 400)
        {
            _gearClock.Restart();
            CheckGearState();
            ReadWorn();
            var items = (ui.InventoryPanel[InventoryIndex.PlayerInventory]?.VisibleInventoryItems ?? []).AsEnumerable();
            if (Settings.Gear.Stash)
                foreach (var stash in new[] { ui.StashElement, ui.GuildStashElement }.Where(s => IsOpen(s)))
                    items = items.Concat(stash.VisibleStash?.VisibleInventoryItems ?? []);
            _gear = items.Where(x => x is { Address: not 0 }).Select(x => (Element: (Element)x, Rating: RateGear(x.Item)))
                .Where(x => x.Rating is { Tier: > 0 }).Select(x => new GearMark(x.Element, x.Rating, IsBetter(x.Rating))).ToList();
        }

        foreach (var m in _gear) DrawGearFrame(m.Element.GetClientRect(), m.Rating, m.Better && Settings.Gear.Compare);
    }

    /// <summary>
    /// Over an item of a corpse or a pile: what it is worth to you and on the market. Also when the game does not report the
    /// item under the mouse, which happens in windows ExileCore2 does not know.
    /// </summary>
    private bool DrawCorpseHint()
    {
        if (!IsOpen(_corpse) || _corpseItems.FirstOrDefault(t => IsUnderMouse(t.Element.GetClientRect())) is not { } part) return false;
        DrawNoteBox("gear", () =>
        {
            if (part.Rating is { } bt) GearContent(bt, false, WornFor(bt), WornItem(bt));
            else Style.Heading(part.Data.DisplayName);
            TradeEstimateContent(part.TradeEstimate, part.Rating?.Hits.Select(t => t.Mod).ToList());
        });
        return true;
    }

    private bool DrawGearHint(Entity item)
    {
        CheckGearState();
        if (CheckUnderMouse() is { } state && _wornAddresses.Contains(item.Address))
        {
            DrawNoteBox("gear", () => ComparisonContent(state));
            return true;
        }

        if (DrawCorpseHint()) return true;

        ReadWorn();
        var pob = _wornAddresses.Contains(item.Address) ? null : PobFor(PobItem(item), true);
        double? gain = pob?.Gain is { Error: null } pg ? Math.Max(pg.Points, pob.LikeOld?.Points ?? 0) : null;
        var rating = RateGear(item);
        if (_reader.IsOnGround(item) && !GearLogic.HintOnGround(rating?.Item ?? PobItem(item), rating, gain)) return false;

        if (rating is not { } b)
        {
            // The estimate only knows what the build plan names. Path of Building also finds items the plan does not think of
            if (gain > 0.5)
            {
                DrawNoteBox("gear", () =>
                {
                    var d = PobItem(item);
                    Style.Heading(d.DisplayName);
                    PobContent(pob, Settings.Notes.Width);
                });
                return true;
            }

            // In the reward window also say why a weapon is not marked
            if (!IsOpen(GameController.IngameState.IngameUi.QuestRewardWindow) || _expectedTypes.Count == 0 ||
                _reader.ReadGear(item) is not { } data || GearLogic.SlotNames(data.ItemClass)?.Any(GearLogic.IsWeaponSlot) != true) return false;
            DrawNoteBox("gear", () => WrongTypeContent(_expectedTypes));
            return true;
        }

        DrawNoteBox("gear", () =>
        {
            GearContent(b, _wornAddresses.Contains(item.Address), WornFor(b), WornItem(b), pob?.Gain is { Error: null });
            PobContent(pob, Settings.Notes.Width);
        });
        return true;
    }

    // Ratings only apply to this build, this level and this setting
    private void CheckGearState()
    {
        var state = (_build, Level, Settings.Gear.MinPercent.Value);
        if (state == _gearState && _gearCacheClock.ElapsedMilliseconds < 30000) return;
        if (_build != _gearState.Build)
        {
            _slotWishes = _build.Slots.Select(GearLogic.Read).ToList();
            _fileWeights = GearWeights.Empty;
            Safely("Mod weights", () => _fileWeights = GearWeights.Load(System.IO.Path.Join(ConfigDirectory, "weights"), _build.Name));
        }

        _profile = BuildProfile.For(_build, _ownBuild, Level);
        _profile.Defences = _character?.Defences;
        _gearState = state;
        _gearCache.Clear();
        _gearCacheClock.Restart();
        _wornClock.Reset();
    }

    private Rating RateGear(Entity item)
    {
        if (item is not { Address: not 0 }) return null;
        var key = (item.Address, item.Id, _reader.ModHash(item));
        if (_gearCache.TryGetValue(key, out var b)) return b;
        _gearCache[key] = null; // stays like this if the reading below fails
        Safely("Read item", () => _gearCache[key] = Rate(_slotWishes, item));
        return _gearCache[key];
    }

    private Rating Rate(List<SlotWish> slots, Entity item) =>
        GearLogic.Rate(slots, _reader.ReadGear(item), Level, _reader.ClassOfBase, Settings.Gear.MinPercent / 100.0, _weights, _profile);

    private void ReadWorn()
    {
        if (_wornClock.IsRunning && _wornClock.ElapsedMilliseconds < 2000) return;
        _wornClock.Restart();
        var worn = _reader.Worn();
        _wornAddresses = worn.Values.Select(x => x.Address).ToHashSet();
        // Finding nothing rather means "unreadable" than "naked": then show no comparison
        _wornState = worn.Count == 0 ? null : worn.ToDictionary(x => x.Key, x => Rate(_slotWishes.Where(s => s.Slot.InventoryId == x.Key).ToList(), x.Value));
    }

    // For rings the weaker one counts, that is the one you would replace
    private Rating WornItem(Rating b)
    {
        if (_wornState == null || b.Slot == null) return null;
        var slotId = b.Slot.Slot.InventoryId;
        if (!slotId.StartsWith("Ring")) return _wornState.GetValueOrDefault(slotId);
        var (r1, r2) = (_wornState.GetValueOrDefault("Ring1"), _wornState.GetValueOrDefault("Ring2"));
        return (r1?.Points ?? 0) <= (r2?.Points ?? 0) ? r1 : r2;
    }

    private double? WornFor(Rating b) => _wornState == null || b.Slot == null ? null : WornItem(b)?.Points ?? 0;

    private bool IsBetter(Rating b) => b.Item.RequiredLevel <= Level && WornFor(b) is { } old && GearLogic.SeemsBetter(b, old) && PobConfirms(b.Item);
}
