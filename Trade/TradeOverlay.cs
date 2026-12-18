using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using ExileCore2;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;
using PluginShared;
using static PluginShared.Hud;
using static PluginShared.Texts;

namespace EquipmentCheck;

// Buttons at the gear slots: open a ready-made search on the official trade site in the browser
public partial class EquipmentCheckCore
{
    private record TradeButton(string SlotId, Element Element, TradeLink Exact, TradeLink Wide, TradeLink Expensive, TradeLink Unique, bool UniqueWorn, Dictionary<string, int> Closable, bool Recommended);

    private static readonly (string SlotId, InventoryIndex Index)[] TradeSlots =
    [
        ("Weapon1", InventoryIndex.LWeapon), ("Offhand1", InventoryIndex.RWeapon), ("Weapon2", InventoryIndex.LWeaponSwap), ("Offhand2", InventoryIndex.RWeaponSwap),
        ("Helm1", InventoryIndex.Helm), ("Amulet1", InventoryIndex.Amulet), ("BodyArmour1", InventoryIndex.Chest), ("Ring1", InventoryIndex.LRing), ("Ring2", InventoryIndex.RRing),
        ("Gloves1", InventoryIndex.Gloves), ("Belt1", InventoryIndex.Belt), ("Boots1", InventoryIndex.Boots)
    ];

    private readonly Stopwatch _tradeClock = new();
    private List<TradeButton> _tradeButtons = [];
    private string _tradeHint = "";

    private void DrawTrade(IngameUIElements ui)
    {
        if (!IsOpen(ui.InventoryPanel))
        {
            _tradeClock.Reset(); // immediately fresh next time it opens
            return;
        }

        if (!_tradeClock.IsRunning || _tradeClock.ElapsedMilliseconds > 3000)
        {
            _tradeClock.Restart();
            CheckGearState();
            _tradeButtons = CreateTradeButtons(ui);
        }

        // Both weapon sets are in the same place: only one button there
        var high = CheckIsOpen ? Style.Size + 12 : 0; // Room for the bar of the gear check
        foreach (var k in _tradeButtons.Where(k => IsOpen(k.Element)).DistinctBy(k => ((int)k.Element.GetClientRect().X / 8, (int)k.Element.GetClientRect().Y / 8)))
            DrawTradeButton(k.SlotId, Above(k.Element.GetClientRect(), high), k.Exact, k.Wide, k.Unique, k.UniqueWorn, k.Closable, k.Recommended);
    }

    private static ExileCore2.Shared.RectangleF Above(ExileCore2.Shared.RectangleF r, float spacing) => new(r.X, r.Y, r.Width, r.Height - spacing);

    private List<TradeButton> CreateTradeButtons(IngameUIElements ui)
    {
        var options = CurrentTradeOptions();
        var worn = _reader.Worn().ToDictionary(x => x.Key, x => _reader.ReadGear(x.Value));
        var result = new List<TradeButton>();
        foreach (var (slotId, index) in TradeSlots)
        {
            if (ui.InventoryPanel[index] is not { Address: not 0 } element) continue;
            var has = worn.GetValueOrDefault(slotId);
            var itemClass = CheckedClass(slotId, has) ?? GearLogic.ClassForSlot(_slotWishes, slotId, Level, _reader.ClassOfBase, has?.ItemClass, _profile);
            // The attributes given by the old item are missing after the swap
            var o = WithoutAttributesOf(options, has);
            TradeLink exact = null, wide = null, expensive = null;
            if (itemClass != null)
            {
                // The items the gear check measured: the searches look for what was promised there
                var state = _check?.States.FirstOrDefault(s => s.SlotId == slotId && s.ItemClass == itemClass && PobText.From(s.Item) == PobText.From(has));
                exact = TradeSearch.ForSlot(itemClass, _slotWishes, _reader.ClassOfBase, _weights, _profile, has, o, false, state?.Simple);
                wide = TradeSearch.ForSlot(itemClass, _slotWishes, _reader.ClassOfBase, _weights, _profile, has, o, true, state?.Simple);
                // For the big steps in the gear check: same hurdle, more money
                expensive = TradeSearch.ForSlot(itemClass, _slotWishes, _reader.ClassOfBase, _weights, _profile, has, o with { Budget = o.Budget * 5 }, false, state?.Full);
            }

            var unique = _slotWishes.Where(s => s.Slot.InventoryId == slotId && s.Slot.IsActive(Level)).Select(s => s.Slot.UniqueName).FirstOrDefault(x => !string.IsNullOrEmpty(x));
            var uniqueLink = unique == null ? null : TradeSearch.ForUnique(unique, options, true);
            if (exact != null || uniqueLink != null) result.Add(new TradeButton(slotId, element, exact, wide, expensive, uniqueLink, unique != null && has?.UniqueName == unique, TradeSearch.Closable(itemClass, has, options), false));
        }

        // Highlight the two slots where the gaps are cheapest to close: much gain, little loss on the old item
        double Suitability(TradeButton k) => k.Exact == null ? 0 : k.Closable.Values.Sum() * (1 - Math.Clamp(k.Exact.Worn / 100, 0, 0.9));
        var best = result.Where(k => k.Closable.Values.Sum() >= 8).OrderByDescending(Suitability).Take(2).Select(k => k.SlotId).ToHashSet();
        return result.Select(k => k with { Recommended = best.Contains(k.SlotId) }).ToList();
    }

