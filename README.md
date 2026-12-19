# Equipment Check

An [ExileCore2](https://github.com/excore2) plugin for Path of Exile 2 that tells you which piece of gear to replace next, and finds it on the trade site within your budget.

It rebuilds your character in the calculation core of [Path of Building](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2) and measures items against what you wear. Path of Building does not have to be installed, the core is included.

![Gear check panel](docs/gear-check.png)

## What it does

| Where | What you see |
|---|---|
| Inventory | **Gear check**: what an ordinary and a very good item would bring on every slot. Quick wins first, then the big steps worth saving for, then the uniques worth a look. |
| Any item under the mouse | Damage and survival compared with the item you wear, as it is and with your runes and quality |
| Your gear slots | **Trade** buttons that open a finished search on the official trade site: weighted for your build, closing your resistance gaps, within a budget for your level |
| Player stalls | Only the item you travelled there for is highlighted, with what it would bring you |
| Copied items | Copy a few offers on the trade site and get them ranked, best first |
| Inventory, vendors, quest rewards, corpse window, piles to take from (War Provisions) | Matching gear is framed in six colours |
| Stash and guild stash | The same for the open tab, if you turn on **Also in the open stash tab** |

It only displays things. It never clicks, types, buys or sends anything, and it does not query the trade site: the whole search is inside the link your browser opens.

## In pictures

**Little to read, more under the mouse.** The gear check shows one line per slot: a sword for damage, a shield for survival, a skull for your minions. Hover a line, a heading or the percentage for what it means.

**Your item and the goal.** Hover a worn item while the gear check is open: what a better one would bring and which mods are missing.

<img src="docs/goal.png" width="750" alt="Comparison of a worn amulet with the goal">

**Unique items** (experimental). Every unique you could wear is measured on your character, with effects that Path of Building itself leaves out. The gear check names the ones that beat your item, a weapon also with your sceptre moved to the other hand. A unique you wear is only called weak if nothing speaks for it any more, and what no number contains is listed by name. A suggestion is a lead, not a promise: average rolls, and some effects can only be estimated. Check the item before you buy.

**Find it on the trade site.** One click opens the finished search. The hint shows what it looks for and why: mods by their value for your character, resistances you are short of, your level and a budget.

<img src="docs/trade-search.png" width="590" alt="Hint at a trade button">

**Vendors and quest rewards.** The colour tells how many useful mods an item has, the arrow that it beats what you wear. Every item under the mouse is measured. On the ground only identified items that fit your build get a note.

<img src="docs/vendor.png" width="900" alt="Vendor with framed items and the hint for an amulet">

**Compare offers.** Copy a few items on the trade site with Ctrl+C. They are measured against what you wear and sorted.

<img src="docs/copied-items.png" width="495" alt="List of copied items, best first">

**Player stalls.** The item you travelled there for stands out, with what it brings you.

<img src="docs/player-stall.png" width="617" alt="Highlighted ring in a player's shop">

**Import a build.** Paste a Path of Building link, choose what you want, done. Here in the window of Build Guide, in this plugin the form is at the top of the settings.

<img src="docs/import.png" width="870" alt="Form for a Path of Building link">

<sub>Drawn by the plugin's own code for an invented level 27 character, with real measurements. The graphics of the game are replaced by simple shapes.</sub>

## Install

1. In ExileCore2 open **PluginUpdater**, add the address of this repository and install. Or clone it into `Plugins/Source/EquipmentCheck`.
2. Restart ExileCore2 and enable **Equipment Check**.
3. Open your inventory and press **Gear check** above the weapon slot.

A `.build` file is optional. Without one, your socketed gems decide what you rely on. With one (from the game's Build Planner folder) the plugin also knows which weapons, uniques and special mods the author has in mind.

No file yet? Open **Import a Path of Building link** at the top of the settings and paste a link from pobb.in, poe.ninja, maxroll.gg or another known site. The plugin makes a build file for you and the game's own Build Planner. Existing files are never changed, and the site is only contacted when you press the button.

**The guide does not have to be good.** Once your character is rebuilt, every mod that exists on gear is measured on it once, in the background. These numbers decide about colours, gear check and trade search. The guide is a hint, not the judge. So "life + res", a copy of somebody's endgame gear or a file without any gear leads to the same advice as a detailed guide.

On the trade site click **Sum** in the results to see the strongest item first. The site does not allow links to set that.

### Good to know

- The measurements need an **English game client**. With other languages you get estimates.
- The core runs as its own process `luahost.exe` with low priority and about 500 MB of memory. It stops after ten minutes without work. Its source is in [core/host](core/host).
- Measuring all mods takes 2 to 5 seconds, for minion builds up to a minute. It is repeated after about three levels or when you change gems or weapon. Until then estimates apply.
- While the gear check is switched on, it is worked out in the background, with the inventory closed too, so it is ready when you open it. It uses the items read for Path of Building anyway and starts again only when your gear, character or guide changes; the core runs below normal priority.
- Uniques come after the mods, slot by slot, while the gear check is switched on. That takes about half a minute, for large minion armies a few. A bar shows how far it is. After that only slots with a new item are measured again. Mageblood and Headhunter help nearly everybody and are left out, you can change that list in the settings. A crown marks uniques that drop from one boss only, those are often expensive; they can be switched off too. Prices are not looked up, the plugin does not go online for them.
- Spectres and tamed beasts only count once the plugin has seen them. Summon them, the gear check tells you if they are missing.
- If it measures the wrong skill, choose another one under **Skill to measure**.
- You need to be logged in on the trade site, weighted searches are not available to guests.
- ExileCore2 reads the memory of the game. That is against the terms of the publisher. Use it at your own risk.

## How good are the recommendations?

Tested with publicly shared builds. Each recommendation was checked against the untouched original build in Path of Building.

| Check | Result |
|---|---|
| Quick wins that really were wins, 14 early mappers (level 64 to 86) | 19 of 19 |
| The same for 42 builds whose original file measures the same skill | 44 of 44 |
| The same for all 61 builds. In the others the file was saved with another skill selected | 58 of 67 |
| Share of the possible gain the recommendations reach, early mappers | 98 % |
| The same for finished endgame builds | 78 % |
| 79 real trade offers, same verdict as the original build | 94 % |
| 138 uniques worn in the 61 builds that are called weak | 6, without their effects it was 39 |
| Worn uniques that no other unique beats on the same character | 68 of 138 |

How much does the quality of the guide matter? The same 14 characters, each with different guides. 100 % is the best advice any of them led to.

| Guide | Share of the possible gain |
|---|---|
| None | 94 % |
| Only words such as "life + res" | 94 % |
| Official example of the game, written for a warrior | 94 % |
| Nothing but item rarity and stun threshold | 94 % |
| Copy of finished endgame gear | 95 to 97 % |
| Stat priority list for another class | 98 % |

Known limits: movement speed cannot be valued by Path of Building and counts extra. The plugin cannot read which passives belong to which weapon set. Conditions such as "enemy is frozen" are not assumed, unless they follow from your build like the chill of your own hits. Skills that a unique triggers by itself are not in the numbers, but named.

## Change it

Fork it. The repository is made so that you, or a coding assistant, can work on it without the game running:

```
dotnet run --project tests      # no game and no ExileCore2 needed
```

- **[AGENTS.md](AGENTS.md)** is the guide for coding assistants (Claude Code, Codex, Cursor and others) and the quickest introduction for people too: structure, rules, recipes, traps.
- **[docs/GAME-API.md](docs/GAME-API.md)** collects what was learned about reading the game.

After a game patch: `python tools/build_core.py <clone of PathOfBuilding-PoE2>` renews the core, `tools/export_trade_mods.py` and `tools/export_gem_tiers.py` renew the tables.

The sister plugin [Build Guide](../../../BuildGuide) shows a build step by step in the game. Both work on their own.

## Licence

[MIT](LICENSE). The calculation core belongs to the Path of Building community, also MIT. See [THIRD-PARTY.md](THIRD-PARTY.md).

This project is not affiliated with Grinding Gear Games.
