-- About what the lines of unique items are worth for which nobody can give an exact number.
--
-- unique_effects.lua says what follows from the build alone. The lines here also depend on the fight: how often
-- one is hit, how many enemies die, how long an enemy's Armour stays broken. For them there is one sample fight,
-- written down in FIGHT below and shown next to every result. An estimate always
--
--   says what it assumes,
--   comes with the span it has if that assumption is off by half or by double,
--   is kept out of "With what we add" and has a sum of its own.
--
-- What the game's terms mean, with their numbers, comes from its glossary (poe2db.tw/us/Keywords, read on
-- 17 December 2026). Where a term has no number there, the line gets words and no estimate.
local effects = require("unique_effects")
local tools = effects.tools
local number, round, thousands, onEnemy = tools.number, tools.round, tools.thousands, tools.onEnemy
local playerHits, hitsIn, atLeastOnce, mainSkillIs = tools.playerHits, tools.hitsIn, tools.atLeastOnce, tools.mainSkillIs
local NO_HITS, ALREADY = tools.NO_HITS, tools.ALREADY

-- The engine calls a Strike by its former name.
local function isStrike() return mainSkillIs("MeleeSingleTarget") or mainSkillIs("Strike") end

local M = { }

-- The sample fight. Seconds between two of the same, unless said otherwise.
local FIGHT = {
	hit = { 2, "an enemy hits you every 2 seconds" },
	size = { 0.2, "each hit takes a fifth of your Life and Energy Shield" },
	kill = { 1, "one enemy dies every second" },
	stun = { 10, "you Heavy Stun something every 10 seconds" },
	pin = { 5, "you Pin something every 5 seconds" },
	flask = { 10, "you use a Flask every 10 seconds" },
	warcry = { 8, "you use a Warcry every 8 seconds" },
	leap = { 4, "you leap every 4 seconds" },
	parry = { 4, "you Parry every 4 seconds" },
	mark = { 8, "a Mark Activates every 8 seconds" },
	charge = { 3, "you gain and spend a charge every 3 seconds" },
	frozen = { 5, "every 5 seconds you hit something that is Bleeding and Frozen" },
	reload = { 3, "you reload every 3 seconds" },
	critted = { 40, "one in 20 hits you take is a critical hit" },
}

local function every(key) return FIGHT[key][1] end
local function assume(...)
	local words = { }
	for index, key in ipairs({ ... }) do words[index] = FIGHT[key][2] end
	return table.concat(words, ", ")
end

local function mod(name, kind, value, flags, keywordFlags, ...) return modLib.createMod(name, kind, value, "Unique", flags or 0, keywordFlags or 0, ...) end
local function nothing(text) return { nothing = text } end
local NOT = {
	spell = nothing("Your main skill is not a Spell."), attack = nothing("Your main skill is not an Attack."), slam = nothing("Your main skill is not a Slam."),
	hits = nothing(NO_HITS), block = nothing("You have no Block chance."), totem = nothing("You have no Totem."), bleed = nothing("You do not inflict Bleeding."),
}

-- ---------------------------------------------------------------- pieces that come up again and again

local function pool(output) return number(output.Life) + number(output.EnergyShield) end
-- What one hit of the sample fight takes, and what protection has kept away from it.
local function hitTaken(output) return pool(output) * every("size") end
local function prevented(output, kind)
	local left = number(output[kind .. "TakenHitMult"])
	if left <= 0 then left = 1 - number(output[kind == "Physical" and "PhysicalDamageReduction" or kind .. "Resist"]) / 100 end
	return math.min(hitTaken(output) * math.max(1 / math.max(left, 0.1) - 1, 0), hitTaken(output) * 4)
end
local function blocksPerSecond(output) return number(output.EffectiveBlockChance or output.BlockChance) / 100 / every("hit") end
local function usesPerSecond(output) return number(output.Speed) end

-- "Breaks 100 Armour on Hit". Fully Broken Armour lasts 15 seconds: no Armour, and 25% increased Physical Damage
-- taken from Hits.
local function breaks(output, perHit, chance)
	if not playerHits() then return NOT.hits end
	if tools.enemyIs("ArmourFullyBroken") then return nothing(ALREADY) end
	local armour = tools.enemyHas("Armour")
	local perSecond = hitsIn(output, 1) * (chance or 1) * perHit
	if perSecond <= 0 then return nil end
	if armour <= 0 then return nothing("The enemy in your Config tab has no Armour to break.") end
	local time = armour / perSecond
	local share = 15 / (15 + time)
	return {
		mods = { onEnemy("PhysicalDamageTaken", "INC", 25 * share, ModFlag.Hit), onEnemy("Armour", "MORE", -100 * share) }, average = true, upTo = math.min(1 / share, 2),
		estimate = ("the enemy has %s Armour as in your Config tab, which takes you %.1f seconds to break and then stays broken for 15"):format(thousands(armour), time),
	}
end

-- Aggravated Bleeding deals 100% more, as if the enemy were moving.
local function aggravate(share, why, situation)
	return { mods = { mod("AilmentMagnitude", "MORE", 100 * share, 0, KeywordFlag.Bleed) }, average = share < 1 or nil, why = why, situation = situation, note = "Nothing on top while the enemy moves: that counts the same." }
end
local function bleeds(output) return number(output.BleedChance) > 0 or number(output.BleedDPS) > 0 end

-- More hits of the same size, not bigger ones: twice as much in one hit gets through more than twice as much Armour.
local function again(output, share) return { damage = number(output.TotalDPS) * share } end

-- An Aftershock deals the damage of the Slam once more in the same area.
local function aftershock(share, output)
	if not mainSkillIs("Slam") then return NOT.slam end
	return { adds = again(output, share), upTo = 1, estimate = "the Aftershock deals the damage of the Slam again, and the enemy still stands there" }
end

-- Ancestrally Boosted: 30% more Damage, but a Strike is Echoed by two spirits instead. The engine counts those as
-- two more targets, so one enemy alone is not hit more often.
local function boosted(share, kind)
	if kind == "Strike" and not isStrike() or kind == "Slam" and not mainSkillIs("Slam") then return nothing("Your main skill is not a " .. kind .. ".") end
	if isStrike() then return { text = "Two spirits Echo such a Strike and hit two more enemies. One alone is not hit more often." } end
	return { mods = { mod("Damage", "MORE", 30 * share) }, average = share < 1 or nil, why = ("a boosted skill has 30%% more Damage, and %d%% of them are"):format(round(share * 100)) }
end

-- Rage: 1% more Attack Damage each. It stays for 4 seconds, then 5 are lost each second.
local function rage(amount, seconds, why)
	if not mainSkillIs("Attack") then return nothing("Rage only raises the damage of Attacks.") end
	local most = math.max(tools.most("MaximumRage"), 30)
	local now = number(tools.output().RageEffect)
	local each = math.min(amount, most)
	local average = seconds <= 4 and most or math.min(each * (4 + each / 10) / seconds, most)
	if average <= now + 0.5 then return nothing("That is hardly any Rage on average, or you have it already in your Config tab.") end
	return { mods = { mod("Damage", "MORE", average - now, ModFlag.Attack) }, average = true, estimate = ("%s, which makes %.0f Rage on average"):format(why, average) }
end

-- "Recovery which Overflows its maximum can be recovered up to 1.5 times that maximum."
local function overflow(output, part, what)
	local life = number(output.Life)
	if life <= 0 or pool(output) <= 0 then return nil end
	return { adds = { pool = number(output.TotalEHP) * life * 0.5 * part / pool(output) }, average = true, upTo = math.min(1 / part, 2), estimate = what, note = "Your Life can go up to half again of its maximum." }
end

local function words(text) return function() return { text = text } end end

local function exposure()
	-- -30% to the Resistance, as poe2db.tw and the engine since 0.28.0 have it.
	return { onEnemy("FireExposure", "BASE", 30), onEnemy("ColdExposure", "BASE", 30), onEnemy("LightningExposure", "BASE", 30) }
end

-- Players possessed by an animal spirit, from the glossary. The animals that come along are not counted.
local SPIRITS = {
	Owl = { "25% increased Energy Shield Recharge Rate", "30% increased Damage", "Gain 20% of Damage as Extra Cold Damage" },
	Serpent = { "Gain 20% of Damage as Extra Chaos Damage", "50% increased Magnitude of Poison you inflict", "30% increased Damage" },
	Primate = { "+23% to Chaos Resistance", "+3% to Maximum Chaos Resistance", "Minions deal 30% increased Damage" },
	Bear = { "30% increased Life Regeneration Rate", "60% increased Stun Threshold", "8% reduced Damage taken" },
	Boar = { "Gain 20% of Damage as Extra Physical Damage", "50% increased Magnitude of Bleeding you inflict", "8% reduced Damage taken" },
	Ox = { "60% increased Armour", "60% increased Elemental Ailment Threshold", "8% reduced Damage taken" },
	Wolf = { "10% increased Skill Speed", "5% increased Movement Speed" },
	Stag = { "+3% to all Maximum Elemental Resistances", "10% increased Skill Speed", "5% increased Movement Speed", "Gain 20% of Damage as Extra Lightning Damage" },
	Cat = { "60% increased Evasion Rating", "30% increased Critical Hit Chance", "10% increased Skill Speed", "5% increased Movement Speed" },
}
local function possessed(kind)
	if not SPIRITS[kind] then return nil end
	return { lines = SPIRITS[kind], why = "what the Spirit Of The " .. kind .. " gives", note = "The animals that come along are not counted." }
end

-- ---------------------------------------------------------------- skills the item uses by itself

