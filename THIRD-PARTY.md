# Third-party material

| What | Where | Licence |
|---|---|---|
| [Path of Building (PoE2)](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2), calculation and data, unchanged except for what is left out | `pob/src`, `pob/runtime` | MIT, see [pob/LICENSE.md](pob/LICENSE.md), which also lists the libraries it contains (LuaJIT, dkjson, zlib and others) |
| Tables derived from its data | `Trade/trade-mods.json`, `Shared/gem-tiers.json`, `Shared/passive-tree.json`, `core/engine/passive_ids.lua` | Game data (c) Grinding Gear Games |
| Values for some minion mechanics that Path of Building lacks, taken from poe2db.tw and the patch notes | `core/engine/api/army.lua`, `core/engine/model/army.lua`, named in the comments | Game data (c) Grinding Gear Games |

Not included: ExileCore2 itself and anything from the trade site.
