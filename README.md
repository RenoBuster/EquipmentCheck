# Equipment Check

An [ExileCore2](https://github.com/excore2) plugin for Path of Exile 2 that tells you which piece of gear to replace next, and finds it on the trade site within your budget.

It rebuilds your character in the calculation core of [Path of Building](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2) and measures items against what you wear. Path of Building does not have to be installed, the core is included.

![Gear check panel](docs/gear-check.png)

## What it does

| Where | What you see |
|---|---|
| Inventory | **Gear check**: what an ordinary and a very good item would bring on every slot. Quick wins first, then the big steps worth saving for. |
| Any item under the mouse | Damage and survival compared with the item you wear, as it is and with your runes and quality |
| Your gear slots | **Trade** buttons that open a finished search on the official trade site: weighted for your build, closing your resistance gaps, within a budget for your level |
| Player stalls | Only the item you travelled there for is highlighted, with what it would bring you |
| Copied items | Copy a few offers on the trade site and get them ranked, best first |
| Vendors, quest rewards, corpse window | Matching gear is framed in six colours |

It only displays things. It never clicks, types, buys or sends anything, and it does not query the trade site: the whole search is inside the link your browser opens.

## Install

1. In ExileCore2 open **PluginUpdater**, add the address of this repository and install. Or clone it into `Plugins/Source/EquipmentCheck`.
2. Restart ExileCore2 and enable **Equipment Check**.
3. Open your inventory and press **Gear check** above the weapon slot.

A `.build` file is optional. Without one, your socketed gems decide what you rely on. With one (from the game's Build Planner folder) the plugin also knows which mods the author wants on which slot.

On the trade site click **Sum** in the results to see the strongest item first. The site does not allow links to set that.

### Good to know

- The measurements need an **English game client**. With other languages you get estimates.
- The core runs as its own process `luahost.exe` with low priority and about 500 MB of memory. It stops after ten minutes without work. Its source is in [core/host](core/host).
- If it measures the wrong skill, choose another one under **Skill to measure**.
- You need to be logged in on the trade site, weighted searches are not available to guests.
- ExileCore2 reads the memory of the game. That is against the terms of the publisher. Use it at your own risk.

## How good are the recommendations?

Tested with publicly shared builds. Each recommendation was checked against the untouched original build in Path of Building.

| Check | Result |
|---|---|
| Quick wins that really were wins, 14 early mappers (level 64 to 86) | 17 of 17 |
| The same for all 62 builds | 51 of 57 |
| Share of the possible gain the recommendations reach, early mappers | 98 % |
| The same for finished endgame builds | 82 % |
| 79 real trade offers, same verdict as the original build | 94 % |

Known limits: movement speed cannot be valued by Path of Building and counts extra. The plugin cannot read which spectre you raised or which passives belong to which weapon set. Conditions such as "enemy is frozen" are not assumed.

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
