using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using ExileCore2.PoEMemory;
using ExileCore2.PoEMemory.MemoryObjects;
using PluginShared;
using static PluginShared.Hud;

namespace EquipmentCheck;

// Quest reward window ("Select One Reward")
public partial class EquipmentCheckCore
{
    private readonly record struct Reward(Element Element, RewardMark Mark);

    private readonly Stopwatch _rewardClock = new();
    private List<Reward> _rewards = [];
    private List<string> _expectedTypes = [];
    private int _rewardsRead = -1;

    private void DrawRewards(IngameUIElements ui)
    {
        var window = ui.QuestRewardWindow;
        if (!IsOpen(window)) return;
        if (!_rewardClock.IsRunning || _rewardClock.ElapsedMilliseconds > 400)
        {
            _rewardClock.Restart();
            CheckGearState();
            ReadWorn();
            _expectedTypes = GearLogic.ExpectedClasses(_slotWishes, Level, _reader.ClassOfBase).ToList();
            var list = (window.GetPossibleRewards() ?? []).Where(x => x.Item1 is { Address: not 0 } && x.Item2 is { Address: not 0 })
                .Select(x => (Element: x.Item2, Mark: RateReward(x.Item1))).ToList();
            _rewardsRead = list.Count;

            // Highlight the best item, but only if there is a choice at all
            var best = list.Select(x => x.Mark.Gear is { Tier: > 0 } g ? g.Points : 0).DefaultIfEmpty().Max();
            _rewards = list.Select(x => new Reward(x.Element,
                x.Mark with { Best = list.Count > 1 && best > 0 && x.Mark.Gear is { Tier: > 0 } g && g.Points >= best - 0.01 })).ToList();
        }

        if (_rewards.Count == 0) return;
        foreach (var b in _rewards) DrawRewardMark(b.Element.GetClientRect(), b.Mark);
        if (_rewards.All(x => x.Mark.Empty)) DrawNothingFits(window.GetClientRect(), _expectedTypes);
    }

    private RewardMark RateReward(Entity item)
    {
        var gear = RateGear(item);
        return new RewardMark
        {
            Gear = gear,
            Better = gear is { Tier: > 0 } && IsBetter(gear) && Settings.Gear.Compare,
            TypeFits = _reader.ReadGear(item) is { } data && GearLogic.SlotNames(data.ItemClass)?.Any(GearLogic.IsWeaponSlot) == true && _expectedTypes.Contains(data.ItemClass)
        };
    }
}
