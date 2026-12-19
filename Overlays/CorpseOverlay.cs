using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.Elements.InventoryElements;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;
using PluginShared;
using static PluginShared.Hud;
using static PluginShared.Texts;

namespace EquipmentCheck;

// "Corpse" window: the gear of a defeated leader (league Conquerors of Wraeclast). And windows where you pick items from a
// pile, such as "War Provisions" with "Take 1 item". ExileCore2 knows neither. A corpse is recognised by gear on single slots,
// a pile by the line that says how many items to take.
public partial class EquipmentCheckCore
{
    private record CorpseItem(Element Element, ItemData Data, Rating Rating, bool Better, bool Wearable, TradeEstimate TradeEstimate, TradeLink Price);

    private readonly Stopwatch _corpseClock = new();
    private readonly Stopwatch _corpseSearchClock = new();
    private readonly Dictionary<long, (int Attempt, long LastUsed)> _windowsChecked = [];
    private Element _corpse;
    private bool _corpseChoice; // a pile to take items from, not a corpse
    private long _corpseLogged; // the window whose items were written to the log
    private long _corpseLast; // the window found last: looked at again without waiting, it may open again any moment
    private readonly HashSet<long> _windowsReported = []; // windows with gear that were not recognised, written to the log once
    private bool _corpseHidden; // the items of the window only count when hidden ones are looked at too
    private bool _corpseDumped; // the structure of a pile window was written to the log once
    private List<CorpseItem> _corpseItems = [];
    private int _corpseRead = -1;