    // Search and gear check must mean the same weapon type. The check has measured which one brings more
    private string CheckedClass(string slotId, ItemData has) =>
        _check is { Measured: true } && _check.States.FirstOrDefault(s => s.SlotId == slotId) is { } state && PobText.From(state.Item) == PobText.From(has) ? state.ItemClass : null;

    private TradeOptions CurrentTradeOptions()
    {
        var s = Settings.Trade;
        var league = s.League.Value?.Trim();
        if (string.IsNullOrEmpty(league)) league = GameController.IngameState.ServerData?.League?.Trim();
        _tradeHint = string.IsNullOrEmpty(league) ? L("League not readable, please enter it in the settings", "Liga nicht lesbar, bitte in den Einstellungen eintragen")
            : league.Contains("SSF", StringComparison.OrdinalIgnoreCase) ? L("Solo self-found: you cannot trade here", "Solo Self-Found: hier kannst du nicht handeln") : "";
        var o = new TradeOptions
        {
            League = string.IsNullOrEmpty(league) ? "Standard" : league, Level = Level, MaxPrice = s.MaxPrice, Budget = s.Budget > 0 ? s.Budget : TradeSearch.TypicalBudget(Level), MorePercent = s.MorePercent, WithoutLogin = s.WithoutLogin,
            Resistance = s.Gaps ? _character?.Resistance : null, FreeSpirit = _character?.FreeSpirit,
            SaleType = TradeSearch.SaleTypes.FirstOrDefault(x => x.Display == s.SaleType.Value).Value ?? "securable"
        };
        if (GameController.Player?.TryGetComponent<Player>(out var p) == true) o = o with { Str = Plausible(p.Strength), Dex = Plausible(p.Dexterity), Int = Plausible(p.Intelligence) };
        return o;

        static int Plausible(int x) => x is > 0 and < 5000 ? x : 0;
    }

    private static TradeOptions WithoutAttributesOf(TradeOptions o, ItemData item)
    {
        if (item == null) return o;
        int Gives(string attribute) => (int)item.Mods.Select(GearLogic.Clean).Where(m => !m.Contains('%'))
            .Where(m => GearLogic.Words(m) is var w && (w.SetEquals([attribute]) || w.SetEquals(["all", "attribute"]))).Sum(m => GearLogic.Number(m) ?? 0);
        int Remaining(int has, string attribute) => has == 0 ? 0 : Math.Max(1, has - Gives(attribute));
        return o with { Str = Remaining(o.Str, "strength"), Dex = Remaining(o.Dex, "dexterity"), Int = Remaining(o.Int, "intelligence") };
    }

    private void OpenLink(TradeLink link)
    {
        if (link == null) return;
        Safely("Open trade link", () => Process.Start(new ProcessStartInfo(link.Url) { UseShellExecute = true })?.Dispose());
    }
}
