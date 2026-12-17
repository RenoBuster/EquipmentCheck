-- Effects that hand out something from a list by chance: modifiers of slain monsters, shrines.
--
-- Each entry is measured alone in the open build. Then the draws are played through many times, because
-- what one gets differs from fight to fight. Entries of the list without a number for the player count as
-- nothing, which makes the result too low. Multiplying the single gains makes it too high: compared with whole
-- sets of modifiers calculated together by 0 to 8% for up to twelve monsters.
local M = { }

-- poe2db.tw, Headhunter, "Monster Mods /73", read on 17 December 2026. 73 modifiers can be taken over. For
-- these the page gives what one gets; the others (auras, beacons, ground effects, "Enraging", "Hungering"
-- and so on) are named without a number. How often each one occurs is not known: all count the same.
-- Poe2db, Monster Modifiers: "Rare Monsters have up to 4 by default."
M.monster = {
	size = 73, each = 4, counts = { 1, 3, 6, 12 },
	list = {
		{ "of the Inferno", "Gain 40% of Damage as Extra Fire Damage" },
		{ "of Frostbite", "Gain 40% of Damage as Extra Cold Damage" },
		{ "of Thunder", "Gain 40% of Damage as Extra Lightning Damage" },
		{ "of Armageddon", "Gain 40% of Damage as Extra Chaos Damage" },
		{ "of Fleeting", "30% increased Movement Speed", "30% increased Attack and Cast Speed" },
		{ "of Incision", "300% increased Critical Hit Chance" },
		{ "of the Brawler", "100% increased Stun Buildup" },
		{ "of Venom", "100% chance to Poison on Hit" },
		{ "of Bloodletting", "100% chance to inflict Bleeding on Hit" },
		{ "of Stone Skin", "Cannot be Stunned" },
		{ "of Stone Skin", "250% increased Stun Threshold" },
		{ "of the Volcano", "+10% to Maximum Fire Resistance", "+50% to Fire Resistance" },
		{ "of the Ice", "+10% to Maximum Cold Resistance", "+50% to Cold Resistance" },
		{ "of the Tempest", "+10% to Maximum Lightning Resistance", "+50% to Lightning Resistance" },
		{ "of Exile", "+50% to Chaos Resistance" },
		{ "of Precision", "200% increased Accuracy Rating" },
		{ "of the Hydra", "Regenerate 2% of maximum Life per second" },
		{ "of Splintering", "Skills fire 4 additional Projectiles" },
		{ "of Giants", "100% more Area of Effect" },
		{ "of Ignition", "Hits always Ignite" },
		{ "of Freezing", "All Damage from Hits Contributes to Chill Magnitude" },
		{ "of Shocking", "Hits always Shock", "All Damage from Hits Contributes to Shock Chance" },
		{ "of Freedom", "50% less Slowing Potency of Debuffs on You" },
		{ "of Obstruction", "Hits against you have 80% reduced Critical Damage Bonus" },
	},
}

-- poe2db.tw, Shrine, read on 17 December 2026: the buffs that deal no damage themselves. Which of them the
-- item can give is not written down anywhere; this list is our reading of "non-damaging".
M.shrine = {
	size = 10, each = 2, counts = { 1 },
	list = {
		{ "Brutal", "50% increased Damage" },
		{ "Massive", "40% increased maximum Life", "40% increased Area of Effect" },
		{ "Armour, Evasion and Energy Shield", "100% increased Armour", "100% increased Evasion Rating", "100% increased maximum Energy Shield" },
		{ "Resistances", "+50% to all Elemental Resistances", "+10% to all maximum Resistances" },
		{ "Skill Speed", "40% increased Movement Speed", "60% increased Skill Speed" },
		{ "Action Speed", "80% increased Projectile Speed", "50% increased Action Speed" },
		{ "Critical Hits", "Your Hits are always Critical Hits" },
		{ "Recovery", "Regenerate 10% of maximum Mana per second", "Regenerate 6.67% of maximum Life per second" },
		-- Greed and the one that repeats skills: no number the calculator could use.
	},
}

-- A generator of its own, so that the same build always gives the same answer and the engine's random
-- numbers are left alone.
local function dice(seed)
	local state = seed
	return function(sides)
		state = (state * 16807) % 2147483647
		return state % sides + 1
	end
end

-- Plays `rounds` fights with `count` draws of `pool.each` different entries. `gains[i]` holds what entry i
-- multiplies damage and survivability by. The same entry from two monsters counts once; whether it would
-- stack is not known. Returns average, the bad and the good end (one in ten) as percentages.
function M.play(pool, gains, count, rounds)
	local roll, results = dice(20261217), { damage = { }, survival = { } }
	rounds = rounds or 2000
	for round = 1, rounds do
		local have, damage, survival = { }, 1, 1
		for _ = 1, count do
			local drawn, number = { }, 0
			while number < math.min(pool.each, pool.size) do
				local entry = roll(pool.size)
				if not drawn[entry] then
					drawn[entry], number = true, number + 1
					if gains[entry] and not have[entry] then
						have[entry] = true
						damage, survival = damage * gains[entry].damage, survival * gains[entry].survival
					end
				end
			end
		end
		results.damage[round], results.survival[round] = damage, survival
	end
	local function describe(list)
		table.sort(list)
		local sum = 0
		for _, value in ipairs(list) do sum = sum + value end
		local percent = function(value) return (value - 1) * 100 end
		return { average = percent(sum / rounds), low = percent(list[math.max(math.floor(rounds * 0.1), 1)]), high = percent(list[math.ceil(rounds * 0.9)]) }
	end
	return { count = count, damage = describe(results.damage), survival = describe(results.survival) }
end

return M