-- "Trigger X Skill when ...": how often, and where that comes from. What one use deals is measured by
-- api/uniques.lua with the item equipped. Second value: true if it follows from the build.
local triggers = {
	{ "when you Heavy Stun", function() return 1 / every("stun"), assume("stun") end },
	{ "when you use a Flask", function() return 1 / every("flask"), assume("flask") end },
	{ "when your Marks Activate", function() return 1 / every("mark"), assume("mark") end },
	{ "when you Pin a target", function() return 1 / every("pin"), assume("pin") end },
	{ "on Hitting a Bleeding and Frozen target", function() return 1 / every("frozen"), assume("frozen") end },
	{ "when you land$", function() return 1 / every("leap"), assume("leap") end },
	{ "on casting a Spell", function(output) return mainSkillIs("Spell") and usesPerSecond(output) or 0, "one for each cast of your main skill" end },
	{ "on Critical Hit", function(output) return hitsIn(output, 1) * number(output.CritChance) / 100, "one for each critical hit of your main skill" end },
	{ "on killing a Shocked Enemy", function() return 1 / every("kill"), assume("kill") .. " while Shocked" end },
	{ "every 1%.2 metres travelled", function() return 1, "you keep moving, and once a second there is a Corpse next to an enemy" end },
	{ "every 0%.2 seconds while moving", function() return 1, "you change between standing and moving, and one use a second reaches the enemy" end },
	{ "^When you Consume a Charge Trigger", function() return 1 / every("charge"), assume("charge") end },
	{ "^When you Reload, triggers", function(output)
		local bolts, speed = number(output.BoltCount), number(output.Speed)
		if bolts >= 1 and speed > 0 then return speed / bolts, ("you empty a clip in %.1f seconds"):format(bolts / speed) end
		return 1 / every("reload"), assume("reload")
	end },
	{ "to Trigger .* per 25 Strength$", function(output, line)
		local chance = tonumber(line:match("([%d%.]+)%% chance to Trigger")) or 0
		return hitsIn(output, 1) * math.min(chance / 100 * math.floor(number(output.Str) / 25), 1), "from your Strength and speed"
	end },
}
function M.trigger(line, output)
	if not line:lower():find("trigger") then return nil end
	for _, entry in ipairs(triggers) do
		if line:find(entry[1]) then return entry[2](output, line) end
	end
end

-- ---------------------------------------------------------------- the lines

