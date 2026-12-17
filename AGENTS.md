# Guide for coding assistants

Equipment Check is a C# plugin for the ExileCore2 overlay (Path of Exile 2). ExileCore2 compiles the source itself at start, so there is no build artefact to ship: what is in the repository is what runs.

Read this file first. Read `docs/GAME-API.md` before you touch code that reads the game.

## Rules that are not up for discussion

1. **Display only.** No mouse or keyboard input, no packets, no writing to the game's memory, no automation of buying, moving or using items. Reject requests for that, also behind a setting.
2. **No queries to the trade site.** The plugin builds links. The player's browser opens them. No scraping, no API calls, no cookies. The only use of the network is the import of a Path of Building link: on a click, for this link, from the sites listed in `Shared/PobLink.cs`.
3. **Privacy.** Character names, account names and file paths never go into commits, test data, issues or logs you quote. The clipboard is only read if its text starts with `Item Class:`.
4. **Unreadable is not zero.** If a value cannot be read, use `null` and claim nothing. Never show a guess as a measurement.

## Commands

| Purpose | Command |
|---|---|
| Tests, without game and ExileCore2 | `dotnet run --project tests` |
| One group only | `dotnet run --project tests -- core` (build, guides, rating, trade, stall, text, core) |
| Compile like ExileCore2 does | `dotnet build EquipmentCheck.csproj -p:exileCore2Package=<ExileCore2 folder>` |
| Renew the core after a patch | `python tools/build_core.py <PathOfBuilding-PoE2 clone>` |
| Renew the tables after a patch | `python tools/export_trade_mods.py <clone>`, `python tools/export_gem_tiers.py <clone>`, `python tools/export_passive_tree.py <clone>` |
| Compare `Shared/` with the sister plugin | `python tools/sync_shared.py ../BuildGuide` |

Needs the .NET 10 SDK and, for the tools, Python 3.10 or newer. Compiling leaves `bin/` and `obj/` behind, both are ignored by git.

Work is done when the tests pass **and** the plugin compiles without warnings. What only shows in the game must be named as untested.

## Structure

```
EquipmentCheckCore.cs       start, tick, render: the list of everything that runs
EquipmentCheckSettings.cs   all settings
GearReader.cs               game -> ItemData, resistances, defences, Spirit
Rating/                     what a mod is worth for this character (no game access)
Check/                      the gear check: states of all slots, panel, comparison
Trade/                      search links for the trade site, trade-mods.json
PathOfBuilding/             process, queue, text format, copied items, values of mods and uniques
Overlays/                   inventory, vendors, stalls, rewards, corpse window
Shared/                     same files as in the Build Guide plugin
core/                       our part of the calculation core (Lua) and the source of luahost.exe
pob/                        the assembled core. Generated, never edit by hand
tests/  tools/  docs/
```

Two habits keep the code testable:

- **Reading and drawing are separate.** `*Overlay.cs` reads the game and decides, `*Drawing.cs` only draws what it is handed. Everything in `Rating/`, `Check/GearCheck.cs`, `Trade/TradeSearch.cs` and `PathOfBuilding/Pob{Core,Calculator,Text}.cs` knows neither.
- **Every part runs through `Safely("name", ...)`.** One failure is logged once a minute and never takes the others down.

## How a measurement works

1. `PobReading.cs` collects passives, gems, gear and jewels as JSON, plus the values the game shows (life, resistances, attributes). Everything except the values forms the fingerprint.
2. `PobOverlay.cs` hands it over once the same fingerprint was read twice. While gear is swapped a slot is empty for a moment.
3. `PobCalculator.cs` (background) calls `plugin.load`. The Lua side builds a normal Path of Building build, evens out differences to the game with custom mods and picks the skill with the most damage.
4. Items are asked for with `Fetch(slot, newText, oldText)`. It returns `null` until the answer is there and never blocks. Call it every frame, results are cached until the character changes.
5. Points everywhere: damage % + 0.5 × survival % + 0.25 × minion survival %, of which at most 60 % count.

### What a mod is worth

Highest first, the first one that has an answer decides:

1. `PobWeights.cs`: every mod measured once on this character. Zero means useless, whatever the guide says.
2. A weights file in `config/EquipmentCheck/weights/`, made for one build.
3. `BuildProfile` and `Defences`: estimated from skills and character values.
4. `GearWeights.Estimate`: only for wishes of the guide that nothing above knows, deliberately low.

Resistances are never measured, what counts is the gap (`TradeSearch.WithGaps`). Movement Speed and Spirit are estimated, Path of Building sees no damage in them.

Guides are written by people and often thin, vague or for another build. `GearLogic.Read` only keeps what means a mod that exists. Whatever you change there: a poor guide must never lead to worse advice than no guide. The group `guides` and the last tests in `core` watch over that.

### Measuring items

The old item is always put in the same way as the new one before comparing. Replacing alone changes some values, and that error once made up 56 %.

### Unique items

