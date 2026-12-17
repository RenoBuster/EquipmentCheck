-- What the original engine leaves out of unique items, and what can be said about it honestly.
--
-- The engine reads most lines of a unique. A line counts for nothing in two cases: it does not know the
-- wording, or the line only applies in a situation that is not switched on in the Config tab. Both make
-- uniques look worse than they are. Three things are done about it here:
--
--   translate   a line the engine does not know, put into words it does know, where the meaning is clear.
--               Stacks are counted from how often one hits and how long they last; gifts by chance are
--               drawn from a list (unique_pools.lua); what protects over several hits is played through.
--   share       how much of the time a situation holds, where that follows from the build itself
--               (how often it crits, ignites, shocks)
--   released    the modifiers of a line without the situation they ask for, to see what it is worth then
--
-- Nothing is changed in the engine, and nothing here goes into Path of Building's own numbers. It is used
-- by api/uniques.lua to measure the lines of one item, and the result is always shown next to the
-- original number. What cannot be put into a number is said to be missing, not guessed.
local M = { }

-- Seconds until a dead minion is back, as in api/army.lua.
M.REVIVE_TIME = 8

-- "Recently" is the past 4 seconds (the game's own glossary; Path of Building uses the same).
local RECENTLY = 4

local function number(value) return type(value) == "number" and value == value and value or 0 end

local function mainSkill()
	local env = build.calcsTab.mainEnv
	local skill = env and env.player and env.player.mainSkill
	return skill and skill.activeEffect and skill.activeEffect.grantedEffect, skill
end

-- Does the player hit with the main skill? Minions hit for themselves, and some skills never hit. Speed and
-- hit chance have a number there all the same.
local function playerHits()
	local _, skill = mainSkill()
	local set = skill and skill.activeEffect and skill.activeEffect.statSet
	local flags = set and set.skillFlags or skill and skill.skillFlags or { }
	return flags.hit and not skill.minion and true or false
end
local NO_HITS = "Your main skill does not hit by itself: minions and Damage over Time do not trigger this."

-- How many hits land in so many seconds.
local function hitsIn(output, seconds)
	if not playerHits() then return 0 end
	return number(output.HitSpeed or output.Speed) * number(output.HitChance or 100) / 100 * seconds
end

-- Chance that something with this chance per hit has happened at least once in that time.
local function atLeastOnce(output, chance, seconds)
	local hits = hitsIn(output, seconds)
	if hits <= 0 or chance <= 0 then return 0 end
	return 1 - (1 - math.min(chance, 100) / 100) ^ hits
end

-- Situations that follow from the build. Everything else depends on the person and the fight.
local SHARES = {
	CritRecently = { share = function(output) return atLeastOnce(output, number(output.CritChance), RECENTLY) end, text = "a critical hit in the past 4 seconds, from your critical hit chance and speed" },
}
local ENEMY_SHARES = { }
for condition, stat in pairs({ Ignited = "Ignite", Shocked = "Shock", Poisoned = "Poison", Bleeding = "Bleed" }) do
	ENEMY_SHARES[condition] = {
		share = function(output) return atLeastOnce(output, number(output[stat .. "Chance"]), number(output[stat .. "Duration"])) end,
		text = "the enemy is " .. condition .. ", from your chance, speed and duration",
	}
end

-- Ailments of the first game. The engine still has options for them, but nothing in this game inflicts them.
for _, condition in ipairs({ "Scorched", "Brittle", "Sapped" }) do
	ENEMY_SHARES[condition] = { share = function() return 0 end }
end

-- Share of the time and where it comes from, or nothing if it does not follow from the build.
-- `onEnemy` tells whether the condition is asked of the enemy.
function M.share(tag, onEnemy, output)
	local entry = (onEnemy and ENEMY_SHARES or SHARES)[tag.var or ""]
	-- Without hits of one's own nothing follows: then it depends on the fight like everything else.
	if not entry or entry.text and not playerHits() then return nil end
	local share = entry.share(output)
	if tag.neg then share = 1 - share end
	return share, entry.text
end

-- ---------------------------------------------------------------- lines the engine does not know

-- Skill types are named by the engine; one it does not have is not asked for.
local function mainSkillIs(kind)
	local _, skill = mainSkill()
	return skill and skill.skillTypes and SkillType[kind] and skill.skillTypes[SkillType[kind]] or false
end

local function onEnemy(name, kind, value, flags)
	return modLib.createMod("EnemyModifier", "LIST", { mod = modLib.createMod(name, kind, value, "Unique", flags or 0) }, "Unique")
end

local function round(value) return math.floor(value + 0.5) end
local function thousands(value) return formatNumSep(tostring(round(value))) end

-- What the original counts already, because it is switched on in the Config or comes from elsewhere. The same
-- effect twice is no more than once, and stacks have a limit.
local ALREADY = "The original counts this already: it is switched on in the Config, or comes from something else."
local function enemyIs(condition)
	local env = build.calcsTab.mainEnv
	return env and env.enemyDB and env.enemyDB:Flag(nil, "Condition:" .. condition) or false
end
local function stacksOnEnemy(name)
	local env = build.calcsTab.mainEnv
	return env and env.enemyDB and number(env.enemyDB:Sum("BASE", nil, "Multiplier:" .. name)) or 0
end
local function stacksOnYou(name)
	local env = build.calcsTab.mainEnv
	return env and env.modDB and number(env.modDB:Sum("BASE", nil, "Multiplier:" .. name)) or 0
end
local function criticalWeakness()
	local input = build.configTab.input
	return input.conditionEnemyCriticalWeakness and (tonumber(input.enemyCriticalWeaknessStacks) or 10) or 0
end
-- So many more Withered, 5% increased Damage over Time taken each, 10 in all.
local function withered(stacks)
	local more = math.min(stacks, 10 - stacksOnEnemy("WitheredStack"))
	return more > 0.005 and { onEnemy("DamageTakenOverTime", "INC", 5 * more) } or nil
end

local function permanentWithered(situation)
	local more = withered(10)
	if not more then return { nothing = ALREADY } end
	return { direct = more, situation = situation, note = "Withered only raises Damage over Time." }
end

local INTIMIDATE = "Nearby Enemies are Intimidated"
local function intimidate(entry)
	if enemyIs("Intimidated") then return { nothing = ALREADY } end
	entry.lines = { INTIMIDATE }
	return entry
end
local function blind(situation)
	if enemyIs("Blinded") then return { nothing = ALREADY } end
	return { lines = { "Nearby Enemies are Blinded" }, situation = situation }
end

-- "Unlucky things are rolled twice and the worse result used" (the game's glossary). Damage of monsters
-- goes 20% up and down (`damageSpread` in the game data: 581 of the 612 monsters a Spectre gem can hold). The lower one of
-- two rolls is a third of that below the middle.
local UNLUCKY = -20 / 3
local UNLUCKY_WHY = "the damage of monsters varies by 20%, and the lower of two rolls is 6.7% less on average"

-- Hits of one size until one is dead, if a part of the missing Life comes back before each of them.
local function hitsWithRecovery(life, hit, share)
	local now = life
	for hits = 1, 1000 do
		now = now + (life - now) * share - hit
		if now <= 0 then return hits end
	end
	return 1000
end

-- What the enemy of the Config tab resists.
local function resistanceOfEnemy(...)
	local env = build.calcsTab.mainEnv
	return env and env.enemyDB and number(env.enemyDB:Sum("BASE", nil, ...)) or 0
end
local function most(name)
	local env = build.calcsTab.mainEnv
	return env and env.modDB and math.floor(number(env.modDB:Sum("BASE", nil, name)) * calcLib.mod(env.modDB, nil, name)) or 0
end
local NO_UNDEAD = { nothing = "There is no Undead minion in this build." }

-- Each entry: the wording, and what it becomes.
--   lines       read by the engine's own parser; `direct` are modifiers for which it has no words
--   share       the part of the time, 1 if there is none
--   situation   it depends on the fight instead, and counts only there
--   pool        a list to draw from, see unique_pools.lua; `unit` says what is counted
--   text        an explanation with the numbers of this build, where no number of the sheet fits
--   nothing     why it does nothing here
-- `note` says what is left out. Numbers of the game's terms: poe2db.tw, Keywords and the pages of the terms, read
-- on 17 December 2026, unless said otherwise.
M.translations = {
	{ -- Rathpith Globe. The line before it ("3% increased Spell Critical Hit Chance per 100 maximum Life") is known.
		pattern = "^Non%-Channelling Skills deal ([%d%.]+)%% increased Spell Damage per 100 maximum Life$",
		make = function(value)
			return { lines = { value .. "% increased Spell Damage per 100 maximum Life" }, tag = { type = "SkillType", skillType = SkillType.Channel, neg = true } }
		end,
	},
	{ -- Keeper of the Arc: 5 seconds this, then 5 seconds less damage over time.
		pattern = "^Take ([%d%.]+)%% less Damage from Hits$", after = "^Alternating every",
		make = function(value)
			return { lines = { value .. "% less Damage taken from Hits" }, share = 0.5, average = true, why = "half of the time, because it alternates", note = "The other half, less Damage over time, is counted by the original all the time." }
		end,
	},
	{ -- Twisted Empyrean
		pattern = "^Convert ([%d%.]+)%% of Fire Damage with Mace Skills to Cold Damage$",
		make = function(value)
			local effect = mainSkill()
			local weapons = effect and effect.weaponTypes or { }
			local mace = next(weapons) ~= nil
			for weapon in pairs(weapons) do mace = mace and weapon:find("Mace") ~= nil end
			if not mace then return { nothing = "Your main skill is not a Mace skill." } end
			return { lines = { value .. "% of Fire Damage Converted to Cold Damage" } }
		end,
	},
	{ -- Blackheart
		pattern = "^([%d%.]+)%% chance to Intimidate Enemies for ([%d%.]+) seconds on Hit$",
		make = function(chance, seconds, output)
			if not playerHits() then return { nothing = NO_HITS } end
			return intimidate { average = true, share = atLeastOnce(output, tonumber(chance), tonumber(seconds)), why = "the share of the time the enemy is Intimidated, from your speed and hit chance" }
		end,
	},
	-- Kaom's Heart, Wulfsbane
	{ pattern = "^Intimidate enemies when they Hit you$", make = function() return intimidate { situation = "after the enemy has hit you" } end },
	{ pattern = "^Intimidate Enemies on Block for [%d%.]+ seconds$", make = function() return intimidate { situation = "after you have blocked" } end },
	{ -- Veilpiercer
		pattern = "^([%d%.]+)%% increased Damage with Hits against targets in your Presence$",
		make = function(value) return { lines = { value .. "% increased Damage with Hits" }, situation = "while the enemy is in your Presence" } end,
	},
	-- Headhunter, The Flesh Poppet
	{ pattern = "^When you kill a Rare monster, you gain its Modifiers for %d+ seconds$", make = function() return { pool = "monster", unit = "Rare monsters killed in the past minute", note = "Nothing of it against a boss that stands alone." } end },
	{ pattern = "^Copy a random Modifier from each enemy in your Presence when", make = function() return { pool = "monster", each = 1, unit = "enemies with a Modifier in your Presence", note = "Lasts 30 seconds, or until you shapeshift again." } end },
	{ -- The Hammer of Faith: a new one every 10 seconds for 20 seconds, so two at a time.
		pattern = "^Every 10 seconds, gain a random non%-damaging Shrine buff for 20 seconds$",
		make = function() return { pool = "shrine", unit = "always two at a time", note = "Which Shrines it can give is not written down; we count all that deal no damage themselves." } end,
	},
	-- The Sunken Vessel, The Burrower, The Barrow Dweller
	{ pattern = "^Physical Damage of Enemies Hitting you is Unlucky$", make = function() return { direct = { modLib.createMod("PhysicalDamageTakenWhenHit", "MORE", UNLUCKY, "Unique") }, average = true, why = UNLUCKY_WHY } end },
	{ pattern = "^Lightning Damage of Enemies Hitting you is Unlucky$", make = function() return { direct = { modLib.createMod("LightningDamageTakenWhenHit", "MORE", UNLUCKY, "Unique") }, average = true, why = UNLUCKY_WHY } end },
	{ pattern = "^Damage of Enemies Hitting you is Unlucky while you are on Low Life$", make = function() return { direct = { modLib.createMod("DamageTakenWhenHit", "MORE", UNLUCKY, "Unique") }, average = true, situation = "while you are on Low Life", note = UNLUCKY_WHY } end },
	{ -- The Wicked Quill. Withered: 5% increased Damage over Time taken each, 10 at most.
		pattern = "^Spells have a ([%d%.]+)%% chance to inflict Withered for ([%d%.]+) seconds on Hit$",
		make = function(chance, seconds, output)
			if not mainSkillIs("Spell") then return { nothing = "Your main skill is not a Spell." } end
			if not playerHits() then return { nothing = NO_HITS } end
			local stacks = math.min(hitsIn(output, tonumber(seconds)) * chance / 100, 10)
			local more = withered(stacks)
			if not more then return { nothing = ALREADY } end
			return { direct = more, why = ("%.1f Withered on the enemy, from your speed and hit chance"):format(stacks), note = "It only raises Damage over Time." }
		end,
	},
	{ -- Blackflame
		pattern = "^Withered you inflict also increases Fire Hit Damage Taken$",
		make = function() return { direct = { onEnemy("FireDamageTaken", "INC", 50, ModFlag.Hit) }, situation = "with 10 Withered on the enemy", note = "Counted with 5% for each, as for Damage over Time; the item does not say how much." } end,
	},
	{ -- Effigy of Cruelty. Critical Weakness: +1% to Critical Hit Chance each, 10 at most, 8 seconds.
		pattern = "^Critical Hits with Spells apply ([%d%.]+) Stack of Critical Weakness$",
		make = function(count, output)
			if not mainSkillIs("Spell") then return { nothing = "Your main skill is not a Spell." } end
			if not playerHits() then return { nothing = NO_HITS } end
			local stacks = math.min(hitsIn(output, 8) * number(output.CritChance) / 100 * count, 10 - criticalWeakness())
			if stacks <= 0 then return { nothing = ALREADY } end
			return { direct = { onEnemy("SelfCritChance", "BASE", stacks) }, why = ("%.1f Critical Weakness on the enemy, from your speed and critical hit chance"):format(stacks) }
		end,
	},
	-- Cospri's Will, and the other line of Blackflame: sooner or later there are 10, 5% increased Damage over Time taken each.
	{ pattern = "^Withered you inflict has infinite Duration$", make = function() return permanentWithered("once 10 Withered are on the enemy, and then they stay") end },
	{ pattern = "^Withered does not expire on Enemies Ignited by you$", make = function() return permanentWithered("once 10 Withered are on an Ignited enemy, and then they stay") end },
	{ -- Wake of Destruction
		pattern = "^Drop Shocked Ground while moving, lasting [%d%.]+ seconds$",
		make = function()
			-- What a Shock does at least, from the engine's own table.
			local shock = data.nonDamagingAilment and data.nonDamagingAilment.Shock
			if not shock or not shock.default then return nil end
			if enemyIs("Shocked") then return { nothing = ALREADY } end -- only the strongest Shock counts
			return { direct = { onEnemy("DamageTaken", "INC", shock.default) }, situation = "while the enemy stands on it", note = ("Counted with %d%% increased Damage taken."):format(shock.default) }
		end,
	},
	{ -- Blistering Bond
		pattern = "^You take Fire Damage instead of Physical Damage from Bleeding$",
		make = function(output) return { text = ("Your %d%% Fire Resistance then works against Bleeding."):format(number(output.FireResist)) } end,
	},
	{ -- Scold's Bridle
		pattern = "^Take ([%d%.]+)%% of Mana Costs you pay for Skills as Physical Damage$",
		make = function(value, output)
			local cost, speed = number(output.ManaCost) * value / 100, number(output.HitSpeed or output.Speed)
			if cost <= 0 then return nil end
			return { text = ("That is %d Physical Damage each time you use your main skill, %d per second, before your own protection."):format(round(cost), round(cost * speed)) }
		end,
	},
	{ -- Birth of Fury
		pattern = "^Drop Ignited Ground while moving, .* equal to ([%d%.]+)%% of your maximum Life$",
		make = function(value, output) return { text = ("The ground Ignites as a Fire hit of %s would. That is meant for weak monsters behind you, not for bosses."):format(thousands(number(output.Life) * value / 100)) } end,
	},
	{ -- Silverthorne
		pattern = "^Parrying applies 10 Stacks of Critical Weakness$",
		make = function()
			local more = 10 - criticalWeakness()
			if more <= 0 then return { nothing = ALREADY } end
			return { direct = { onEnemy("SelfCritChance", "BASE", more) }, situation = "for 8 seconds after a Parry" }
		end,
	},
	{ -- Amor Mandragora. Druidic Prowess: 10% increased Skill Speed each, 3 at most, 10 seconds.
		pattern = "^Gain 1 Druidic Prowess for every 20 total Rage spent$",
		make = function() return { lines = { "30% increased Skill Speed" }, situation = "with 3 Druidic Prowess, that is while you spend 60 Rage every 10 seconds", note = "Hits with Spell Damage then also give Rage." } end,
	},
	{ -- Duality. Finality: 100% increased Critical Hit Chance with Final Strikes.
		pattern = "^Gain Finality for [%d%.]+ seconds per Combo expended when using Skills$",
		make = function() return { lines = { "100% increased Critical Hit Chance" }, situation = "for Final Strikes while you have Finality" } end,
	},
	{ -- Veilpiercer. Dark Whisper: 4% increased Curse Magnitude each, 10 at most.
		pattern = "^Gain 1 Dark Whisper every second there is a Cursed Enemy in your Presence$",
		make = function() return { lines = { "40% increased Curse Magnitudes" }, situation = "after 10 seconds next to a Cursed enemy", note = "When they run out, you lose 3% of Life, Mana and Energy Shield for each of them." } end,
	},
	{ -- The Unleashed. Unbound Potential: 20% increased Damage, 10% increased Armour and Energy Shield each, 10 at most.
		pattern = "^Lose all Runic Bindings when you Shapeshift to gain that much Unbound Potential$",
		make = function() return { lines = { "200% increased Damage", "100% increased Armour", "100% increased Energy Shield" }, situation = "right after shapeshifting with 10 Unbound Potential", note = "One of them is lost every 5 seconds." } end,
	},
	{ -- The Black Insignia. What 10 Tailwind do is known to the engine: 2% Speed, 10% Evasion Rating, 1% Movement Speed each.
		pattern = "^Gain Tailwind on Critical Hit, no more than once per second$",
		make = function()
			if not playerHits() then return { nothing = NO_HITS } end
			local more = 10 - stacksOnYou("Tailwind")
			if more <= 0 then return { nothing = ALREADY } end
			return { direct = { modLib.createMod("Multiplier:Tailwind", "BASE", more, "Unique") }, situation = "with 10 Tailwind, after 10 seconds without being hit" }
		end,
	},
	{ -- Dustbloom. Fragile Regrowth: all are lost when hit, each recovers 10% of maximum Life and Mana.
		pattern = "^Gain 1 Fragile Regrowth each second$",
		make = function() return { lines = { "Regenerate 10% of maximum Life per second", "Regenerate 10% of maximum Mana per second" }, situation = "while you are hit at least every 10 seconds", note = "One each second, and each gives back 10%, however often you are hit." } end,
	},
	{ -- Eyes of the Runefather. Runefather's Boast: +1 Armour, Evasion Rating and Stun Threshold each, 10,000 at most.
		pattern = "^Gain 1 Runefather's Boast per Power of targets",
		make = function() return { lines = { "+1000 to Armour", "+1000 to Evasion Rating", "+1000 to Stun Threshold" }, situation = "with 1,000 Runefather's Boast", note = "There can be 10,000. They are lost when you die or change the area." } end,
	},
	{ -- Redemption. Explosive Fervour, 10 seconds.
		pattern = "^Remove all Explosive Rhythm on reaching 10 to gain Explosive Fervour",
		make = function()
			if not mainSkillIs("Grenade") then return { nothing = "Your main skill is not a Grenade Skill." } end
			return { lines = { "Skills fire an additional Projectile", "15% increased Attack Speed" }, situation = "during Explosive Fervour", note = "Counted with one kind of Grenade; each further one gives another 15%. Grenades also have no cooldown then." }
		end,
	},
	{ -- Brutus' Lead Sprinkler. Sundered Armour: Hits deal 25% increased Physical Damage.
		pattern = "^[%d%.]+%% chance to Sunder Fully Broken Armour on hit$",
		make = function() return { direct = { onEnemy("PhysicalDamageTaken", "INC", 25, ModFlag.Hit) }, situation = "once the enemy's Armour is Sundered" } end,
	},
	-- Blessed Bonds. Exposure lasts 4 seconds. The engine counts it as -20% to the Resistance (poe2db.tw: 30%), less on bosses.
	{ pattern = "^Inflict Cold Exposure on Igniting an Enemy$", make = function(output) return not playerHits() and { nothing = NO_HITS } or { direct = { onEnemy("ColdExposure", "BASE", 20) }, share = atLeastOnce(output, number(output.IgniteChance), 4), why = "how often you Ignite" } end },
	{ pattern = "^Inflict Fire Exposure on Shocking an Enemy$", make = function(output) return not playerHits() and { nothing = NO_HITS } or { direct = { onEnemy("FireExposure", "BASE", 20) }, share = atLeastOnce(output, number(output.ShockChance), 4), why = "how often you Shock" } end },
	{ pattern = "^Inflict Lightning Exposure on Critical Hit$", make = function(output) return not playerHits() and { nothing = NO_HITS } or { direct = { onEnemy("LightningExposure", "BASE", 20) }, share = atLeastOnce(output, number(output.CritChance), 4), why = "how often you crit" } end },
	{ -- Brutus' Lead Sprinkler
		pattern = "^Hits with this Weapon have ([%d%.]+)%% chance to Trigger Molten Shower per 25 Strength$",
		make = function(chance, output)
			if not playerHits() then return { nothing = NO_HITS } end
			local perSecond = hitsIn(output, 1) * math.min(chance / 100 * math.floor(number(output.Str) / 25), 1)
			return { text = ("That is %.1f Molten Shower per second with your Strength and speed. What one of them deals is in the Skills tab once you wear the item."):format(perSecond) }
		end,
	},
	-- The Pandemonius, Murkshaft
	{ pattern = "^Blind Chilled enemies on Hit$", make = function() return blind("while the enemy is Chilled") end },
	{ pattern = "^Blind Targets when you Poison them$", make = function() return blind("while the enemy is Poisoned") end },
	{ -- Defiance of Destiny
		pattern = "^Recover ([%d%.]+)%% of Missing Life before being Hit by an Enemy$",
		make = function(value, output)
			local share, life = value / 100, number(output.Life)
			if life <= 0 then return nil end
			local function survived(part, back) return hitsWithRecovery(life, life * part, back) - 1 end
			local text = ("Hits that take less than %s from your Life never kill you, however many come. Hits of half your Life: you survive %d instead of %d. Of a third: %d instead of %d."):format(
				thousands(life * share), survived(0.5, share), survived(0.5, 0), survived(0.34, share), survived(0.34, 0))
			return { text = text }
		end,
	},
	{ -- Decree of Loyalty
		pattern = "^Damage over Time cannot bypass your Energy Shield$",
		make = function(output)
			local shield = number(output.EnergyShield)
			if shield < 1 then return { nothing = "You have no Energy Shield." } end
			return { text = ("Chaos Damage over Time and Bleeding first have to go through %s Energy Shield before they reach your %s Life."):format(thousands(shield), thousands(number(output.Life))) }
		end,
	},
	{ -- Redflare Conduit: from none to one below the maximum, then all are gone. Each number is there equally long.
		pattern = "^([%d%.]+)%% chance to gain a Power Charge on Hit$",
		make = function(chance, output)
			if not playerHits() then return { nothing = NO_HITS } end
			local most, perSecond = number(output.PowerChargesMax), hitsIn(output, 1) * chance / 100
			if most < 1 or perSecond <= 0 then return nil end
			return { text = ("You gain %.1f Power Charges per second. Because you lose all at the maximum of %d, you have %.1f on average."):format(perSecond, most, (most - 1) / 2) }
		end,
	},
	{ -- Voll's Protector
		pattern = "^([%d%.]+)%% chance to gain a Power Charge on Critical Hit$",
		make = function(chance, output)
			if not playerHits() then return { nothing = NO_HITS } end
			local perSecond = hitsIn(output, 1) * number(output.CritChance) / 100 * chance / 100
			return { text = ("That is %.2f Power Charges per second with your speed and critical hit chance, and you can hold %d."):format(perSecond, number(output.PowerChargesMax)) }
		end,
	},
	-- Bonemeld
	{
		pattern = "^%+([%d%.]+)%% Chance to Block per Undead Minion$",
		make = function(value, _, count)
			if count < 1 then return NO_UNDEAD end
			return { lines = { ("+%g%% to Block chance"):format(value * count) }, why = count .. " Undead minions in this build", note = "Less while some of them are dead." }
		end,
	},
	{
		pattern = "^%+([%d%.]+) to Armour per Undead Minion$",
		make = function(value, _, count)
			if count < 1 then return NO_UNDEAD end
			return { lines = { ("+%d to Armour"):format(value * count) }, why = count .. " Undead minions in this build", note = "Less while some of them are dead." }
		end,
	},
	{ pattern = "^Minions Revive ([%d%.]+)%% slower$", make = function(value) return { text = ("A drawback: minions that died are back after %.1f seconds instead of %g. It costs nothing as long as they live."):format(M.REVIVE_TIME * (1 + value / 100), M.REVIVE_TIME) } end },
	{ -- Umbilicus Immortalis
		pattern = "^Undead Minions cannot be killed$",
		make = function(_, count)
			if count < 1 then return NO_UNDEAD end
			return { text = ("Your %d Undead minions stay, however hard they are hit. But with little Life left they deal hardly any damage, see the next line."):format(count) }
		end,
	},
	{ pattern = "^Undead Minions deal 5%% less damage per 5%% of maximum Life they have missing$", make = function(_, count) return count < 1 and NO_UNDEAD or { text = "Nothing is lost while their Life is full. At half their Life they deal half the damage." } end },
	{ -- Death's Hand. Unholy Might: 30% of Damage as Extra Chaos Damage.
		pattern = "^Gain Unholy Might for ([%d%.]+) seconds when your Minions Revive$",
		make = function(seconds) return { lines = { "Gain 30% of Damage as Extra Chaos Damage" }, situation = "for " .. seconds .. " seconds after a minion has revived" } end,
	},
	{
		pattern = "^Your Minions Gain Unholy Might for ([%d%.]+) seconds when they Revive$",
		make = function(seconds) return { lines = { "Minions gain 30% of Damage as Extra Chaos Damage" }, situation = "for " .. seconds .. " seconds after they have revived" } end,
	},
	{ -- Grasp of Undeath. The line above says whose Life pays for it.
		pattern = "^Minion to deal ([%d%.]+)%% more Damage$",
		make = function(value)
			if not mainSkillIs("Spell") then return { nothing = "Your main skill is not a Spell." } end
			return { lines = { value .. "% more Spell Damage" }, situation = "as long as a minion near you can pay with its Life", note = "Each cast takes as much from it as your own maximum Life." }
		end,
	},
	{ -- Stone of Lazhwar
		pattern = "^%+([%d%.]+)%% to Block chance per 10%% of maximum Mana you have$",
		make = function(value, output)
			local steps = number(output.Mana) > 0 and math.floor(number(output.ManaUnreserved) / output.Mana * 10 + 0.001) or 0
			if steps < 1 then return { nothing = "Less than 10% of your Mana is unreserved." } end
			return { lines = { ("+%g%% to Block chance"):format(value * steps) }, situation = "while the Mana you do not reserve is full", note = "Every Block takes 10% of it, and casting does too." }
		end,
	},
	-- The Sands of Time
	{ pattern = "^([%d%.]+)%% increased Spell Damage per 10 Unreserved Spirit$", make = function(value, output)
		local steps = math.floor(number(output.SpiritUnreserved) / 10)
		return steps < 1 and { nothing = "You have less than 10 Spirit to spare." } or { lines = { value * steps .. "% increased Spell Damage" }, why = steps * 10 .. " unreserved Spirit in this build" }
	end },
	{ pattern = "^([%d%.]+)%% increased Mana Regeneration Rate per 10 Reserved Spirit$", make = function(value, output)
		local steps = math.floor((number(output.Spirit) - number(output.SpiritUnreserved)) / 10)
		return steps < 1 and { nothing = "You reserve less than 10 Spirit." } or { lines = { value * steps .. "% increased Mana Regeneration Rate" }, why = steps * 10 .. " reserved Spirit in this build" }
	end },
	-- Coward's Legacy, Redbeak
	{ pattern = "^You count as on Low Life$", make = function() return { direct = { modLib.createMod("Condition:LowLife", "FLAG", true, "Unique") }, why = "always" } end },
	{ pattern = "^You count as on Low Life if you reached Low Life in the past 20 seconds$", make = function() return { direct = { modLib.createMod("Condition:LowLife", "FLAG", true, "Unique") }, situation = "for 20 seconds after you have been on Low Life" } end },
	-- Agnar, Windripper
	{ pattern = "^Hits with this Weapon Penetrate ([%d%.]+)%% (%a+) Resistance against Frozen Enemies$", make = function(value, element)
		return not playerHits() and { nothing = NO_HITS } or { lines = { ("Damage Penetrates %s%% %s Resistance"):format(value, element) }, situation = "while the enemy is Frozen" }
	end },
	{ pattern = "^Hits with this weapon Penetrate infinite (%a+) Resistance of (%a+) monsters$", make = function(element, ailment)
		return not playerHits() and { nothing = NO_HITS } or { lines = { ("Damage Penetrates 200%% %s Resistance"):format(element) }, situation = "while the enemy is " .. ailment }
	end },
	{ -- The Pandemonius
		pattern = "^Hits treat Frozen Enemy Monster Elemental Resistance values as inverted$",
		make = function()
			if not playerHits() then return { nothing = NO_HITS } end
			local mods, shown = { }, { }
			for _, element in ipairs({ "Fire", "Cold", "Lightning" }) do
				local now = resistanceOfEnemy(element .. "Resist", "ElementalResist")
				if now > 0 then mods[#mods + 1], shown[#shown + 1] = onEnemy(element .. "Resist", "BASE", -2 * now, ModFlag.Hit), ("%s %d%% to %d%%"):format(element, now, -now) end
			end
			if #mods == 0 then return { nothing = "The enemy in your Config tab has no Elemental Resistance to turn around." } end
			return { direct = mods, situation = "while the enemy is Frozen", note = "From " .. table.concat(shown, ", ") .. "." }
		end,
	},
	{ -- Original Sin
		pattern = "^Chaos Resistance of Enemies in your Presence is 0$",
		make = function()
			local now = resistanceOfEnemy("ChaosResist")
			if now == 0 then return { nothing = "The enemy in your Config tab has no Chaos Resistance." } end
			return { direct = { onEnemy("ChaosResist", "BASE", -now) }, why = ("the enemy has %d%% in your Config tab"):format(now) }
		end,
	},
	{ -- Xoph's Blood
		pattern = "^([%d%.]+)%% of Non%-Fire Damage is taken as Fire damage$",
		make = function(value, output)
			local mods = { }
			for _, kind in ipairs({ "Physical", "Cold", "Lightning", "Chaos" }) do mods[#mods + 1] = modLib.createMod(kind .. "DamageTakenAsFire", "BASE", tonumber(value), "Unique") end
			return { direct = mods, why = ("with your %d%% Fire Resistance"):format(number(output.FireResist)) }
		end,
	},
	{ pattern = "^You have no Lightning Resistance$", make = function() return { direct = { modLib.createMod("LightningResist", "OVERRIDE", 0, "Unique") }, why = "always" } end }, -- The Leviathan
	{ -- Abyssus
		pattern = "^Every Rage also grants ([%d%.]+) to ([%d%.]+) Added Physical Damage to Melee Attacks$",
		make = function(low, high)
			if not mainSkillIs("Melee") then return { nothing = "Your main skill is not a Melee Attack." } end
			local rage = most("MaximumRage")
			if rage < 1 then return nil end
			return { lines = { ("Adds %d to %d Physical Damage to Attacks"):format(low * rage, high * rage) }, situation = ("at your maximum of %d Rage"):format(rage) }
		end,
	},
	{ -- The Knight-errant. Valour: 1% more Armour and Evasion Rating each, 40 at most.
		pattern = "^Gain 1 Valour for every metre travelled$",
		make = function() return { lines = { "40% more Armour", "40% more Evasion Rating" }, situation = "with 40 Valour, that is after 40 metres", note = "All of it is lost after 20 seconds without gaining any." } end,
	},
	{ pattern = "^%+([%d%.]+) to Stun and Ailment Threshold$", make = function(value) return { lines = { "+" .. value .. " to Stun Threshold", "+" .. value .. " to Ailment Threshold" }, why = "always" } end },
	{ -- Daresso's Defiance. Daresso's Dance: 2% increased Skill Speed and 10% of Evasion Rating as Deflection Rating each, 10 at most.
		pattern = "^Gain 1 Daresso's Dance whenever you Consume a Frenzy Charge$",
		make = function() return { lines = { "20% increased Skill Speed", "Gain Deflection Rating equal to 100% of Evasion Rating" }, situation = "with 10 Daresso's Dance", note = "Every hit you take costs one." } end,
	},
	{ -- Oro's Sacrifice. Three at most.
		pattern = "^Gain ([%d%.]+)%% of Damage as Extra Fire Damage per Sacrificial Flame$",
		make = function(value) return { lines = { ("Gain %g%% of Damage as Extra Fire Damage"):format(value * 3) }, situation = "with 3 Sacrificial Flame", note = "They are gone after 12 seconds without a new one." } end,
	},
	{ -- The Celestial Brace. Fortified: +50% to Block chance and to its maximum.
		pattern = "^Gain Fortified when you Block a Hit while your Shield is Raised$",
		make = function() return { direct = { modLib.createMod("BlockChanceMax", "BASE", 50, "Unique"), modLib.createMod("BlockChance", "BASE", 50, "Unique") }, situation = "while you are Fortified", note = "It ends when you are Heavy Stunned, or 4 seconds after a hit." } end,
	},
	{ -- Midnight Braid
		pattern = "^Gain Arcane Surge when you use a Mana Flask$",
		make = function() return { direct = { modLib.createMod("Condition:ArcaneSurge", "FLAG", true, "Unique") }, situation = "for a few seconds after using a Mana Flask" } end,
	},
	{ -- Doedre's Tenure
		pattern = "^Spells have %+([%d%.]+) seconds to Total Cast Time$",
		make = function(value)
			if not mainSkillIs("Spell") then return { nothing = "Your main skill is not a Spell." } end
			return { direct = { modLib.createMod("TotalCastTime", "BASE", tonumber(value), "Unique", ModFlag.Cast) }, why = "with the cast time of your main skill" }
		end,
	},
	{ -- Benevolence. The keystone: all Attack Damage becomes Chaos Damage.
		pattern = "^Chaos Incarnate$",
		make = function()
			if not mainSkillIs("Attack") then return { nothing = "Your main skill is not an Attack." } end
			local mods = { }
			for _, kind in ipairs({ "Physical", "Lightning", "Cold", "Fire" }) do mods[#mods + 1] = modLib.createMod(kind .. "DamageConvertToChaos", "BASE", 100, "Unique", ModFlag.Attack) end
			return { direct = mods, why = "all Attack Damage Converted to Chaos", note = "It also Ignites then, with Chaos Damage." }
		end,
	},
	{ -- Myris Uxor. Executioner, the passive.
		pattern = "^You have Executioner$",
		make = function() return not playerHits() and { nothing = NO_HITS } or { lines = { "40% increased Damage with Hits" }, situation = "against enemies on Low Life", note = "It also grants some Life and the skill Guillotine." } end,
	},
	{ -- The Sentry. The sentence goes on in the next line: "... up to a maximum of 200%".
		pattern = "^Ignites you inflict deal Damage ([%d%.]+)%% faster per Ignite you$",
		make = function(value, output)
			if not playerHits() then return { nothing = NO_HITS } end
			local faster = math.min(hitsIn(output, RECENTLY) * math.min(number(output.IgniteChance), 100) / 100 * value, 200)
			if faster < 1 then return { nothing = "You do not Ignite." } end
			return { lines = { ("Ignites you inflict deal Damage %d%% faster"):format(faster) }, average = true, why = "how often you Ignite in 4 seconds" }
		end,
	},
	{ pattern = "^Ignites you inflict on Blinded targets deal Damage ([%d%.]+)%% faster$", make = function(value) return { lines = { ("Ignites you inflict deal Damage %s%% faster"):format(value) }, situation = "while the enemy is Blinded" } end },
	{ -- Elevore
		pattern = "^%+([%d%.]+) to maximum Life per Charm$",
		make = function(value)
			local charms = 0
			for name, slot in pairs(build.itemsTab.slots) do if name:match("^Charm %d") and slot.selItemId ~= 0 then charms = charms + 1 end end
			return charms < 1 and { nothing = "You wear no Charm." } or { lines = { ("+%d to maximum Life"):format(value * charms) }, why = charms == 1 and "one Charm in this build" or charms .. " Charms in this build" }
		end,
	},
	{ -- Igniferis. The line above it takes away the regeneration itself.
		pattern = "^Every 4 seconds, Recover ([%d%.]+) Life for every ([%d%.]+) Life Recovery per second from Regeneration$",
		make = function(life, per, output)
			local regeneration = number(output.LifeRegen)
			if regeneration <= 0 then return nil end
			local back = regeneration / per * life
			return { text = ("With your regeneration that is %s Life every 4 seconds, %s per second."):format(thousands(back), thousands(back / 4)) }
		end,
	},
	{ -- Death's Harp
		pattern = "^Bow Attacks have %+([%d%.]+)%% Surpassing chance to fire an additional Projectile$",
		make = function(value) return { text = ("That is %.1f more arrows per attack on average. More targets are hit, one target is not hit more often."):format(value / 100) } end,
	},
	{ -- Keeper of the Arc
		-- 40% less Damage from Hits that falls to 10% over 10 seconds and rises again, and the other way round for Damage over Time.
		pattern = "^Runic Influx$",
		make = function() return { direct = { modLib.createMod("DamageTakenWhenHit", "MORE", -25, "Unique"), modLib.createMod("DamageTakenOverTime", "MORE", -25, "Unique") }, average = true, why = "25% less of both on average: it goes back and forth between 10% and 40%" } end,
	},
	-- Aerisvane's Wings
	{ pattern = "^Decimating Strike$", make = function() return { text = "Your first hit on an enemy on full Life also takes 5 to 30% of its Life, 17.5% on average. The stronger the enemy, the more that is worth." } end },
	{ -- The Dark Defiler
		pattern = "^Gain ([%d%.]+)%% of Damage as Chaos Damage per Undead Minion$",
		make = function(value, _, count)
			if count < 1 then return NO_UNDEAD end
			return { lines = { ("Gain %g%% of Damage as Extra Chaos Damage"):format(value * count) }, why = count .. " Undead minions in this build" }
		end,
	},
}

-- Lines that take turns, half of the time each. The original counts all of them all of the time. They stand below
-- "Alternating every 5 seconds:".
function M.takesTurns(line, above)
	return above and (line:match("^%d+%% increased Armour$") or line:match("^%d+%% increased Evasion Rating$") or line:match("^Take [%d%.]+%% less Damage")) and true or false
end

-- Words for a few lines that no number fits, so that nobody has to wonder.
M.remarks = {
	{ "^Trigger ", "Casts the skill of this item for you. What it deals is in the Skills tab once you wear it." },
	{ "^have inflicted Recently, up to a maximum", "Belongs to the line above it.", true },
	{ "^Spells you cast remove", "Belongs to the line below it.", true },
	{ "^life as Physical Damage to enemies within", "Belongs to the line above it.", true },
	{ "^be a Power Charge Remnant", "Belongs to the line above it.", true },
	{ "^second if you have used a Life Flask", "Belongs to the line above it.", true },
	{ "^apply to Ignite Magnitude", "Belongs to the line above it.", true },
	{ "^Hit equal to %([%d%-]+%)%% of Damage dealt", "Belongs to the line above it.", true },
	{ "^200%% of that amount as Guard", "Belongs to the line above it.", true },
	{ "^Extra gore", "Only for the eye.", true },
	{ "^Extra blood", "Only for the eye.", true },
	{ "^Feral$", "Your Shapeshifting Skills work with any Martial Melee Weapon, but you cannot Dual Wield." },
	{ "^Packleader$", "Companions come as a pack: they attack when you command them or fight in melee yourself, and gain 6% more Damage for each of your Melee Attacks in the past 8 seconds, up to 30%." },
	{ "^Bejewelled$", "It has a Jewel Socket instead of sockets for Runes." },
	{ "Sand%-Ingrained", "Lets a skill act once as if you were in Sand Stance." },
	{ "Blood%-Soaked", "Lets a skill act as if you were in Blood Stance." },
	{ "Magic Barrier", "Each Magic Barrier Deflects a hit. Five at most." },
	{ "Redblade Ferocity", "Your Shield Skills always Critically Hit while it lasts." },
	{ "Reckoning", "Your next Strike deals Splash Damage, with 20% more area for each." },
	{ "Death's Chords", "Each attack in a row has another bonus: Bleeding, Impale, a sure critical hit, Leech, Pierce, Reaper's Touch, and the seventh has all of them." },
	{ "Divine Strikes", "Strikes gain 15% of Damage as Extra Lightning Damage and deal Splash Damage." },
	{ "Petrified Blood", "Petrified Blood lasts 10 seconds. It adds Armour equal to your unreserved Life and prevents 20% of the Life Loss from hits, of which 150% is lost over 4 seconds." },
	{ "Splash Damage", "Only against groups." },
	{ "Chain", "More targets, not more damage to one of them." },
	{ "Pierce", "More targets, not more damage to one of them." },
	{ "reduced Critical Spell Damage Bonus per Critical Hit", "A drawback that grows the more often you crit. The lucky critical hits that make up for it are not calculated either." },
	{ "^Alternating every", "Belongs to the lines below it.", true },
	{ "^Lose all ", "Belongs to the line above it.", true },
	{ "^Maximum %d+ ", "Belongs to the line next to it.", true },
	{ "^you Shapeshift to an Animal form", "Belongs to the line above it.", true },
	{ "^Modifiers gained this way", "Belongs to the line above it.", true },
	{ "^stay within ", "Belongs to the line above it.", true },
	{ "^Gain 1 Explosive Rhythm", "Belongs to the line below it.", true },
	{ "^Shocks you when you reach maximum", "Belongs to the lines above it. Being Shocked, you take more damage.", true },
	{ "^also Leech the same", "Belongs to the line above it.", true },
	{ "^gain %([%d%-]+%) Cold Surges", "Belongs to the line above it.", true },
	{ "^for 4 seconds, every", "Belongs to the line above it.", true },
	{ "^as being boosted", "Belongs to the line above it.", true },
	{ "^%([%d%-]+%)%% chance to count as being boosted", "Belongs to the first of these lines.", true },
	{ "^Gain 1 Runic Binding", "Belongs to the line below it.", true },
	{ "^Rolls only the minimum or maximum Damage value", "The average damage stays the same." },
	{ "you gain its Modifiers for", "Very strong against groups with rare monsters, nothing against a lone boss." },
	{ "to Allies in your Presence", "Helps your allies, not you." },
	{ "Allies in your Presence", "Helps your allies and minions." },
	{ "Rarity of Items", "Loot, not power." },
	{ "Quantity of Gold", "Loot, not power." },
	{ "Experience gain", "Levels, not power." },
	{ "^Gain %([%d%-]+%) Guard", "Guard takes damage before your Energy Shield and Life do. It is gone after that time.", true },
	{ "killed by anyone count as being killed by you", "Helps effects that ask for a kill of yours, also when your minions or allies do it." },
	{ "^Ignites you inflict spread", "Only against groups: the Ignite goes on to others that stay close." },
	{ "Overkill damage", "Only against groups: what was too much for one hits those next to it." },
	{ "Fear Incarnate", "Each one raises the Life below which you cull by 10%, up to 20 of them for 10 seconds." },
	{ "Critical Hit Chance cannot be Rerolled", "Effects that make critical hits Lucky or roll them again do nothing for you." },
	{ "Abyssal Wasting", "Abyssal Wasting halves the enemy's Life Regeneration for 6 seconds." },
	{ "Fragment of Divinity", "Certain skills use it up for an additional effect. It lasts 10 seconds." },
	{ "Final Strikes can be performed twice", "One more Final Strike for the same Combo. It counts as much as your Final Strikes do." },
	{ "Spectral Fire", "The enemy takes no Ignite damage. All of it comes at once when the effect ends or the enemy dies." },
	{ "Bodach haunts", "What he does to your enemies is not written down anywhere we know of." },
	{ "Gruelling Madness", "Gruelling Madness slows the enemy by 15%, and more with each further one." },
	{ "Overencumbrance", "Slows you by 10% for 4 seconds, and it stacks." },
	{ "Blood Loss", "Blood Loss does nothing by itself. Other effects use it." },
	{ "Maim", "Maimed enemies are 30% slower and have 15% reduced Evasion Rating." },
	{ "Shrine$", "The Shrine's own damage is not known." },
	{ "Impale", "An Impale waits until a hit of another skill takes it out, so it depends on your second skill." },
	{ "Boosted by", "Only for Wind Skills that use ground surfaces." },
	{ "boosted by", "Only for Wind Skills that use ground surfaces." },
}

-- Puts the words of an entry into modifiers.
function M.resolve(made)
	if not made then return nil end
	if made.lines then
		made.mods = { }
		for _, text in ipairs(made.lines) do
			local mods, extra = modLib.parseMod(text)
			if not mods or extra then return nil end -- an engine that no longer knows these words
			for _, mod in ipairs(mods) do
				mod = copyTable(mod)
				if made.tag then table.insert(mod, copyTable(made.tag)) end
				table.insert(made.mods, mod)
			end
		end
	end
	made.mods = made.mods or made.direct
	for _, mod in ipairs(made.mods or { }) do M.global(mod) end
	return made
end

-- What a line becomes. `before` is the line above it, `undead` counts the Undead minions of the build.
function M.translate(line, before, output, undead)
	for _, entry in ipairs(M.translations) do
		local found = { line:match(entry.pattern) }
		if found[1] and (not entry.after or (before or ""):match(entry.after)) then
			-- Patterns without a capture give the whole line.
			if not entry.pattern:find("(", 1, true) then found = { } end
			local a, b = found[1], found[2]
			local made
			if b then made = entry.make(a, b, output, undead) elseif a then made = entry.make(a, output, undead) else made = entry.make(output, undead) end
			return M.resolve(made)
		end
	end
end

-- Words for a line, and whether it is only a part of another one.
function M.remark(line)
	for _, entry in ipairs(M.remarks) do if line:find(entry[1]) then return entry[2], entry[3] or false end end
end

-- ---------------------------------------------------------------- modifiers

-- Modifiers with only a part of their value. A switch cannot be on for a part of the time: for Intimidated
-- its effect is put in directly, any other is on if it is on more than half of the time.
-- The second result says that such a switch was left out.
function M.scaled(mods, share)
	if share >= 1 then return mods, false end
	local out, left = { }, false
	for _, mod in ipairs(mods) do
		local copy = copyTable(mod)
		local inner = type(copy.value) == "table" and copy.value.mod
		if inner and inner.name == "Condition:Intimidated" then
			-- "10% increased damage taken and 10% reduced damage dealt", as in the engine's CalcSetup.
			local dealt = copyTable(copy)
			copy.value.mod = modLib.createMod("DamageTaken", "INC", 10 * share, copy.source)
			dealt.value.mod = modLib.createMod("Damage", "INC", -10 * share, copy.source)
			out[#out + 1] = copy
			out[#out + 1] = dealt
		elseif inner and type(inner.value) == "number" then
			inner.value = inner.value * share
			out[#out + 1] = copy
		elseif type(copy.value) == "number" then
			copy.value = copy.value * share
			out[#out + 1] = copy
		elseif share > 0.5 then
			out[#out + 1] = copy
		elseif share > 0 then
			left = true
		end
	end
	return out, left
end

-- Visits every condition of a modifier, also those of the modifier it puts on the enemy.
-- The engine's parser sometimes leaves a hole in that list.
local function walk(mod, visit, onEnemy)
	for index = table.maxn(mod), 1, -1 do
		local tag = mod[index]
		if tag then visit(mod, index, onEnemy or tag.actor == "enemy") end
	end
	if type(mod.value) == "table" and type(mod.value.mod) == "table" then walk(mod.value.mod, visit, onEnemy or mod.name == "EnemyModifier") end
end

-- The situations one modifier asks for, as { tag, onEnemy }. `isSituation(tag, onEnemy)` decides what is one.
function M.situations(mod, isSituation)
	local out = { }
	walk(mod, function(owner, index, onEnemy)
		if isSituation(owner[index], onEnemy) then out[#out + 1] = { tag = owner[index], onEnemy = onEnemy } end
	end)
	return out
end

-- A modifier without any condition on a weapon or a piece of armour counts for that piece only: "100%
-- increased Evasion Rating" then raises the Evasion of the gloves, not of the character. What comes from
-- here is always meant for the character, so it carries the engine's own mark for that.
function M.global(mod)
	if table.maxn(mod) == 0 then mod[1] = { type = "Global" } end
	return mod
end

-- The same modifier without asking for a situation.
function M.released(mod, isSituation)
	local copy, asked = copyTable(mod), false
	walk(copy, function(owner, index, onEnemy)
		if isSituation(owner[index], onEnemy) then
			table.remove(owner, index)
			asked = true
		end
	end)
	return asked and M.global(copy) or copy
end

-- For unique_estimates.lua.
M.tools = {
	mainSkill = mainSkill,
	number = number, round = round, thousands = thousands, onEnemy = onEnemy, playerHits = playerHits, hitsIn = hitsIn, atLeastOnce = atLeastOnce,
	mainSkillIs = mainSkillIs, enemyIs = enemyIs, enemyHas = resistanceOfEnemy, most = most, NO_HITS = NO_HITS, ALREADY = ALREADY,
	output = function() return build.calcsTab.mainOutput end,
	skillName = function()
		local effect = mainSkill()
		return effect and effect.name or ""
	end,
	walk = walk, criticalWeakness = criticalWeakness,
	showsAverage = function()
		local _, skill = mainSkill()
		local set = skill and skill.activeEffect and skill.activeEffect.statSet
		return set and set.skillFlags and set.skillFlags.showAverage or false
	end,
	-- What a flask in use recovers in all: "lifeTotal" or "manaTotal".
	flaskTotal = function(what)
		for _, name in ipairs({ "Flask 1", "Flask 2" }) do
			local slot = build.itemsTab.slots[name]
			local item = slot and build.itemsTab.items[slot.selItemId]
			if item and item.flaskData and number(item.flaskData[what]) > 0 then return item.flaskData[what] end
		end
	end,
	-- What the Life Flask recovers per second, or nothing.
	lifeFlask = function()
		for _, name in ipairs({ "Flask 1", "Flask 2" }) do
			local slot = build.itemsTab.slots[name]
			local item = slot and build.itemsTab.items[slot.selItemId]
			local facts = item and item.flaskData
			if facts and number(facts.lifeTotal) > 0 and number(facts.duration) > 0 then return facts.lifeTotal / facts.duration end
		end
	end,
	-- The average Thorns damage of one hit.
	thorns = function()
		local env = build.calcsTab.mainEnv
		local modDB, sum = env and env.modDB, 0
		if not modDB then return 0 end
		for _, kind in ipairs({ "Physical", "Fire", "Cold", "Lightning", "Chaos" }) do
			for _, edge in ipairs({ "Min", "Max" }) do
				for _, entry in ipairs(modDB:Tabulate("BASE", { flags = ModFlag.Thorns }, kind .. edge)) do
					if bit.band(entry.mod.flags or 0, ModFlag.Thorns) ~= 0 then sum = sum + number(entry.value) / 2 end
				end
			end
		end
		return sum * (1 + modDB:Sum("INC", { flags = ModFlag.Thorns }, "Damage") / 100)
	end,
	damageOf = function(output)
		for _, stat in ipairs({ "ArmyBestDPS", "ArmyDPS", "ComboDPS", "CombinedDPS", "TotalDPS" }) do
			if number(output[stat]) > 0 then return output[stat] end
		end
		return 0
	end,
}

return M