-- The wording and what it becomes, as in M.translations of unique_effects.lua, with three things more:
--   estimate    what is assumed. Without it the line follows from the build and counts as "added".
--   adds        put on top of the result: damage, life, mana, shield (per second) or pool (hit pool)
--   mods        modifiers made here
M.lines = {
	-- ------------------------------------------------ Life, Mana and Energy Shield that come back
	{ "^Recover Energy Shield equal to ([%d%.]+)%% of Armour over 4 seconds when you Block$", function(value, output)
		if blocksPerSecond(output) <= 0 then return NOT.block end
		return { adds = { shield = number(output.Armour) * value / 100 * blocksPerSecond(output) }, estimate = assume("hit") }
	end },
	{ "^Damage Blocked is Recouped as Mana$", function(output)
		if blocksPerSecond(output) <= 0 then return NOT.block end
		return { adds = { mana = hitTaken(output) * blocksPerSecond(output) }, estimate = assume("hit", "size") }
	end },
	{ "^([%d%.]+)%% of (%a+) [dD]amage prevented Recouped as Life$", function(value, kind, output)
		local part = kind == "Physical" and 0.5 or 0.25
		return { adds = { life = prevented(output, kind) * value / 100 * part / every("hit") }, estimate = assume("hit", "size") .. (", and %d%% of that is %s"):format(part * 100, kind) }
	end },
	{ "^([%d%.]+)%% of damage taken from enemies with an Open Weakness Recouped as Life$", function(value, output)
		return { adds = { life = hitTaken(output) * value / 100 / every("hit") }, estimate = assume("hit", "size") .. ", and the enemy has an Open Weakness" }
	end },
	{ "^Every ([%d%.]+) seconds, Consume a nearby Corpse to Recover ([%d%.]+)%% of maximum Life$", function(seconds, value, output)
		return { adds = { life = number(output.Life) * value / 100 / seconds }, estimate = "there is always a Corpse near you, so not against a boss that stands alone" }
	end },
	{ "^Recover ([%d%.]+)%% of maximum Life for each Endurance Charge consumed$", function(value, output)
		return { adds = { life = number(output.Life) * value / 100 / every("charge") }, estimate = assume("charge") }
	end },
	{ "^Recover ([%d%.]+)%% of maximum Life per maximum Rage over 4 seconds when you Warcry while at maximum Rage$", function(value, output)
		return { adds = { life = number(output.Life) * value / 100 * math.max(tools.most("MaximumRage"), 30) / every("warcry") }, estimate = assume("warcry") .. " at maximum Rage" }
	end },
	{ "^Every Rage also grants ([%d%.]+) Life gained per enemy killed$", function(value)
		return { adds = { life = value * math.max(tools.most("MaximumRage"), 30) / every("kill") }, estimate = assume("kill") .. " and you have all your Rage" }
	end },
	{ "^Recover ([%d%.]+) Mana when you Kill an Enemy with a Critical Hit$", function(value, output)
		if not playerHits() then return NOT.hits end
		return { adds = { mana = value * number(output.CritChance) / 100 / every("kill") }, estimate = assume("kill") }
	end },
	{ "^Non%-Unique Life Flasks apply their Effects constantly$", function()
		local flask = tools.lifeFlask()
		if not flask then return nothing("You have no Life Flask.") end
		return { adds = { life = flask * 0.35 }, why = "what your Life Flask recovers per second, with the 60 to 70% less of this item" }
	end },
	{ "^Your Life Flask also applies to your Minions$", function()
		local flask = tools.lifeFlask()
		if not flask then return nothing("You have no Life Flask.") end
		return { text = ("Each of your minions then recovers about %s Life per second while the Flask lasts."):format(thousands(flask)) }
	end },
	{ "^Excess Life Recovery from Leech is applied to Energy Shield$", function(output)
		local leech = number(output.LifeLeechGainRate)
		if leech <= 0 then return nothing("You do not Leech Life.") end
		return { adds = { shield = leech }, situation = "while your Life is full" }
	end },
	{ "^Sacrifice ([%d%.]+)%% of maximum Life to gain that much Energy Shield when you Cast a Spell$", function(value, output)
		if not mainSkillIs("Spell") then return NOT.spell end
		local each = number(output.Life) * value / 100
		return { adds = { life = -each * usesPerSecond(output), shield = each * usesPerSecond(output) }, why = "with the speed of your main skill" }
	end },
	{ "^Lose ([%d%.]+) Life when you use a Skill$", function(value, output) return { adds = { life = -value * usesPerSecond(output) }, why = "with the speed of your main skill" } end },
	{ "^Take Physical Damage equal to ([%d%.]+)%% of your maximum Life when you use an Attack$", function(value, output)
		if not mainSkillIs("Attack") then return NOT.attack end
		return { adds = { life = -number(output.Life) * value / 100 * usesPerSecond(output) }, why = "with the speed of your main skill, before your own protection" }
	end },
	{ "^Take ([%d%.]+) Chaos Damage per second per Entropic Wasting while not on Low Life$", function(value, output)
		return { adds = { life = -value * 5 * (1 - number(output.ChaosResist) / 100) }, estimate = "5 Entropic Wasting on average, of 10 at most" }
	end },
	{ "^Lose ([%d%.]+)%% of maximum Life per second while you have a Soul$", function(value, output)
		return { adds = { life = -number(output.Life) * value / 100 }, estimate = assume("kill") .. ", so you always have Souls" }
	end },
	{ "^([%d%.]+)%% increased Life Regeneration rate per Soul$", function(value) return { lines = { ("%g%% increased Life Regeneration rate"):format(value * 10) }, estimate = "10 Souls on average" } end },
	{ "^Leech ([%d%.]+)%% of Physical Attack Damage as Life against Ignited Enemies$", function(value)
		return not playerHits() and NOT.hits or { lines = { ("Leech %s%% of Physical Attack Damage as Life"):format(value) }, situation = "while the enemy is Ignited" }
	end },
	{ "^Gain Guard equal to ([%d%.]+)%% of missing Energy Shield for 4 seconds when you Dodge Roll$", function(value, output)
		return { adds = { pool = number(output.EnergyShield) * 0.5 * value / 100 }, estimate = "half of your Energy Shield is missing, and you roll before the hit" }
	end },
	{ "^Take Physical Damage equal to ([%d%.]+)%% of your maximum Life plus maximum Energy Shield when you Raise a Zombie$", function(value, output)
		return { text = ("That is %s Damage for each Zombie, before your own protection."):format(thousands(pool(output) * value / 100)) }
	end },
	{ "^Lose ([%d%.]+)%% of your maximum Mana when you Block$", function(value, output)
		if blocksPerSecond(output) <= 0 then return { text = ("That is %s Mana for each Block."):format(thousands(number(output.Mana) * value / 100)) } end
		return { adds = { mana = -number(output.Mana) * value / 100 * blocksPerSecond(output) }, estimate = assume("hit") }
	end },

	{ "^Life Recovery from Flasks can Overflow Maximum Life$", function(output)
		return overflow(output, 0.5, "you use your Life Flask before the fight gets hard, so that half of the additional Life is there on average")
	end },
	{ "^Life Leech can Overflow maximum Life$", function(output)
		if number(output.LifeLeechGainRate) <= 0 then return nothing("You do not Leech Life.") end
		return overflow(output, 0.5, "you Leech enough that half of the additional Life is there on average")
	end },
	{ "^Life Regeneration can Overflow Maximum Life$", function(output)
		if number(output.LifeRegenRecovery) <= 0 then return nothing("You have no Life Regeneration.") end
		return overflow(output, 0.5, "half of the additional Life is there on average")
	end },
	{ "^Damage over Time bypasses your Energy Shield$", function(output)
		if number(output.EnergyShield) < 1 then return nothing("You have no Energy Shield.") end
		return { text = ("A drawback: against Ignite, Bleeding and the like you only have your %s Life, not your %s Energy Shield."):format(thousands(number(output.Life)), thousands(number(output.EnergyShield))) }
	end },
	{ "^([%d%.]+)%% increased Mana Cost Efficiency of Curses$", function(value) return { text = ("Your Curses cost %d%% less Mana."):format(round(100 - 100 / (1 + value / 100))) } end },

	-- ------------------------------------------------ damage on top
	{ "^([%d%.]+)%% of Melee Physical Damage taken reflected to Attacker$", function(value, output)
		return { adds = { damage = hitTaken(output) * 0.5 * value / 100 / every("hit") }, estimate = assume("hit", "size") .. ", and half of that is Physical Damage in melee" }
	end },
	{ "^([%d%.]+)%% chance to deal your Thorns Damage to Enemies you Hit with Melee Attacks$", function(value, output)
		if not mainSkillIs("Melee") then return nothing("Your main skill is not a Melee Attack.") end
		local thorns = tools.thorns()
		if thorns <= 0 then return nothing("You have no Thorns damage.") end
		return { adds = { damage = thorns * value / 100 * hitsIn(output, 1) }, why = ("%s Thorns damage, from your speed and hit chance"):format(thousands(thorns)), note = "Before the enemy's Armour and Resistances." }
	end },
	{ "^Blocking Damage Poisons the Enemy as though dealing ([%d%.]+) Base Chaos Damage$", function(value, output)
		if blocksPerSecond(output) <= 0 then return NOT.block end
		return { adds = { damage = value * 0.2 * math.min(blocksPerSecond(output) * 4, 1) }, estimate = assume("hit") .. ", and Poison deals 20% per second for 4 seconds" }
	end },
	{ "^Inflict Corrupted Blood equal to ([%d%.]+)%% of your maximum Life when you Block$", function(value, output)
		if blocksPerSecond(output) <= 0 then return NOT.block end
		return { adds = { damage = math.min(number(output.Life) * value / 100 * blocksPerSecond(output), tools.damageOf(output)) }, estimate = assume("hit") .. ", and your damage sets all of it off: it doubles the Life the enemy loses until it is used up" }
	end },
	{ "^Deal Physical damage equal to ([%d%.]+)%% of target's Corrupted Blood when inflicting Parried$", function(value, output)
		return { adds = { damage = number(output.Life) * 2 * value / 100 / every("parry") }, estimate = assume("parry") .. " with the Corrupted Blood of one Block on the enemy" }
	end },
	{ "^Your Totems Ignite Enemies within a radius of 2 metres as though dealing Base Fire Damage equal to ([%d%.]+)%% of their maximum Life$", function(value, output)
		local life = number(output.TotemLife)
		if life <= 0 then return NOT.totem end
		return { adds = { damage = life * value / 100 * 0.2 * (1 - tools.enemyHas("FireResist", "ElementalResist") / 100) }, why = "Ignite deals 20% per second, less the enemy's Fire Resistance", note = "One Ignite counts at a time, however many Totems there are." }
	end },
	{ "^Totems gain Fire Thorns damage equal to ([%d%.]+)%% of their maximum Life$", function(value, output)
		local life = number(output.TotemLife)
		if life <= 0 then return NOT.totem end
		return { adds = { damage = life * value / 100 * 0.5 * (1 - tools.enemyHas("FireResist", "ElementalResist") / 100) }, estimate = "a Totem is hit in melee every 2 seconds" }
	end },
	{ "^Poison inflicted with this weapon is Necrotic$", function(output)
		local poison, count = number(output.PoisonDPS), hitsIn(output, 4) * math.min(number(output.PoisonChance), 100) / 100
		if poison <= 0 or count <= 0 then return nothing("You do not Poison.") end
		local more = count - math.max(number(output.PoisonStacksMax), 1)
		if more <= 0 then return nothing("You do not Poison often enough for more of them at a time than you may have anyway.") end
		return { adds = { damage = poison * more }, why = ("%.1f Poisons at a time, from your speed and chance, instead of the usual limit"):format(count) }
	end },
	{ "^Slam Skills you use yourself cause an additional Aftershock$", function(output) return aftershock(1, output) end },
	{ "^([%d%.]+)%% Surpassing chance for Slam Skills you use yourself to cause an Aftershock$", function(value, output) return aftershock(value / 100, output) end },
	{ "^([%d%.]+)%% Surpassing chance for Empowered Slams to cause an Aftershock$", function(value, output)
		local made = aftershock(value / 100, output)
		if made.estimate then made.estimate = made.estimate .. "; only for Empowered Slams" end
		return made
	end },
	{ "^Every second (%a+) Skill you use while Shapeshifted is Ancestrally Boosted$", function(kind) return boosted(0.5, kind) end },
	{ "^Strikes are Ancestrally Boosted, no more than once every ([%d%.]+) seconds$", function(seconds, output)
		local speed = usesPerSecond(output)
		return boosted(speed > 0 and math.min(1 / (seconds * speed), 1) or 0, "Strike")
	end },
	{ "^The next ([%d%.]+) Fire Spells you cast after gaining a Fire Infusion are Ancestrally Boosted$", function()
		if not mainSkillIs("Spell") or not mainSkillIs("Fire") then return nothing("Your main skill is not a Fire Spell.") end
		local made = boosted(0.5)
		made.estimate = "half of your Fire Spells are boosted, which have 30% more Damage then"
		return made
	end },
	{ "^Strike skills which create Bells are Ancestrally Boosted$", words("Two spirits Echo such a Strike, and each can make a Bell of its own.") },
	{ "^Breaks ([%d%.]+) Armour on Hit$", function(value, output) return breaks(output, tonumber(value)) end },
	{ "^Critical Hits Break ([%d%.]+) Armour$", function(value, output) return breaks(output, tonumber(value), number(output.CritChance) / 100) end },
	{ "^Breaks Armour equal to ([%d%.]+)%% of damage from Hits with this weapon$", function(value, output) return breaks(output, number(output.AverageHit or output.AverageDamage) * value / 100) end },
	{ "^Inflict Sundered Armour on Knocking back enemies with$", function()
		return not playerHits() and NOT.hits or { mods = { onEnemy("PhysicalDamageTaken", "INC", 25, ModFlag.Hit) }, situation = "once the enemy's broken Armour is Sundered" }
	end },
	{ "^Aggravate Bleeding on targets you Critically Hit with Attacks$", function(output)
		return not bleeds(output) and NOT.bleed or aggravate(atLeastOnce(output, number(output.CritChance), 8), "how often you crit in the 8 seconds a Bleeding lasts")
	end },
	{ "^([%d%.]+)%% chance to Aggravate Bleeding on Hit$", function(value, output)
		return not bleeds(output) and NOT.bleed or aggravate(atLeastOnce(output, tonumber(value), 8), "at least once in the 8 seconds a Bleeding lasts")
	end },
	{ "^Aggravate Bleeding on Enemies when they Enter your Presence$", function(output) return not bleeds(output) and NOT.bleed or aggravate(1, nil, "right after a Bleeding enemy has come near") end },
	{ "^Aggravate Bleeding on targets you Freeze$", function(output) return not bleeds(output) and NOT.bleed or aggravate(1, nil, "after you have Frozen a Bleeding enemy") end },
	{ "^Aggravating any Bleeding with this Weapon also Aggravates all Ignites on the target$", function(output)
		if number(output.IgniteDPS) <= 0 then return nothing("You do not Ignite.") end
		return { mods = { mod("AilmentMagnitude", "MORE", 100, 0, KeywordFlag.Ignite) }, situation = "once the Bleeding is Aggravated" }
	end },
	{ "^Inflicts Bleeding on Hit$", function() return not playerHits() and NOT.hits or { mods = { mod("BleedChance", "BASE", 100) }, why = "always" } end },
	{ "^Hits that Freeze targets always inflict Bleeding$", function() return not playerHits() and NOT.hits or { mods = { mod("BleedChance", "BASE", 100) }, situation = "for the hit that Freezes" } end },
	{ "^Ambushing Hits inflict Poison$", function() return not playerHits() and NOT.hits or { mods = { mod("PoisonChance", "BASE", 100) }, situation = "for the attack that breaks Stealth" } end },
	{ "^([%d%.]+)%% increased Damage with Ambushing Skills$", function(value) return not playerHits() and NOT.hits or { lines = { value .. "% increased Damage" }, situation = "for the attack that breaks Stealth" } end },
	{ "^([%d%.]+)%% increased Critical Hit chance with Ambushing Skills$", function(value) return not playerHits() and NOT.hits or { lines = { value .. "% increased Critical Hit Chance" }, situation = "for the attack that breaks Stealth" } end },
	{ "^Surprise enemies in your Presence when you break Stealth$", function()
		if not playerHits() then return NOT.hits end
		return { mods = { mod("CritChanceLucky", "FLAG", true) }, situation = "for the next hit on each of them", note = "Being Surprised makes your critical hit chance against them Lucky." }
	end },
	{ "^Inevitable Attack Critical Hits$", function()
		return not mainSkillIs("Attack") and NOT.attack or { mods = { mod("InevitableCriticalHits", "FLAG", true, ModFlag.Attack) }, average = true, why = "every hit is rolled again until it crits, each time for less of the bonus" }
	end },
	{ "^([%d%.]+)%% chance for Spell Damage with Critical Hits to be Lucky$", function(value, output)
		if not mainSkillIs("Spell") or not playerHits() then return NOT.spell end
		local chance = number(output.CritChance) / 100
		local crits = chance * math.max(number(output.CritMultiplier), 1)
		local part = crits / (crits + 1 - chance)
		return { mods = { mod("LuckyHitsChance", "BASE", value * part, ModFlag.Spell) }, average = true, why = ("%d%% of your damage comes from critical hits"):format(round(part * 100)) }
	end },
	{ "^On Hitting an enemy, gains maximum added Lightning damage equal to$", function(output)
		if not mainSkillIs("Attack") then return NOT.attack end
		local gained = math.min(round(hitsIn(output, 20) * 20), 500)
		return { lines = { ("Adds 1 to %d Lightning Damage to Attacks"):format(gained) }, upTo = math.min(500 / gained, 2), estimate = ("a boss has a Power of 20, which makes %d with your speed"):format(gained) }
	end },
	{ "^Damaging Attacks which do not already consume Endurance Charges consume an Endurance Charges if able to Gain ([%d%.]+)%% of damage as Chaos damage$", function(value, output)
		local speed = usesPerSecond(output)
		if not mainSkillIs("Attack") or speed <= 0 then return NOT.attack end
		return { lines = { ("Gain %g%% of Damage as Extra Chaos Damage"):format(value * math.min(1 / every("charge") / speed, 1)) }, average = true, estimate = assume("charge") }
	end },
	{ "^Bow Attacks that Sacrifice a Minion Gain ([%d%.]+)%% of Damage as Extra Physical Damage$", function(value)
		return not playerHits() and NOT.hits or { lines = { ("Gain %s%% of Damage as Extra Physical Damage"):format(value) }, situation = "as long as there is a Reviving Minion to Sacrifice" }
	end },
	{ "^Gain ([%d%.]+) Rage when Critically Hit by an Enemy$", function(value) return rage(tonumber(value), every("critted"), assume("hit") .. " and " .. assume("critted")) end },
	{ "^Gain ([%d%.]+) Rage when any Life Flask effect ends", function(value) return rage(tonumber(value), every("flask"), assume("flask")) end },
	{ "^Gain ([%d%.]+) Rage per second while Sprinting$", function(value) return { text = ("You come out of a Sprint of 5 seconds with %d Rage. It stays for 4 seconds."):format(value * 5) } end },
	{ "^Eat a Soul when you Hit an enemy with an Open Weakness$", function()
		if not playerHits() then return NOT.hits end
		return { lines = { "25% increased Skill Speed" }, average = true, estimate = "25 Souls on average, of 50 at most, each for 1% increased Skill Speed" }
	end },
	{ "^Skills have ([%d%.]+)%% chance to not expend their Cooldowns when used$", function(value, output)
		if number(output.Cooldown) <= 0 then return nothing("Your main skill has no Cooldown.") end
		return { mods = { mod("CooldownRecovery", "MORE", 100 / (1 - value / 100) - 100) }, average = true, why = "on average over many uses" }
	end },
	{ "^Enemies you Heavy Stun are permanently Crushed$", function()
		return tools.enemyIs("Crushed") and nothing(ALREADY) or { mods = { onEnemy("Condition:Crushed", "FLAG", true) }, situation = "once you have Heavy Stunned the enemy" }
	end },
	{ "^Parried enemies take more Spell Damage instead of more Attack Damage$", function()
		return not mainSkillIs("Spell") and NOT.spell or { lines = { "50% more Spell Damage" }, situation = "for 2 seconds after a Parry" }
	end },
	{ "^Inflict Elemental Exposure to enemies 3 metres in front of you$", function() return { mods = exposure(), situation = "while your Shield is Raised in front of the enemy" } end },
	{ "^Inflicts Elemental Exposure when this Weapon Fully Breaks Armour$", function() return { mods = exposure(), situation = "after you have Fully Broken the enemy's Armour" } end },
	{ "^Cold Damage from Hits also Contributes to Flammability and Ignite Magnitudes$", function() return not playerHits() and NOT.hits or { mods = { mod("ColdCanIgnite", "FLAG", true) }, why = "with the Cold Damage of your main skill" } end },
	{ "^Increases and Reductions to Light Radius also$", function(output)
		local more = round((number(output.LightRadiusMod) - 1) * 100)
		if more == 0 or output.LightRadiusMod == nil then return nothing("Your Light Radius is not increased.") end
		return { mods = { mod("AilmentMagnitude", "INC", more, 0, KeywordFlag.Ignite) }, why = ("your Light Radius is increased by %d%%"):format(more) }
	end },
	{ "^Ammunition Skills load ([%d%.]+)%% increased number of Bolts$", function(value, output)
		local bolts = number(output.BoltCount)
		if bolts < 1 then return nothing("Your main skill needs no reloading.") end
		local more = round(bolts * value / 100)
		return { mods = { mod("CrossbowBoltCount", "BASE", more) }, why = ("%d Bolts before you reload instead of %d"):format(bolts + more, bolts) }
	end },
	{ "^([%d%.]+)%% chance when you Reload an empty clip for that Crossbow skill to not expend Ammunition for 4 seconds$", function(value, output)
		local bolts, speed = number(output.BoltCount), usesPerSecond(output)
		if bolts < 1 or speed <= 0 then return nothing("Your main skill needs no reloading.") end
		local free, clip = 4 * value / 100, bolts / speed
		return { mods = { mod("ChanceToNotConsumeAmmo", "BASE", 100 * free / (clip + free)) }, average = true, estimate = ("you empty a clip in %.1f seconds"):format(clip) }
	end },
	{ "^Bow Rain Skills fire ([%d%.]+)%% increased number of Projectiles$", function(value, output)
		return not (tools.skillName():find("Rain") and mainSkillIs("Attack")) and nothing("Your main skill is not a Rain Skill.") or { adds = again(output, value / 200), estimate = "half of the additional arrows hit the same enemy" }
	end },
	{ "^Rain Skills fire an additional Projectile$", function(output)
		return not tools.skillName():find("Rain") and nothing("Your main skill is not a Rain Skill.") or { adds = again(output, 0.05), estimate = "one more of about ten projectiles, and every other one hits the same enemy" }
	end },
	{ "^Projectile Attacks with this weapon advance Death's Chords$", function(output)
		if not playerHits() then return NOT.hits end
		local chance, multiplier = number(output.CritChance) / 100, math.max(number(output.CritMultiplier), 1)
		local now = 1 + chance * (multiplier - 1)
		return { adds = again(output, 5 / 7 + 2 / 7 * multiplier / now - 1), why = "two of seven attacks are sure to crit", note = "The others inflict Bleeding, Impale, Leech, Pierce or give Reaper's Touch, which is not in this number." }
	end },
	{ "^That Spell deals ([%d%.]+)%% more Chaos Damage over Time per Flask Charge removed this way$", function(value, output)
		local casts = usesPerSecond(output)
		if not mainSkillIs("Spell") or casts <= 0 then return NOT.spell end
		return { mods = { mod("ChaosDamage", "MORE", value * math.min(1.5 / casts, 40), 0, KeywordFlag.ChaosDot) }, average = true, estimate = "your Mana Flask gains 1.5 charges per second, and every cast uses up what came in since the last one" }
	end },
	{ "^Enemies are Culled on Block$", function(output)
		if blocksPerSecond(output) <= 0 then return NOT.block end
		return { text = "Kills what is nearly dead: normal monsters at 35% of their Life, magic ones at 20%, rare ones at 10% and bosses at 5%. Against a boss that is like 5% more damage." }
	end },
	{ "^You have Divine Strikes while your Armour is Fully Broken$", function()
		return not isStrike() and nothing("Your main skill is not a Strike.") or { lines = { "Gain 15% of Damage as Extra Lightning Damage" }, situation = "while your Armour is Fully Broken" }
	end },
	{ "^Hits from your Sand Disks inflict ([%d%.]+) Wind Blade", words("Each Wind Blade stores 20% of the Physical Damage of its hit, 10 at most. They go off 2 seconds after the last one.") },

	-- ------------------------------------------------ protection
	{ "^([%d%.]+)%% chance to Avoid Death from Hits$", function(value, output)
		local hits = number(output.TotalNumberOfHits)
		if hits <= 0 then return nil end
		local extra = value / (100 - value)
		-- One more hit on average, but a toss of a coin: the hardest hit you survive stays as it is. Who cannot take a
		-- single hit would seem to live five times as long.
		local whole, own = number(output.TotalEHP) / hits * extra, number(output.TotalEHP)
		return {
			adds = { pool = math.min(whole, own) }, average = true, upTo = 1,
			estimate = ("you survive %s on average, however hard it is; the hardest single hit you can take stays the same"):format(extra == 1 and "one more hit" or ("%g more hits"):format(round(extra * 10) / 10)),
			note = whole > own and "Counted as no more than double, because a single hit of this enemy kills you otherwise." or nil,
		}
	end },
	{ "^Dodge Roll avoids all Hits$", function()
		return { mods = { mod("AvoidAllDamageFromHitsChance", "BASE", 15) }, average = true, estimate = "you roll in time for one hit in seven that you could not have avoided otherwise" }
	end },
	{ "^Deflect all Hits you take while you have Endurance Charges$", function() return { mods = { mod("DeflectionRating", "BASE", 1000000) }, situation = "while you have Endurance Charges", note = "Each hit that gets through costs one of them." } end },
	{ "^Chance to Deflect Hits is Lucky if Stealth has broken Recently$", function() return { mods = { mod("DeflectIsLucky", "FLAG", true) }, situation = "for 4 seconds after you have broken Stealth" } end },
	{ "^([%d%.]+)%% of Evasion Rating also grants Chaos Damage reduction$", function(value, output)
		local hit = number(output.ChaosEnemyDamage)
		if hit <= 0 then hit = hitTaken(output) end
		local rating = number(output.Evasion) * value / 100
		local less = math.min(rating / (rating + hit * (data.misc.ArmourRatio or 10)) * 100, 90)
		return { mods = { mod("ChaosDamageTakenWhenHit", "MORE", -less) }, average = true, why = ("against a Chaos hit of %s, worked out as for Armour"):format(thousands(hit)) }
	end },
	{ "^%+([%d%.]+)%% of Armour also applies to Elemental Damage per 5%% Chance to Deflect that Hit$", function(value, output)
		local steps = math.floor(number(output.DeflectChance) / 5)
		return steps < 1 and nothing("You have less than 5% chance to Deflect.") or { lines = { ("+%g%% of Armour also applies to Elemental Damage"):format(value * steps) }, why = ("with your %d%% chance to Deflect"):format(number(output.DeflectChance)) }
	end },
	{ "^%+([%d%.]+) to Deflection Rating per 50 missing Energy Shield$", function(value, output)
		return { lines = { ("+%d to Deflection Rating"):format(value * number(output.EnergyShield) / 2 / 50) }, average = true, estimate = "half of your Energy Shield is missing" }
	end },
	{ "^([%d%.]+)%% increased Armour Break Duration$", words("Armour you have Fully Broken stays broken for about twice as long.") },
	{ "^Gain Deflection Rating equal to 100%% of Missing Armour$", function(output)
		return { lines = { ("+%d to Deflection Rating"):format(number(output.Armour)) }, situation = "while your Armour is Fully Broken", note = "Your Armour itself then protects you from nothing." }
	end },
	{ "^([%d%.]+)%% of Damage taken from Hits bypasses Energy Shield if Energy Shield is below half$", function(value)
		local mods = { }
		for _, kind in ipairs({ "Physical", "Fire", "Cold", "Lightning", "Chaos" }) do mods[#mods + 1] = mod(kind .. "EnergyShieldBypass", "BASE", value / 2) end
		return { mods = mods, average = true, estimate = "your Energy Shield is below half for half of the hits" }
	end },
	{ "^Gain 1 Leviathan Scale every 4 seconds$", function()
		return { lines = { "28% more Armour", "+175% of Armour also applies to Lightning Damage" }, average = true, upTo = 10 / 7, estimate = "7 Leviathan Scales on average, of 10 at most: each gives 4% more Armour and 25% of it against Lightning Damage", note = "Each time you are Stunned you lose one." }
	end },
	{ "^Enemies in your Presence Gain ([%d%.]+)%% of their Physical Damage as Extra Fire Damage$", function(value) return { mods = { onEnemy("PhysicalDamageGainAsFire", "BASE", tonumber(value)) }, why = "a drawback" } end },
	{ "^Increases Movement Speed by ([%d%.]+)%%, plus 1%% per ([%d%.]+) Evasion Rating, up to a maximum of ([%d%.]+)%%$", function(base, per, most, output)
		local speed = math.min(base + math.floor(number(output.Evasion) / per), tonumber(most))
		return { mods = { mod("MovementSpeed", "OVERRIDE", 1 + speed / 100) }, why = ("%d%% with your Evasion Rating, and nothing else counts"):format(speed) }
	end },
	{ "^Possessed by Spirit Of The (%a+)$", possessed },
	{ "^Possessed by Spirit Of The (%a+) for ([%d%.]+) seconds on use$", possessed },

	-- ------------------------------------------------ flasks and charms, while they are in effect
	{ "^Grants Onslaught during effect$", function() return { mods = { mod("Condition:Onslaught", "FLAG", true) }, why = "for as long as it lasts" } end },
	{ "^Grants up to your maximum Rage on use$", function()
		if not mainSkillIs("Attack") then return nothing("Rage only raises the damage of Attacks.") end
		local more = math.max(tools.most("MaximumRage"), 30) - number(tools.output().RageEffect)
		return more < 1 and nothing(ALREADY) or { mods = { mod("Damage", "MORE", more, ModFlag.Attack) }, situation = "for about 4 seconds, then it fades" }
	end },
	{ "^Lightning Damage of Enemies Hitting you is Unlucky during effect$", function()
		return { mods = { mod("LightningDamageTakenWhenHit", "MORE", -20 / 3) }, average = true, why = "the damage of monsters varies by 20%, and the lower of two rolls is 6.7% less on average" }
	end },
	{ "^([%d%.]+)%% of Chaos damage you prevent when Hit Recouped as Life and Mana during effect$", function(value, output)
		local back = prevented(output, "Chaos") * value / 100 / every("hit")
		return { adds = { life = back, mana = back }, estimate = assume("hit", "size") .. ", all of it Chaos Damage" }
	end },
	{ "^([%d%.]+)%% of Damage taken during effect Recouped as Life$", function(value, output)
		return { adds = { life = hitTaken(output) * value / 100 / every("hit") }, estimate = assume("hit", "size") }
	end },
	{ "^Gain ([%d%.]+) Rage when Hit by an Enemy during effect$", function(value, _, _, item)
		if not mainSkillIs("Attack") then return nothing("Rage only raises the damage of Attacks.") end
		local lasts = item and item.flaskData and number(item.flaskData.duration) or 0
		local average = math.min(value * lasts / every("hit") / 2, math.max(tools.most("MaximumRage"), 30))
		if average <= number(tools.output().RageEffect) then return nothing(ALREADY) end
		return { mods = { mod("Damage", "MORE", average - number(tools.output().RageEffect), ModFlag.Attack) }, average = true, estimate = ("%s, which makes %.0f Rage on average in %.0f seconds"):format(assume("hit"), average, lasts) }
	end },
	{ "^Every 3 seconds during Effect, deal 100%% of Mana spent", function(output)
		local spent = number(output.ManaPerSecondCost)
		return spent <= 0 and nothing("Your main skill costs no Mana.") or { adds = { damage = spent }, why = "what your main skill costs per second, before the enemy's Chaos Resistance" }
	end },
	{ "^Deals ([%d%.]+)%% of current Mana as Chaos Damage to you when Effect ends$", function(value, output)
		return { text = ("A drawback: %s Damage if your Mana is full, before your Chaos Resistance."):format(thousands(number(output.Mana) * value / 100)) }
	end },
	{ "^Consumes all charges when used to grant Bloodwell", function(_, _, item)
		local charges = item and item.flaskData and number(item.flaskData.chargesMax) or 0
		if charges < 10 then return nil end
		return { lines = { ("Gain %d%% of Damage as Extra Physical Damage"):format(math.floor(charges / 10)) }, why = ("1%% for every 10 of its %d charges, if it is full"):format(charges) }
	end },
	{ "^This Flask cannot be Used but applies its Effect constantly$", function(_, _, item)
		local facts = item and item.flaskData
		if not facts or number(facts.manaTotal) <= 0 or number(facts.duration) <= 0 then return nil end
		return { adds = { mana = facts.manaTotal / facts.duration }, why = "all of the time, without using it" }
	end },
	{ "^Creates Ignited Ground for 4 seconds when used, Igniting enemies as though dealing Fire damage equal to ([%d%.]+)%% of your maximum Life$", function(value, output)
		return { adds = { damage = number(output.Life) * value / 100 * 0.2 * (1 - tools.enemyHas("FireResist", "ElementalResist") / 100) }, situation = "for the 4 seconds, if the enemy stands in it" }
	end },
	{ "^Recover (%a+) equal to ([%d%.]+)%% of (%a+) Flask's Recovery Amount when used$", function(gets, value, from)
		local total = tools.flaskTotal(from == "Mana" and "manaTotal" or "lifeTotal")
		return not total and nothing("You have no " .. from .. " Flask.") or { text = ("That is %s %s each time."):format(thousands(total * value / 100), gets) }
	end },
	{ "^Wayfarer$", function()
		return { lines = { "+250 to Armour", "+250 to Evasion Rating", "+50% to all Elemental Resistances" }, estimate = "you have discovered 50 Waypoints: each gives 5 Armour and Evasion Rating and 1% to Elemental Resistances" }
	end },
	{ "^Has No Spirit$", function(_, _, item)
		local spirit = item and number(item.spiritValue) or 0
		return spirit <= 0 and nothing("The numbers already have no Spirit of it.") or { lines = { ("-%d to Spirit"):format(spirit) }, why = "the original gives it the Spirit of its base" }
	end },
	{ "^Convert 100%% of maximum Energy Shield to maximum Divinity$", function(output)
		if number(output.EnergyShield) < 1 then return nothing("The numbers already have no Energy Shield left: all of it pays for skills as Divinity.") end
		return { mods = { mod("EnergyShield", "MORE", -100) }, why = ("your %s Energy Shield becomes Divinity, which only pays for skills"):format(thousands(number(output.EnergyShield))), note = "Divinity comes back at 8% per second." }
	end },
	{ "^Every 4 seconds, Recover [%d%.]+ Life for every [%d%.]+ Life Recovery per second from Regeneration$", function() return nothing("You have no Life Regeneration.") end },
	{ "^Take [%d%.]+%% of Mana Costs you pay for Skills as Physical Damage$", function() return nothing("Your main skill costs no Mana.") end },
	{ "^Skills which require Glory generate ([%d%.]+) Glory every 2 seconds$", function(value) return { text = ("A skill that needs 100 Glory is ready every %d seconds then, even without a fight."):format(round(200 / value)) } end },
	{ "^Skills which require Glory generate 10 Glory every$", words("10 each second: a skill that needs 100 Glory is ready every 10 seconds.") },
	{ "^%-[%d%.]+ seconds to Minion Revival timer when you cast Bunkerbuster$", words("Cast often enough, dead minions are back much sooner than after 8 seconds.") },
	{ "^Minions explode on death, dealing", function(output)
		local life = output.Minion and number(output.Minion.Life) or 0
		if life <= 0 then return nothing("There is no minion in this build.") end
		return { text = ("About %s Physical Damage each time a minion dies, before the enemy's Armour."):format(thousands(life * 0.1)) }
	end },
}

-- Looks a line up in a list of these.
local function find(list, line, output, undead, item)
	for _, entry in ipairs(list) do
		local found = { line:match(entry[1]) }
		if found[1] then
			-- Patterns without a capture give what they matched.
			if not entry[1]:gsub("%%.", ""):find("(", 1, true) then found = { } end
			local count = #found
			found[count + 1], found[count + 2], found[count + 3] = output, undead, item
			return effects.resolve(entry[2](unpack(found, 1, count + 3)))
		end
	end
end

-- ---------------------------------------------------------------- lines the engine reads and then does nothing with

-- It knows the words, but what they ask for is not there: Rage nobody has, a Chill nobody has written into the
-- Config. Such a line changes nothing and would pass for worthless.

-- How strong a Chill the cold damage of the build makes, as the engine works it out (CalcOffence, calcPerform).
local function chillOf(output)
	local rules = data.nonDamagingAilment and data.nonDamagingAilment.Chill
	local best = 0
	for _, hand in ipairs({ output, output.MainHand or { }, output.OffHand or { } }) do
		local threshold = number(hand.chillMinimumThreshold)
		local chance = number(hand.CritChance) / 100
		local cold = number(hand.ColdHitAverage) * (1 - chance) + number(hand.ColdCritAverage) * chance
		if threshold > 0 and cold > threshold then best = math.max(best, cold / threshold * math.max(number(hand.ChillEffectMod), 1)) end
	end
	if not rules or best <= 0 then return 0 end
	return math.max(math.min(math.floor(best), number(output.ChillMax) > 0 and output.ChillMax or rules.max), rules.min)
end

M.silent = {
	{ "^Enemies Chilled by your Hits increase damage taken by Chill Magnitude$", function(output)
		if not playerHits() then return NOT.hits end
		local chill = chillOf(output)
		if chill <= 0 then return nothing("Your hits have too little Cold Damage to Chill this enemy.") end
		return { mods = { onEnemy("DamageTaken", "INC", chill) }, why = ("your hits Chill by %d%%"):format(chill) }
	end },
	{ "^Gain ([%d%.]+)%% of Cold damage as Extra Fire damage per 1%% Chill Magnitude on enemy$", function(value, output)
		if not playerHits() then return NOT.hits end
		local chill = chillOf(output)
		if chill <= 0 then return nothing("Your hits have too little Cold Damage to Chill this enemy.") end
		return { mods = { mod("ColdDamageGainAsFire", "BASE", value * chill) }, why = ("your hits Chill by %d%%"):format(chill) }
	end },
	{ "^Projectiles deal ([%d%.]+)%% increased Damage with Hits for each time they have Pierced$", function(value)
		return not mainSkillIs("Projectile") and nothing("Your main skill has no projectiles.") or { lines = { ("%g%% increased Damage with Hits"):format(value * 2) }, situation = "for the third enemy a projectile goes through", note = "Nothing of it against one that stands alone." }
	end },
	{ "^Projectiles have ([%d%.]+)%% increased Critical Hit chance for each time they have Pierced$", function(value)
		return not mainSkillIs("Projectile") and nothing("Your main skill has no projectiles.") or { lines = { ("%g%% increased Critical Hit Chance"):format(value * 2) }, situation = "for the third enemy a projectile goes through", note = "Nothing of it against one that stands alone." }
	end },
	{ "^%+([%d%.]+) to Level of all Corrupted Spell Skill Gems$", function(value)
		return not mainSkillIs("Spell") and NOT.spell or { lines = { ("+%d to Level of all Spell Skills"):format(value) }, situation = "if the gem of your Spell is Corrupted" }
	end },
	{ "^%+([%d%.]+) to Level of all Corrupted Skill Gems$", function(value) return { lines = { ("+%d to Level of all Skills"):format(value) }, situation = "if your gems are Corrupted" } end },
	{ "^Take ([%d%.]+) Fire Damage when you Ignite an Enemy$", function(value, output)
		local perSecond = hitsIn(output, 1) * math.min(number(output.IgniteChance), 100) / 100
		if perSecond <= 0 then return nothing("You do not Ignite.") end
		return { adds = { life = -value * (1 - number(output.FireResist) / 100) * perSecond }, why = ("a drawback: you Ignite %.1f times per second"):format(perSecond) }
	end },
	{ "^([%d%.]+) Physical Damage taken on Minion Death$", function(value)
		return { text = ("A drawback: %s Damage each time, before your own protection. Dangerous when many minions die at once."):format(thousands(value)) }
	end },
	{ "^Every second, inflicts Critical Weakness on enemies in your Presence", function()
		local more = 10 - tools.criticalWeakness()
		return more <= 0 and nothing(ALREADY) or { mods = { onEnemy("SelfCritChance", "BASE", more) }, situation = "once an enemy has been near you for 10 seconds" }
	end },
	{ "^Enemies you Curse have %-([%d%.]+)%% to Chaos Resistance$", function(value)
		return { mods = { onEnemy("ChaosResist", "BASE", -value) }, situation = "while the enemy is Cursed" }
	end },
	{ "^Soul Eater$", function() return { lines = { "10% increased Skill Speed" }, average = true, estimate = "10 Souls on average, of 50 at most, each for 1% increased Skill Speed" } end },
	{ "^([%d%.]+)%% increased Melee Damage if you've dealt a Projectile Attack Hit in the past eight seconds$", function(value)
		return not mainSkillIs("Melee") and nothing("Your main skill is not a Melee Attack.") or { lines = { value .. "% increased Melee Damage" }, situation = "for 8 seconds after a hit with a Projectile Attack" }
	end },
	{ "^([%d%.]+)%% increased Melee Damage against Heavy Stunned enemies$", function(value)
		return not mainSkillIs("Melee") and nothing("Your main skill is not a Melee Attack.") or { lines = { value .. "% increased Melee Damage" }, situation = "while the enemy is Heavy Stunned" }
	end },
	{ "^Hits against you have ([%d%.]+)%% reduced Critical Hit Chance while you are Chilled$", function(value)
		return { mods = { onEnemy("CritChance", "INC", -value) }, situation = "while you are Chilled" }
	end },
	-- The original reads these two, but no number of it shows them.
	{ "^Minions Revive ([%d%.]+)%% slower$", function(value)
		return { text = ("A drawback: minions that died are back after %.1f seconds instead of %g. It costs nothing as long as they live."):format(effects.REVIVE_TIME / (1 - value / 100), effects.REVIVE_TIME) }
	end },
	{ "^Minions Revive ([%d%.]+)%% faster$", function(value)
		return { text = ("Minions that died are back after %.1f seconds instead of %g."):format(effects.REVIVE_TIME / (1 + value / 100), effects.REVIVE_TIME) }
	end },
}

local silentWords = {
	{ "^Skills from Corrupted Gems have [%d%.]+%% of Mana", "If your gem is Corrupted, you pay half of its cost with Life." },
	{ "^Skills from Corrupted Gems have", "Corrupted Gems cost less while a Flask is in effect." },
	{ "causes Electrocution buildup", "Enemies are Electrocuted sooner: they cannot act for a moment." },
	{ "Contributes to Electrocution Buildup", "Enemies are Electrocuted sooner: they cannot act for a moment." },
	{ "^Warcries Explode Corpses", "Only against groups: a Warcry also damages what stands next to corpses." },
	{ "^Warcry Skills have", "Your Warcries reach further." },
	{ "Magnitude of Abyssal Wasting", "Abyssal Wasting then takes away more of the enemy's Life Regeneration." },
	{ "per duplicate Mage's Legacy", "The same Legacy twice is stronger. Choose the Legacies of your belt with \"Edit text\"." },
	{ "^Everlasting Sacrifice", "Changes what Energy Shield does for you. The calculator does not go into it." },
	{ "effect of Socketed Soul Cores", "Put Soul Cores in to see it: it makes them stronger." },
	{ "effect of Socketed Augment Items", "Put Runes or Soul Cores in to see it: it makes them stronger." },
	{ "effect of Socketed Runes", "Put Runes in to see it: it makes them stronger." },
	{ "^Causes Enemies to Explode", "Only against groups: what dies damages what stands next to it." },
	{ "Block chance against Projectiles", "You Block more arrows and bolts. These numbers only have Block against everything." },
	{ "^Curse Enemies with Enfeeble on Block", "Enfeebled enemies deal less damage, if your skills do not Curse them already." },
	{ "based on their Lowest Resistance", "Helps against enemies that resist one element less than the others." },
	{ "Effect of Chill on you is reversed", "When you are Chilled you get faster and not slower." },
	{ "damage to your Marked targets", "For Companions, against the one enemy you have Marked." },
	{ "Perfect Timing window", "Skills with Perfect Timing are easier to hit." },
	{ "increased Totem Life", "Totems last longer." },
	{ "Totem Placement speed", "Totems stand sooner." },
	{ "apply Recovery Instantly", "When it gets close, your Flask helps at once and not over seconds." },
	{ "^Grants %d additional Skill Slot", "Room for one more skill." },
	{ "^Storm Skills have", "One more Storm at a time than usual." },
	{ "reduced Detonation Time", "Explosions come sooner." },
	{ "fewer enemies to be Surrounded", "Effects for being Surrounded begin with fewer enemies around you." },
	{ "^Maximum amount of Guard", "You can have more Guard if you have much Energy Shield." },
	{ "^Cannot be Heavy Stunned while", "A hit no longer knocks you over while you Sprint." },
	{ "^Can Attack as though using", "You can use Mace skills with empty hands." },
	{ "^You count as on Full Mana while", "Makes the line about Full Mana hold most of the time." },
	{ "^You have no Accuracy Penalty", "You hit far away as well as near." },
	{ "Dodge Roll distance", "A drawback: the second roll in a row is shorter." },
	{ "^Dazes on Hit", "Dazed enemies take 50% more Stun Buildup for 8 seconds." },
	{ "^Arrows Pierce all targets after Forking", "More targets, not more damage to one of them." },
	{ "^You can wield Two%-Handed", "A two-handed weapon and something in the other hand. Put both in to see it." },
	{ "^Banner Skills have", "Only for Banners." },
	{ "^Herald Skills deal", "Only for Heralds. Choose one as main skill to see it." },
	{ "of your Poisons at the same time", "One more Poison at a time. It counts once you Poison." },
	{ "Hazard Critical", "Only for skills that leave a Hazard." },
	{ "to Unarmed Melee", "Only with empty hands." },
	{ "can affect Hexproof", "Your Curses also work on the few enemies that are immune to them." },
	{ "Contributes to Chill Magnitude", "Your hits slow the enemy more under that condition." },
	{ "^Enemies have an Accuracy Penalty", "Enemies far away miss you more often." },
	{ "^Curse Skills have", "You Curse faster." },
	{ "^Curses have no Activation Delay", "Your Curses work at once." },
	{ "Effect of your Mark Skills", "Your Marks are stronger. It counts once there is one in your build." },
	{ "^Corrupted Blood cannot be inflicted", "You are immune to Corrupted Blood, which makes damage worse." },
	{ "^Bear Skills Convert", "Only for skills of the Bear." },
	{ "^Sword Skills Convert", "Only for Sword skills." },
	{ "to Thorns Critical Hit Chance", "Your Thorns damage crits. Choose Thorns as main skill to see it." },
	{ "^Right ring slot", "Only in the right ring slot, and only against groups." },
	{ "Magnitude of Ignite inflicted with this weapon", "It counts once attacks with this weapon Ignite." },
	{ "Stun Threshold$", "You are harder to Stun." },
}

-- "Per Rage", "per Power Charge": with the most of them the build can have, or with what follows from it. The third
-- value says how to put it; with `sure` it is no situation but what the build does anyway.
local MOST = {
	RageEffect = { "Rage", function() return math.max(tools.most("MaximumRage"), 30) end },
	Rage = { "Rage", function() return math.max(tools.most("MaximumRage"), 30) end },
	PowerCharge = { "Power Charges", function(output) return number(output.PowerChargesMax) end },
	FrenzyCharge = { "Frenzy Charges", function(output) return number(output.FrenzyChargesMax) end },
	EnduranceCharge = { "Endurance Charges", function(output) return number(output.EnduranceChargesMax) end },
	ManaSpentRecently = { "Mana", function(output) return number(output.ManaPerSecondCost) * 4 end, "your main skill costs %d Mana in 4 seconds", sure = true },
	NonInstantSpellCastRecently = { "Spells", function() return 2 end, "with %d different Spells in turn" },
	EnemyPresenceSeconds = { "seconds", function() return 20 end, "after %d seconds next to the enemy" },
}
function M.most(mods, output)
	local out, known, count = { }, nil, 0
	for _, one in ipairs(mods) do
		local copy = copyTable(one)
		tools.walk(copy, function(owner, index)
			local tag = owner[index]
			local entry = tag.type == "Multiplier" and MOST[tag.var or ""]
			if entry and type(owner.value) == "number" then
				count, known = entry[2](output), entry
				local times = math.floor(count / (tag.div or 1))
				owner.value = owner.value * math.min(times, tag.limit or times)
				table.remove(owner, index)
			end
		end)
		out[#out + 1] = copy
	end
	if not known or count < 1 then return nil end
	local how = (known[3] or "with %d " .. known[1] .. ", the most you can have"):format(count)
	return effects.resolve({ mods = out, why = how, situation = not known.sure and how or nil })
end

-- What a line asks for that is not there. Nothing if it has all it needs.
local FULFILLED = { Effective = true, Combat = true, Buffed = true }
local function spaced(name) return (tostring(name):gsub("(%l)(%u)", "%1 %2"):gsub("^Have ", "")) end
local typeNames
local function typeName(value)
	if not typeNames then
		typeNames = { }
		for name, number_ in pairs(SkillType) do typeNames[number_] = typeNames[number_] or name end
	end
	return spaced(typeNames[value] or "other")
end
function M.waits(mods)
	local env = build.calcsTab.mainEnv
	if not env or not env.player then return nil end
	local _, skill = tools.mainSkill()
	local reason
	for _, one in ipairs(mods) do
		local missing
		tools.walk(one, function(owner, index, onEnemy_)
			local tag = owner[index]
			local store = onEnemy_ and env.enemyDB or env.modDB
			if (tag.type == "Condition" or tag.type == "ActorCondition") and tag.var and not tag.neg and not FULFILLED[tag.var] and not tag.var:find("{") then
				if not store:GetCondition(tag.var) and not (skill and skill.skillCfg and skill.skillCfg.skillCond and skill.skillCfg.skillCond[tag.var]) then
					missing = onEnemy_ and ("Counts only while the enemy is " .. spaced(tag.var) .. ", which it is not in these numbers.") or ("Counts only with \"" .. spaced(tag.var) .. "\", which is not the case in these numbers.")
				end
			elseif tag.type == "Multiplier" and tag.var and store:GetMultiplier(tag.var) == 0 then
				missing = "Counts for each " .. spaced(tag.var) .. ", and these numbers have none."
			elseif tag.type == "SkillType" and tag.skillType and not tag.neg and skill and skill.skillTypes and not skill.skillTypes[tag.skillType] then
				missing = "Only for " .. typeName(tag.skillType) .. " skills, which your main skill is not."
			end
		end)
		if not missing then return nil end
		reason = reason or missing
	end
	return reason
end

-- A line the engine reads and that changes nothing: what it is worth after all, or words for it.
function M.explain(line, mods, output, undead, item)
	local made = find(M.silent, line, output, undead, item) or M.most(mods, output)
	if made then return made end
	for _, entry in ipairs(silentWords) do if line:find(entry[1]) then return { words = entry[2] } end end
	local reason = M.waits(mods)
	return reason and { waits = reason } or nil
end

-- Words for the rest: rules of the game that no number fits. The first one that matches counts, so what is
-- special stands above what is general. The last value says that a line is only a part of another one.
for _, entry in ipairs({
	{ "^Used when ", "It goes off by itself then.", true },
	{ "increased Archon Buff duration$", "Your Archon Buffs last longer, if a skill or a passive gives you one." },
	{ "^Incubating a new Modifier on drop$", "A placeholder: the item you find has another modifier here. Choose it with \"Edit text\"." },
	{ "^Effect is not removed when", "It goes on although you are full already.", true },
	{ "Chance to gain a charge when you kill", "It is ready again sooner against groups." },
	{ "^Energy Shield Recharge starts on use", "Your Energy Shield starts to come back at once." },
	{ "^Cannot be Used manually", "Belongs to the line about Perfect Timing.", true },
	{ "Perfect Timing window", "Skills with Perfect Timing are easier to hit." },
	{ "^No Mana Recovery", "It gives no Mana.", true },
	{ "^Requires no charge to use", "You can use it at any time, but it only does as much as it has charges.", true },
	{ "^Cannot be used more than once per second", "At most once a second, however many charges it has.", true },
	{ "^Gains %([%d%-]+%) Charges when you use a skill per", "Skills that cost Life fill it up." },
	{ "^Mana Recovery from Flasks can Overflow", "Your Mana can go up to half again of its maximum." },
	{ "^Lose 50%% of current Runic Ward", "Turns half of your Runic Ward into twice as much Guard for 10 seconds. Runic Ward is not in these numbers." },
	{ "^until you take no Damage to Life", "Belongs to the line above it.", true },
	{ "^the enemy's Power for 20 seconds", "Belongs to the line above it.", true },
	{ "^Fully Broken Armour$", "Belongs to the line above it.", true },
	{ "^Enemies that stay within 2 metres", "Belongs to the line above it.", true },
	{ "^20%% chance when you spawn a Remnant", "A Power Charge now and then. Charges do nothing by themselves, they pay for skills that use them." },
	{ "^Sacrifice 20%% of Mana and they", "Belongs to the line above it.", true },
	{ "^Lose 1 Daresso's Dance", "Belongs to the line about Daresso's Dance.", true },
	{ "^Lose 1 Endurance Charge when", "Belongs to the line above it.", true },
	{ "^Gain 3 Leviathan Scales", "Fills up the Leviathan Scales of the line above it at once.", true },
	{ "^Gain 1 Crushing Pressure", "Belongs to the line below it: after 4 seconds of standing still there is enough for 3 seconds of moving.", true },
	{ "^Other Modifiers to Movement Speed", "Belongs to the line above it.", true },
	{ "^%(60%-70%)%% less Life Flask Recovery", "Counted in the line about Life Flasks.", true },
	{ "^Cannot use Life Flasks", "Belongs to the line about Life Flasks: it works by itself.", true },
	{ "^Recovery from Life Flasks cannot", "Belongs to the line about Life Flasks.", true },
	{ "^Recovery from your Life Flasks cannot", "Belongs to the line about Life Flasks.", true },
	{ "^Gain 1 Entropic Wasting", "Counted in the line about the Chaos Damage of Entropic Wasting.", true },
	{ "^Has 4 Augment Sockets", "Room for four Runes or Soul Cores. Put them in to see what they do.", true },
	{ "^Ambushing Hits with this Weapon inflict Corrupted Blood", "It makes the enemy lose double the Life until it is used up: the hit that breaks Stealth counts for more." },
	{ "^Hits which inflict Wind Blades on Unique", "Twice as many Wind Blades on a boss." },
	{ "Charge", "Charges do nothing by themselves, they pay for skills that use them. This gives you more of those." },
	{ "Glory", "Skills that need Glory are ready sooner." },
	{ "Energy Generation is doubled", "Meta Skills set off their skills twice as often." },
	{ "^Gain 1 Reaper's Touch", "Each one kills a normal or magic enemy with a single hit. It does nothing against rare ones and bosses." },
	{ "^Gain 1 Tailwind", "Each Tailwind gives 2% increased Skill Speed, 10% increased Evasion Rating and 1% increased Movement Speed, 10 at most." },
	{ "Magnitude of Chill", "A drawback: such hits slow you down." },
	{ "^You cannot be %a+ for 6 seconds", "It can happen to you once every 6 seconds at most." },
	{ "Curses you inflict are reflected", "A drawback: you suffer from your own Curses." },
	{ "^Curses you inflict spread", "Only against groups." },
	{ "Duration of Curses on you", "Curses on you are gone in half the time." },
	{ "^Inflicts a random Curse on you", "A drawback, as long as your Totems die." },
	{ "Blinded by you cannot inflict", "Enemies you have Blinded cannot Ignite, Poison or make you Bleed." },
	{ "Pacified", "Such an enemy deals no damage at all for as long as it is Pinned, about 3 seconds." },
	{ "^Cannot be Light Stunned", "You are not interrupted then." },
	{ "Stun Threshold is Doubled", "You are much harder to Stun while your Shield is up." },
	{ "^Flammability cannot be inflicted", "You cannot be Ignited." },
	{ "unaffected by Slows", "Nothing slows you down while you Sprint." },
	{ "^Dodge Roll passes through", "You cannot be surrounded." },
	{ "^Divine Flight", "Changes how you move. What it does exactly is not written down." },
	{ "^No Movement Speed Penalty from", "You move at full speed with your Shield up." },
	{ "^Your Armour cannot be Broken", "Enemies cannot take your Armour away." },
	{ "^Hits against you Break Armour", "A drawback that makes the line about Missing Armour work." },
	{ "^Break your Armour equal", "Makes the line about Missing Armour work." },
	{ "^Energy Shield Recharge starts when you use a Mana", "Your Energy Shield comes back without the wait of 4 seconds, each time you use a Mana Flask." },
	{ "^Energy Shield Recharge is not interrupted", "Once it has started, it goes on for 4 seconds even if you are hit." },
	{ "Energy Shield Recharge to start when you Kill", "In groups your Energy Shield starts to come back every few kills." },
	{ "^Moving while Bleeding", "Bleeding then hurts you half as much while you move." },
	{ "be inflicted with Bleeding when Hit", "A drawback, worse while you move." },
	{ "chance to be Poisoned", "A drawback." },
	{ "^Losing Life causes you to gain", "A drawback: Corrupted Blood makes you lose more Life with the next hits, until half of your Life is reached and the good part begins." },
	{ "additional Life Loss from Corrupted Blood", "Makes the drawback above it smaller." },
	{ "^Life Recovery from Flasks is instant", "Your Life Flask helps at once and not over 3 seconds." },
	{ "^Life Recovery other than Flasks cannot", "A drawback: Leech and regeneration stop at Low Life." },
	{ "^Mana Recovery other than Regeneration", "A drawback: Leech, Recoup and Flasks give you no Mana." },
	{ "Recoup", "What you Recoup comes back faster, not more of it." },
	{ "^Flasks do not recover Life", "A drawback: you need another way to get your Life back." },
	{ "^On%-Kill Effects happen twice", "Doubles everything you gain per enemy killed." },
	{ "either slot", "Two Life Flasks or two Mana Flasks at the same time." },
	{ "Charms? ", "About charms, which are not measured." },
	{ "Divinity", "Divinity pays for your skills instead of Mana. It comes back at 8% per second." },
	{ "set a Mana Flask", "Belongs to the line below it.", true },
	{ "^Regenerate 0%.33 Life", "Some Life back while your hits use up Corrupted Blood." },
	{ "^Insufficient Mana", "You can go on attacking without Mana." },
	{ "Shatter", "No corpses, and an explosion of ice if your skills use that." },
	{ "Knock", "Keeps enemies away from you." },
	{ "^Trigger", "Casts the skill of this item for you." },
	{ "Slow Magnitude", "Enemies are slower under everything that slows them." },
	{ "Freeze Buildup", "Enemies are Frozen sooner." },
	{ "^Freeze you inflict can be Consumed", "One more skill can make use of the same Freeze." },
	{ "^Freezes targets with Opening", "The first hit on an enemy with nearly full Life Freezes it." },
	{ "^Heavy Stuns targets with Opening", "The first hit on an enemy with nearly full Life Heavy Stuns it, even a boss." },
	{ "Daze", "Dazed enemies take 50% more Stun Buildup for 8 seconds." },
	{ "Jagged Ground", "Slows enemies by 40%." },
	{ "count as on Full Life", "Effects for enemies on Full Life then work on this one again and again." },
	{ "^Hits with this Weapon always Ignite", "The first hit on an enemy Ignites it." },
	{ "Parried", "Keeps Parried on the enemy for longer. It makes Attacks deal 50% more Damage." },
	{ "Ignites inflicted with this Weapon Spread", "Only against groups: the Ignite goes on to others that stay close." },
	{ "^Modifiers which make Ignite deal", "Only against groups." },
	{ "reduced Projectile Range", "A drawback: you have to be closer." },
	{ "^Spells fire Projectiles in a circle", "A drawback against a single enemy: only some of them fly towards it." },
	{ "^Repeatable Attacks with this Bow", "With the enemy far enough away, each attack comes three times. The calculator has no words for that." },
	{ "Limit", "One more at a time than usual." },
	{ "^Place up to your Totem Limit", "All Totems stand at once." },
	{ "Reservation Efficiency", "Such skills take less Spirit." },
	{ "Bells ", "Your Bells last longer." },
	{ "Overload a bolt", "The crossbow skills you are not using load up by themselves." },
	{ "load a bolt into all Crossbow", "You reload less often against groups." },
	{ "to not consume the last bolt", "You never reload, as long as your Life can pay for it." },
	{ "^Each Arrow fired is", "Each arrow is special in a random way. What each kind does is not written down." },
	{ "additional Arrows", "More arrows as long as a minion is there to pay for them." },
	{ "are Pinning", "These attacks hold enemies in place." },
	{ "Benefits granted by", "Your Attacks then gain what that skill gives to Spells. It has to be in your build." },
	{ "Infusion", "One more at a time, so you can save up for bosses." },
	{ "^Ancestral Boost has", "Makes the line about Ancestrally Boosted Fire Spells stronger." },
	{ "Overgrown", "Every few casts a Plant skill comes in its strong form." },
	{ "not destroy Corpses", "Corpse skills find a corpse more often." },
	{ "^Consume a Corpse in your Presence", "Sets off the lines below it." },
	{ "Agility", "You move as fast as in a Sprint for 6 metres after each leap." },
	{ "double Power", "Effects that count the Power of enemies, such as Warcries, count double." },
	{ "Runefather's Challenge", "Raises the Power of the enemy by 5 for effects that count it." },
	{ "Runic Plate", "More Thorns damage for each Runic Plate you have." },
	{ "chance to not count that Attack", "Warcries empower more of your attacks." },
	{ "^Rallies for", "Allies and minions near you deal that much more Attack damage." },
	{ "Party Member", "Only in a party." },
	{ "Bloodstone Lance", "Bloodstone Lances stay in the enemy. What they deal is not written down." },
	{ "Thorns can Retaliate against all Hits", "Your Thorns damage also answers spells and arrows." },
	{ "Ignore Strength Requirements", "You can hold a weapon you are not strong enough for." },
	{ "^Reveal Weaknesses", "Makes the other lines about an Open Weakness work." },
	{ "Wildwood Empowerment", "Each charm you wear gives a bonus. The game shows it at the charm." },
	{ "Companions", "Room for more Companions at the same time." },
	{ "random Linked Minion gains", "One minion becomes as strong as a Rare monster for a minute. Nothing of it against a boss that stands alone." },
	{ "Raise Zombie does not Consume", "You can raise Zombies at any time." },
	{ "Raised Zombies are always", "All your Zombies are the strong kind." },
	{ "Raised Zombies have infinite", "Your Zombies stay until they are killed." },
	{ "^Shade duration", "Your Shades stay until they are killed." },
	{ "^Shades cannot be damaged", "Your Shades stay. You have to go without a helmet for it." },
	{ "^Ice Crystals have", "Ice Crystals break sooner or later, depending on your Cold Resistance." },
	{ "^Grants Skill", "A skill of its own. This release of the calculator does not know it." },
}) do
	effects.remarks[#effects.remarks + 1] = entry
end

function M.translate(line, output, undead, item) return find(M.lines, line, output, undead, item) end

-- Puts something on top of a result.
local ADDS = { life = "LifeRegenRecovery", mana = "ManaRegenRecovery", shield = "EnergyShieldRegenRecovery", pool = "TotalEHP" }
function M.put(output, adds)
	if not next(adds) then return output end
	local copy = { }
	for key, value in pairs(output) do copy[key] = value end
	for key, amount in pairs(adds) do
		if ADDS[key] then copy[ADDS[key]] = number(copy[ADDS[key]]) + amount end
	end
	if adds.damage then
		local whole = false
		for _, stat in ipairs({ "ArmyBestDPS", "ArmyDPS", "ComboDPS" }) do
			if number(copy[stat]) > 0 then copy[stat], whole = copy[stat] + adds.damage, true end
		end
		if number(copy.CombinedDPS) > 0 then copy.CombinedDPS = copy.CombinedDPS + adds.damage end
		if tools.showsAverage() and not whole then
			-- The sheet shows what one use of this main skill deals, so there is no damage per second to add to.
			copy.AddedDPS = number(copy.AddedDPS) + adds.damage
		elseif not whole then
			copy.TotalDPS = number(copy.TotalDPS) + adds.damage
		end
	end
	return copy
end

return M