    private void DrawCorpse(IngameUIElements ui)
    {
        if (!IsOpen(_corpse))
        {
            if (_corpse != null) ForgetCorpse("closed");
            _corpseItems = [];
            if (_corpseSearchClock.IsRunning && _corpseSearchClock.ElapsedMilliseconds < 300) return;
            _corpseSearchClock.Restart();
            (_corpse, _corpseChoice) = FindCorpse(ui);
            if (_corpse == null) return;
            _corpseClock.Reset();
            LogMessage($"{(_corpseChoice ? "Window to take items from" : "Corpse window")} found at {_corpse.PathFromRoot}");
        }

        if (!_corpseClock.IsRunning || _corpseClock.ElapsedMilliseconds > 500)
        {
            _corpseClock.Restart();
            CheckGearState();
            ReadWorn();
            _corpseItems = ReadCorpse(_corpse);
            _corpseRead = _corpseItems.Count;
            // The game may keep a closed window visible and only empty it. Then the next one has to be found anew
            if (_corpseItems.Count == 0)
            {
                ForgetCorpse("empty");
                return;
            }

            if (_corpseLogged != _corpse.Address)
            {
                // Once per window: what was read. Without it nobody can tell why nothing is marked
                _corpseLogged = _corpse.Address;
                LogMessage($"{_corpseItems.Count} items read, {_corpseItems.Count(t => t.Rating is { Tier: > 0 })} fit the build, {_corpseItems.Count(t => t.TradeEstimate.Tier > 0)} might sell:\n" +
                    string.Join("\n", _corpseItems.Select(t => $"  {t.Data.ItemClass} {t.Data.DisplayName}: {t.Data.Mods.Count} mods, build {t.Rating?.Tier ?? 0}, sell {t.TradeEstimate.Tier} ({t.TradeEstimate.Points:0.0})")));
            }
        }

        foreach (var t in _corpseItems)
        {
            var r = t.Element.GetClientRect();
            DrawCorpseMark(r, t.Rating, t.Better, t.TradeEstimate, t.Wearable);
            if (t.TradeEstimate.Tier > 0) DrawPriceButton(t.Element.Address.ToString("x"), r, t.Price, t.TradeEstimate);
        }

        // From a pile only one or a few are taken: the best for you and the most valuable, not the whole list
        if (_corpseItems.Count > 0)
            DrawCorpseVerdict(_corpse.GetClientRect(),
                _corpseItems.Where(t => t.Better).OrderByDescending(t => t.Rating.Points).Select(Name).Take(_corpseChoice ? 1 : 99).ToList(),
                _corpseItems.Where(t => t.TradeEstimate.Tier > 0).OrderByDescending(t => t.TradeEstimate.Tier).ThenByDescending(t => t.TradeEstimate.Points)
                    .Select(t => $"{Name(t)} {(t.TradeEstimate.PriceExalted is { } p ? $"(~{p:0.#} ex)" : t.TradeEstimate.Signs)}").Take(_corpseChoice ? 2 : 99).ToList(), _corpseChoice);
        return;

        static string Name(CorpseItem t) => t.Data.DisplayName;
    }

    private List<CorpseItem> ReadCorpse(Element window)
    {
        var options = CurrentTradeOptions();
        var result = new List<CorpseItem>();
        foreach (var (element, item) in Gear(window, _corpseChoice ? Pile : 12, _corpseHidden))
        {
            if (_reader.ReadGear(item) is not { } data) continue;
            var b = RateGear(item);
            var estimate = TradeValue.Estimate(data, NinjaPrice(item, data));
            var wearable = data.RequiredLevel <= Level && IsEnough(options.Str, data.Str) && IsEnough(options.Dex, data.Dex) && IsEnough(options.Int, data.Int);
            result.Add(new CorpseItem(element, data, b, wearable && b is { Tier: > 0 } && IsBetter(b), wearable, estimate, estimate.Tier > 0 ? TradeSearch.Similar(data, estimate, options) : null));
        }

        return result;

        static bool IsEnough(int has, int needs) => has == 0 || needs <= has;
    }

    /// <summary>Price from the NinjaPricer plugin in Exalted Orbs, only useful for uniques. 0: unknown.</summary>
    private double NinjaPrice(Entity item, ItemData data)
    {
        if (string.IsNullOrEmpty(data.UniqueName)) return 0;
        var price = 0.0;
        Safely("NinjaPricer", () => price = GameController.PluginBridge.GetMethod<Func<Entity, double>>("NinjaPrice.GetValue")?.Invoke(item) ?? 0);
        return price;
    }

    private const int Pile = 60; // items read at most from a window to take items from

    private void ForgetCorpse(string why)
    {
        LogMessage($"{(_corpseChoice ? "Window to take items from" : "Corpse window")} {why}");
        (_corpseLast, _corpse, _corpseLogged, _corpseItems) = (_corpse?.Address ?? 0, null, 0, []);
        _windowsChecked.Remove(_corpseLast);
    }

    private (Element Window, bool Choice) FindCorpse(IngameUIElements ui)
    {
        _corpseHidden = false;
        var screen = GameController.Window.GetWindowRectangleTimeCache;
        var known = new (string Name, Element Window)[]
            {
                ("inventory", ui.InventoryPanel), ("stash", ui.StashElement), ("guild stash", ui.GuildStashElement), ("vendor", ui.PurchaseWindow), ("vendor", ui.PurchaseWindowHideout),
                ("selling", ui.SellWindow), ("selling", ui.SellWindowHideout), ("trade", ui.TradeWindow), ("quest reward", ui.QuestRewardWindow), ("skills", ui.SkillPanel),
                ("passive tree", ui.TreePanel), ("gemcutting", ui.GemcuttingWindow), ("ritual", ui.RitualWindow), ("haggle", ui.HaggleWindow), ("world map", ui.WorldMap)
            }.Where(x => x.Window is { Address: not 0 }).GroupBy(x => x.Window.Address).ToDictionary(g => g.Key, g => string.Join("/", g.Select(x => x.Name).Distinct()));
        var now = Environment.TickCount64;
        foreach (var child in ui.Children ?? [])
        {
            if (child is not { Address: not 0 }) continue;
            // ExileCore2 may take the window found before for one of its own after it was opened once. It is still ours
            if (known.TryGetValue(child.Address, out var knownAs))
            {
                if (child.Address != _corpseLast) continue;
                if (child.IsVisible && _windowsReported.Add(child.Address)) LogMessage($"The window found before is now known to ExileCore2 as the {knownAs} window, checked all the same");
            }

            if (!child.IsVisible)
            {
                _windowsChecked.Remove(child.Address); // check again next time it opens
                _windowsReported.Remove(child.Address);
                continue;
            }

            // Check freshly opened windows immediately, permanently visible ones rarely
            var (attempts, lastOne) = _windowsChecked.GetValueOrDefault(child.Address);
            if (attempts >= 5 && now - lastOne < 4000 && child.Address != _corpseLast) continue;
            _windowsChecked[child.Address] = (attempts + 1, now);
            var r = child.GetClientRect();
            if (r.Width < 200 || r.Height < 200 || r.Width > screen.Width * 0.9f && r.Height > screen.Height * 0.9f) continue;
            var parts = Gear(child, Pile);
            if (IsCorpse(parts)) return (child, false);
            // The window found before is the same kind when it opens again, even if its line now reads differently
            if (parts.Count >= 2 && (IsChoice(child) || child.Address == _corpseLast))
            {
                if (!_corpseDumped)
                {
                    _corpseDumped = true;
                    LogMessage("Structure of the window:\n" + Structure(child));
                }

                return (child, true);
            }

            // Opened a second time, the game shows the items without the elements in between saying so. Then they are taken
            // from where they lie, inside the window
            if (child.Address == _corpseLast && parts.Count < 2)
            {
                var hidden = Gear(child, Pile, true);
                if (_windowsReported.Add(child.Address))
                    LogMessage($"The window found before is open again at {child.PathFromRoot}: {parts.Count} items visible, {hidden.Count} counting hidden ones. Structure:\n" + Structure(child));
                if (hidden.Count >= 2)
                {
                    _corpseHidden = true;
                    return (child, true);
                }
            }

            if (parts.Count >= 2 && _windowsReported.Add(child.Address))
                LogMessage($"Window with {parts.Count} items not recognised at {child.PathFromRoot}, its line: \"{child.FindChildRecursive("Take ", true)?.TextNoTags ?? "none"}\"");
        }

        return (null, false);
    }

    // "Take 1 item": only the English client is understood, like everywhere Path of Building is involved
    private static bool IsChoice(Element window) =>
        window.FindChildRecursive("Take ", true)?.TextNoTags is { } text && System.Text.RegularExpressions.Regex.IsMatch(text.Trim(), @"^Take \d+ items?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    // Two to ten items, each kind at most once, only rings and weapons twice: no vendor and no stash looks like this
    private bool IsCorpse(List<(Element Element, Entity Item)> parts)
    {
        if (parts.Count is < 2 or > 12) return false;
        var slotIds = parts.Select(t => _reader.ReadGear(t.Item) is { } d && GearLogic.SlotNames(d.ItemClass) is { Length: > 0 } p ? p[0] : null).ToList();
        return slotIds.All(p => p != null) && slotIds.Distinct().Count() >= 2 && slotIds.GroupBy(p => p).All(g => g.Count() == 1 || g.Count() == 2 && (g.Key == "Ring1" || GearLogic.IsWeaponSlot(g.Key)));
    }

    /// <summary>All visible gear in a window, up to one more than <paramref name="most"/>. Limited, so large windows do not slow the game down.</summary>
    /// <param name="hidden">Also below elements that say they are hidden. Then only items lying inside the window count</param>
    private static List<(Element Element, Entity Item)> Gear(Element window, int most = 12, bool hidden = false)
    {
        var result = new List<(Element, Entity)>();
        var pending = new Queue<(Element Element, int Deep)>();
        var area = hidden ? window.GetClientRect() : default;
        pending.Enqueue((window, 0));
        for (var n = 0; pending.Count > 0 && n < 500 + 20 * most && result.Count <= most; n++)
        {
            var (e, depth) = pending.Dequeue();
            if (e.Type == ElementType.InventoryItem)
            {
                if (e.AsObject<NormalInventoryItem>()?.Item is { Address: not 0 } item && item.Path?.StartsWith("Metadata/Items", StringComparison.OrdinalIgnoreCase) == true &&
                    (!hidden || e.GetClientRect() is var r && r.Width > 10 && r.Height > 10 && area.Contains(r.Center)))
                    result.Add((e, item));
                continue;
            }

            if (depth >= (hidden ? 10 : 8) || e.ChildCount is <= 0 or > 200) continue;
            foreach (var child in e.Children ?? [])
                if (child is { Address: not 0 } && (hidden || child.IsVisibleLocal)) pending.Enqueue((child, depth + 1));
        }

        return result;
    }

    /// <summary>The tree of a window for the log, as far as it has children or items: to see where the items are.</summary>
    private static string Structure(Element window)
    {
        var lines = new List<string>();
        var pending = new Queue<(Element Element, string Path, int Deep)>();
        pending.Enqueue((window, "", 0));
        while (pending.Count > 0 && lines.Count < 60)
        {
            var (e, path, depth) = pending.Dequeue();
            var item = e.Type == ElementType.InventoryItem ? e.AsObject<NormalInventoryItem>()?.Item?.Path : null;
            if (e.ChildCount > 0 || item != null)
            {
                var r = e.GetClientRect();
                lines.Add($"  {(path.Length == 0 ? "." : path)} {e.Type} visible {e.IsVisibleLocal} children {e.ChildCount} at {r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0}{(item != null ? " item " + item[(item.LastIndexOf('/') + 1)..] : "")}");
            }

            if (depth >= 10 || e.ChildCount is <= 0 or > 200) continue;
            var i = 0;
            foreach (var child in e.Children ?? [])
            {
                if (child is { Address: not 0 }) pending.Enqueue((child, path + "/" + i, depth + 1));
                i++;
            }
        }

        return string.Join("\n", lines);
    }

    /// <summary>For the diagnostics button: which windows are open, in case the corpse window is not recognised.</summary>
    private string DiagnosticsWindows()
    {
        var lines = new List<string> { "Open windows:" };
        Safely("Diagnostics windows", () =>
        {
            foreach (var child in (GameController.IngameState.IngameUi.Children ?? []).Where(IsOpen))
            {
                var r = child.GetClientRect();
                if (r.Width < 200 || r.Height < 200) continue;
                var parts = Gear(child);
                lines.Add($"  {child.PathFromRoot} {r.Width:0}x{r.Height:0} children {child.ChildCount}, items {parts.Count}: {string.Join(", ", parts.Take(10).Select(t => _reader.ReadGear(t.Item)?.ItemClass ?? t.Item.Path))}");
            }

            foreach (var h in GameController.IngameState.ServerData?.NPCInventories ?? [])
                if (h?.Inventory is { Address: not 0, ItemCount: > 0 and < 100 } inv) lines.Add($"  NPC inventory {h.Id} slot {inv.InventSlot}: {inv.ItemCount} items");
        });
        return string.Join("\n", lines);
    }
}
