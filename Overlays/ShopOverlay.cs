using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.Elements;
using ExileCore2.PoEMemory.MemoryObjects;
using PluginShared;
using static PluginShared.Hud;

namespace EquipmentCheck;

// Vendor window, in town and in the hideout
public partial class EquipmentCheckCore
{
    private readonly record struct TabMark(Element Button, int Number, int Tier, int Count, bool Better);

    private readonly Stopwatch _shopClock = new();
    private readonly Stopwatch _shopTabClock = new();
    private List<Reward> _shop = [];
    private List<TabMark> _shopTabs = [];
    private long _shopAddress;
    private long _shopTab;
    private int _shopRead = -1;
    private int _shopTabsRead;
    private bool _shopIsStall;
    private List<(Element Element, Entity Item)> _stallTargets = [];
    private long _stallReported;

    private void DrawVendor(IngameUIElements ui)
    {
        var window = IsOpen(ui.PurchaseWindowHideout) ? ui.PurchaseWindowHideout : IsOpen(ui.PurchaseWindow) ? ui.PurchaseWindow : null;
        if (window?.TabContainer is not { Address: not 0 } container)
        {
            _shopAddress = 0;
            return;
        }

        // Different vendor or different tab: read again immediately
        var openTab = container.VisibleStash?.Address ?? 0;
        var fresh = container.Address != _shopAddress || openTab != _shopTab;
        _shopAddress = container.Address;
        _shopTab = openTab;
        if (fresh || _shopClock.ElapsedMilliseconds > 400)
        {
            _shopClock.Restart();
            CheckGearState();
            ReadWorn();
            _shopIsStall = Settings.Gear.PlayerStalls && IsPlayerStall(container);
            if (_shopIsStall) ReadStall(container, window);
            else ReadOpenTab(container);
        }

        // In a player's stall only the item you came for lights up
        if (_shopIsStall)
        {
            foreach (var z in _stallTargets.Where(z => IsOpen(z.Element))) DrawTargetItem(z.Element.GetClientRect(), PobFor(PobItem(z.Item), true));
            return;
        }

        // The other tabs hardly change, so less often
        if (fresh || _shopTabClock.ElapsedMilliseconds > 2000)
        {
            _shopTabClock.Restart();
            _shopTabs = Settings.Gear.VendorTabs ? ReadOtherTabs(container) : [];
        }

        foreach (var m in _shop) DrawRewardMark(m.Element.GetClientRect(), m.Mark);
        DrawTabs(window);
    }

    private static string Price(Entity item) => item is { Address: not 0 } && item.TryGetComponent<Base>(out var b) ? b.PublicPrice : null;

    private bool IsPlayerStall(VendorStashTabContainer container)
    {
        var parts = (container.VisibleStash?.VisibleInventoryItems ?? []).Where(x => x is { Address: not 0, Item.Address: not 0 }).ToList();
        if (parts.Any(x => PlayerStall.IsPrice(Price(x.Item)))) return Settings.PricesReadable = true;
        // As long as no price has ever been readable, every vendor window in a hideout counts as a player stall. After that, one without prices is a normal vendor
        return !Settings.PricesReadable && GameController.Area.CurrentArea?.IsHideout == true;
    }

