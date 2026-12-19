# What was learned about reading the game

Findings from December 2026, league Conquerors of Wraeclast. "Confirmed" means seen in the running game.

## Items

| Finding | Status |
|---|---|
| `Mods.UniqueName` also holds the name of **rare** items. An item is a unique only if `Mods.ItemRarity == ItemRarity.Unique` | confirmed |
| `ItemMod.Translation` throws for mods that are newer than the tool. Read every mod on its own and skip the failing one | confirmed |
| `ItemMod.Translation` uses the Windows culture: "1,2 Life Regeneration" on a German system | confirmed |
| Mod texts contain markup: `+14% to [Resistances\|Fire Resistance]`. `GearLogic.Clean` removes it | confirmed |
| Skills that come with sceptres, staves and shields are not among the mods but in `Mods.GrantedSkills`, with the gem level | confirmed |
| `Armour` and `Weapon` components hold the base values without mods and quality | confirmed |
| Runes: first the enchanted mods, otherwise the names of the items in `Sockets` | not confirmed |
| Jewels: inventory `PassiveJewels1`, the column is the index into the jewel sockets of the tree | not confirmed |

## Character

| Finding | Status |
|---|---|
| `ServerData.PassiveSkillIds` also contains quest rewards (`QuestFlagReward...`) that are not in the tree | confirmed |
| Socketed skill gems are in `ServerData.PlayerInventories`, their supports in the `Sockets` component of the gem | confirmed |
| Empty skill slots appear as `SkillGemUnusable`, the unarmed attack as `SkillGemPlayerDefault...` | confirmed |
| `Life.SpiritPerWeaponSet` can be empty. `GameStat.SpiritReserved` + `SpiritUnreserved` give the same | confirmed |
| `Player.Stats` only lists values other than 0 | confirmed |
| Which monster a Spectre or beast gem summons is not in the gem. `Actor.ActorSkills[].DeployedObjects[].Entity.Path` shows the monsters that are there, the name of the skill tells the kind | not confirmed |
| The chosen attribute of "+5 to any attribute" passives and the weapon set of a passive are not readable | confirmed |

## Windows

| Finding | Status |
|---|---|
| A player's stall opens in `PurchaseWindowHideout`. Every item has a price in `Base.PublicPrice`, beginning with `~` | confirmed |
| The item you travelled for is in `Inventory.Highlights` (cell positions). `HasShinyHighlight` and `isHighlighted` stay false | confirmed |
| The corpse window is unknown to ExileCore2. It is recognised by showing two to ten pieces of gear on single slots | not confirmed |
| Windows to take items from, such as War Provisions ("Take 1 item"), are unknown to ExileCore2 too and sit at the same place as the corpse window (`IngameUi` child 42). They are recognised by that line | confirmed |
| Opened a second time, that window is visible again but every element in it reports hidden (`IsVisibleLocal` false), so no item is found. Only the first opening is rated. Not solved on 19 December 2026 | confirmed |
| The tooltip of an item is `UIHover.Tooltip`. After an update it was not found there on 17 December 2026. `Hud.WaysToTooltip` tries several, and the log names them if all fail | not confirmed |
| Finding nothing usually means "not readable yet", not "nothing there" | confirmed |

## ExileCore2

| Finding | Status |
|---|---|
| Plugins are compiled from `Plugins/Source/<name>` to `Plugins/Temp/<name>`. `DirectoryFullName` is the **Temp** folder. Only files with `CopyToOutputDirectory` arrive there | confirmed |
| The settings file and the config folder are named after the namespace of the plugin | confirmed |
| All project files inside a plugin folder are ignored except the one at the top | confirmed |

## Trade site

| Finding | Status |
|---|---|
| A search fits into the link: `https://www.pathofexile.com/trade2/search/poe2/<league>/<gzip, then base64url without "=">` | confirmed |
| The sort order cannot be part of it, the site answers "Failed to load search state" | confirmed |
| Guests may not use weighted searches | confirmed |
| A maximum price without a currency counts as the equivalent in Exalted Orbs | confirmed |
| DPS, armour, evasion and energy shield on the site include runes and 20 % quality | confirmed |
| Filtering rings by attribute requirements finds nothing, they have none | confirmed |
