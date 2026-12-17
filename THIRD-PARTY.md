# Third-party material

| What | Where | Licence |
|---|---|---|
| [Path of Building (PoE2)](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2), calculation and data, unchanged except for what is left out | `pob/src`, `pob/runtime` | MIT, see [pob/LICENSE.md](pob/LICENSE.md), which also lists the libraries it contains (LuaJIT, dkjson, zlib and others) |
| Tables derived from its data | `Trade/trade-mods.json`, `Shared/gem-tiers.json`, `Shared/passive-tree.json`, `core/engine/passive_ids.lua` | Game data (c) Grinding Gear Games |
| Values for some minion mechanics that Path of Building lacks, taken from poe2db.tw and the patch notes | `core/engine/api/army.lua`, `core/engine/model/army.lua`, named in the comments | Game data (c) Grinding Gear Games |
| Effects of unique items that Path of Building leaves out, with numbers from poe2db.tw | `core/engine/unique_effects.lua`, `unique_estimates.lua`, `unique_pools.lua`, from [POB2Web](https://github.com/RenoBuster/POB2Web) | MIT, game data (c) Grinding Gear Games |
| Unique items that the release of Path of Building does not have yet | `core/engine/game_uniques.lua`, from POB2Web. Which ones exist: poe.ninja, their lines: poe2db.tw, checked against the data exported from the game | Item data (c) Grinding Gear Games |

Not included: ExileCore2 itself and anything from the trade site.