    private void ReadStall(VendorStashTabContainer container, PurchaseWindow window)
    {
        (_shop, _shopTabs) = ([], []);
        var stash = container.VisibleStash;
        var parts = (stash?.VisibleInventoryItems ?? []).Where(x => x is { Address: not 0, Item.Address: not 0 }).ToList();
        _shopRead = parts.Count;
        var marked = MarkedCells(stash);
        var signs = parts.Select(x => new PlayerStall.Signs(x.HasShinyHighlight, marked.Contains(x.Item.Address), x.isHighlighted,
            _copied.Count > 0 && PobItem(x.Item) is { } data && _copied.Any(k => PlayerStall.IsSame(k.Part, data)))).ToList();
        _stallTargets = PlayerStall.Targets(signs).Select(i => ((Element)parts[i], parts[i].Item)).ToList();
        if (parts.Count == 0 || _stallReported == container.Address) return;
        // Once per stall: shows how the game marks the item you came for
        _stallReported = container.Address;
        LogMessage($"Player stall ({(window.Address == GameController.IngameState.IngameUi.PurchaseWindowHideout?.Address ? "hideout window" : "town window")}): {parts.Count} items, {parts.Count(x => PlayerStall.IsPrice(Price(x.Item)))} with price, " +
                   $"shiny {signs.Count(z => z.Shiny)}, marked {signs.Count(z => z.Mark)}, search {signs.Count(z => z.Searched)}, copied {signs.Count(z => z.Copied)}, shown {_stallTargets.Count}");
    }

    /// <summary>Addresses of the items whose cell the game has coloured.</summary>
    private HashSet<long> MarkedCells(Inventory stash)
    {
        var result = new HashSet<long>();
        Safely("Stall marks", () =>
        {
            var cells = stash?.Highlights;
            if (cells is not { Count: > 0 and < 600 }) return;
            foreach (var p in stash.ServerInventory?.InventorySlotItems ?? [])
                if (p?.Item is { Address: not 0 } item && cells.Any(f => f.Position.X >= p.PosX && f.Position.X < p.PosX + Math.Max(1, p.SizeX) && f.Position.Y >= p.PosY && f.Position.Y < p.PosY + Math.Max(1, p.SizeY)))
                    result.Add(item.Address);
        });
        return result;
    }

    private void ReadOpenTab(VendorStashTabContainer container)
    {
        var list = (container.VisibleStash?.VisibleInventoryItems ?? []).Where(x => x is { Address: not 0, Item.Address: not 0 })
            .Select(x => (Element: (Element)x, Mark: RateReward(x.Item) with { TypeFits = false })).ToList();
        _shopRead = list.Count;
        // "BEST" only if buying pays off compared to what is worn
        var best = list.Where(x => x.Mark.Better).Select(x => x.Mark.Gear.Points).DefaultIfEmpty().Max();
        _shop = list.Where(x => !x.Mark.Empty)
            .Select(x => new Reward(x.Element, x.Mark with { Best = x.Mark.Better && x.Mark.Gear.Points >= best - 0.01 })).ToList();
    }

    private List<TabMark> ReadOtherTabs(VendorStashTabContainer container)
    {
        var result = new List<TabMark>();
        var tabs = container.Inventories ?? [];
        _shopTabsRead = tabs.Count;
        for (var i = 0; i < tabs.Count; i++)
        {
            if (tabs[i]?.Inventory is not { Address: not 0 } inventory || inventory.IsVisible) continue;
            var marks = (inventory.ServerInventory?.Items ?? []).Where(x => x is { Address: not 0, Path: not null }).Select(RateReward).ToList();
            var hits = marks.Where(x => x.Gear is { Tier: > 0 }).ToList();
            if (hits.Count == 0) continue;
            result.Add(new TabMark(tabs[i].TabButton, i + 1, hits.Max(x => x.Gear?.Tier ?? 0), hits.Count, hits.Any(x => x.Better)));
        }

        return result;
    }

    private void DrawTabs(PurchaseWindow window)
    {
        var withoutButton = new List<TabMark>();
        foreach (var t in _shopTabs)
        {
            if (IsOpen(t.Button) && t.Button.GetClientRect() is { Width: > 8, Height: > 8 } rect) DrawTabMark(rect, t.Tier, t.Better);
            else withoutButton.Add(t);
        }

        // If the tabs cannot be found, at least as text
        if (withoutButton.Count > 0) DrawTabText(window.GetClientRect(), withoutButton.Select(x => (x.Number, x.Count, x.Tier)).ToList());
    }
}