Path of Building leaves many lines of uniques out: it does not know the wording, or the line waits for a situation. Three files fill the gap: `unique_effects.lua` (what follows from the build), `unique_estimates.lua` (what also depends on the fight) and `unique_pools.lua` (luck). `game_uniques.lua` holds uniques the release does not have yet. These and everything else in `core/engine/` except `api/plugin.lua`, `api/plugin_uniques.lua` and `api/init.lua` are copies from [POB2Web](https://github.com/RenoBuster/POB2Web): change them there and copy them over.

`plugin_uniques.lua` puts all lines of an item in at once, two to three calculations per unique. Both sides of a comparison are treated the same way. The answer has three parts, and they are never mixed:

- `damage`, `pool`, `minions`: Path of Building plus what is certain.
- `guess`: plus the estimates. Advice uses `PobGain.Careful`, whichever of the two speaks less for the new item.
- `open`: lines that are in no number. Show them, never guess.

Some lines are worse than unknown: the engine reads them and then waits for a value in its Config tab ("Enemies Chilled by your Hits increase damage taken by Chill Magnitude"). They look as if they were counted. `estimates.explain` in `unique_estimates.lua` fills in what follows from the build and has words for the rest. To find more of them, take one line away at a time on many builds and list those that never change any number.

An open line can be a drawback ("-10% to all Elemental Resistances per Power Charge"). Such an item looks better than it is: `PobGain.Drawback`, it is never suggested.

`PobUniques.cs` measures every unique the character could wear, slot by slot, after the mods and only while the gear check is switched on. Results are collected five times a second in `CollectMeasurements`, apart from reading the character: the core must never wait for the plugin. Uniques whose attribute requirements are out of reach are not even listed. `GearCheck.SuggestUniques` picks, `GearCheck.Measure` decides whether a worn unique stays (`Keep`). Who wears a unique usually has a reason: it only counts as weak if nothing speaks for it any more.

A new weapon may leave the sceptre in the other hand: slot `PobText.OtherHand`. Try that too when you compare weapons.

Protocol: one JSON object per line, `{"id":1,"method":"plugin.check","params":{...}}`. See the head of `core/engine/api/plugin.lua`.

## Recipes

**Add a setting.** Property with `[Menu("Label", "Explanation")]` in the matching class of `EquipmentCheckSettings.cs`. Renaming a property loses the player's saved value.

**Add text.** `L("English", "Deutsch")`. Another language: add it to `Shared/Texts.cs` and give `L` one more parameter. English is the fallback.

**Draw something.** Use `Shared/Style.cs` for colours and shapes. Look at a neighbour in `GearDrawing.cs`.

**Support a new window.** Find the element in the ExileCore2 API, read at most every 300 to 500 ms with a `Stopwatch`, check `IsOpen(element)`, then rate with `RateGear` and draw.

**Change the lists in the gear check.** Thresholds are in `GearCheck.Measure`, the sample items in `SampleItem`, what makes a unique worth a word in `IsWorthwhile`.

**Change the trade search.** `TradeSearch.ForSlot`. A weighted search costs 54 + 4 per mod, the site allows 200. Open a link by hand before you trust a change.

**A new league changed items.** Run the three tools above with a fresh Path of Building clone, then the tests. If the passive tree version changed, the rest follows by itself.

## Traps

- ExileCore2 rewrites `EquipmentCheck.csproj` on the user's disk if the target framework is old, `ImGui.NET` is referenced or the version of `Newtonsoft.Json`, `Serilog` or `morelinq` differs from its own. Git then sees a local change, and the next update that touches this file fails. Reference what the tool ships by `HintPath`, never as a package.
- `ImGui.Text` treats `%` as a format character. Always `TextUnformatted`, or `NoteBox.Text`.
- All plugins share one ImGui context. Window names need a prefix of their own (`NoteBox.Prefix`, `##equipmentcheck_...`).
- ImGui puts the window clicked last on top. `NoteBox.Box` uses the tooltip layer, so it is always above buttons and panels. The game's own tooltip can never be covered from below: `Style` leaves its area out (`Style.GameTooltip`), windows must not be drawn there.
- Spectre and beast gems do not say which monster they summon, and without it their damage is missing. `GearReader.Monsters` takes it from the monsters that are there. If none was seen yet, the gear check says so.
- A guide may be for another class. Never take facts about the character from it (class, ascendancy, weapon sets) without checking them against the game.
- `Begin`/`End` and `Push`/`Pop` must stay paired when an exception is thrown: `try/finally` or the `using` helpers in `Style`.
- The game is read in `Tick` and `Render` only. Background threads get finished data.
- `Shared/` exists twice. Change it here or there, then run `sync_shared.py --push` and test both.
- `pob/` contains 1,300 files. Exclude it from searches. It stays in the source folder, while `DirectoryFullName` points to the compiled plugin: `PobCore.Find` knows both.
- Players update with the PluginUpdater of ExileCore2, which does a `git pull` while the tool runs. It must always work: never rewrite the history of `main`, never write to files of the repository at runtime, and keep programs that run out of it (`PobCore.RunCopy`).
- The tool formats decimal numbers with the Windows culture. Parse with `InvariantCulture` after replacing the comma.

## When something only fails in the game

Ask the player for these, in this order:

1. The lines with `[Equipment Check]` from the newest file in `Logs/`
2. **Write diagnostics to log** in the settings
3. **Save my character for Path of Building**: writes `config/EquipmentCheck/export/character.json`, which can be fed to the core directly: see the group `core` in `tests/Program.cs`. It contains no names, but ask before you publish it.

## Commits

Small commits with a sentence that says what changes for the player. Run the tests first. Do not commit `pob/` together with code changes, so reviews stay readable.
