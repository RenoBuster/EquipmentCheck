-- Unique items for the plugin: what one is worth as a whole, and which ones there are to choose from.
--
-- Path of Building leaves many lines of unique items out of its numbers. unique_effects.lua and unique_estimates.lua
-- say what those lines do in this build. The web version measures every line on its own and shows it. The plugin only
-- needs the sum, for hundreds of items, so here all lines go in at once: two to three calculations per item.
--
-- Three kinds of result, never mixed up:
--   sure      Path of Building plus what follows from the build alone
--   guess     plus what also depends on the fight, see FIGHT in unique_estimates.lua
--   open      lines that are in neither number: luck, situations, rules, unknown wordings
local api = require("api.init")
local effects = require("unique_effects")
local estimates = require("unique_estimates")

local M = { }
local PARTS = { "implicitModLines", "explicitModLines" }

function M.isUnique(item) return item.rarity == "UNIQUE" or item.rarity == "RELIC" end

-- "(20-40)% increased ..." with the number that was rolled, or the middle.
local function rolledLine(modLine)
	local line = modLine.line
	if line:find("%(%-?[%d%.]+%-%-?[%d%.]+%)") then line = itemLib.applyRange(line, modLine.range or main.defaultItemAffixQuality or 0.5, modLine.valueScalar) end
	return (line:gsub("\n", " "))
end

-- A condition that Path of Building offers as a choice in its Config tab is a situation: it depends on the fight.
local options
local function readOptions()
	if options then return options end
	options = { own = { }, enemy = { }, counters = { } }
	local function note(list, names, varData)
		for _, name in ipairs(type(names) == "table" and names or names and { names } or { }) do list[name] = list[name] or varData.var end
	end
	for _, varData in ipairs(LoadModule("Modules/ConfigOptions")) do
		if varData.var and type(varData.label) == "string" then
			local onEnemy = varData.var:match("^conditionEnemy(%a+)$")
			if onEnemy then note(options.enemy, onEnemy, varData) else note(options.own, varData.var:match("^condition(%a+)$"), varData) end
			if varData.type == "check" or varData.var:match("^condition") then
				note(options.own, varData.ifCond, varData)
				note(options.enemy, varData.ifEnemyCond, varData)
			else
				note(options.counters, varData.ifMult, varData)
				note(options.counters, varData.ifEnemyMult, varData)
			end
		end
	end
	return options
end

local function optionOf(tag, onEnemy)
	if tag.type ~= "Condition" and tag.type ~= "ActorCondition" or not tag.var then return nil end
	return readOptions()[onEnemy and "enemy" or "own"][tag.var]
end
local function isSituation(tag, onEnemy) return optionOf(tag, onEnemy) ~= nil end

-- Lines the engine reads and then never uses, because it waits for values in its Config tab that follow from the build.
-- It looks as if they were counted, so nobody notices. The result is put in on top of what the line has already.
local function number(value) return type(value) == "number" and value == value and value or 0 end

-- Every hit with enough Cold damage Chills for 8 seconds. How strongly follows from the damage, as in CalcOffence: between
-- the least and the most a Chill can do (30 and 50% in 0.26). Nothing if it is set by hand, then the engine counts it.
local function chillOfHits(output)
	if number(output.CurrentChill) > 0 then return 0 end
	local facts = data.nonDamagingAilment.Chill
	local most = build.calcsTab.mainEnv.modDB:Override(nil, "ChillMax") or facts.max
	local strength = 0
	-- Attacks have their numbers for each hand
	for _, hit in ipairs({ output, type(output.MainHand) == "table" and output.MainHand or { }, type(output.OffHand) == "table" and output.OffHand or { } }) do
		local threshold, crit = number(hit.chillMinimumThreshold), number(output.CritChance) / 100
		if threshold > 0 and number(hit.ChillChance) > 0 then
			local cold = number(hit.ColdHitAverage) * (1 - crit) + number(hit.ColdCritAverage) * crit
			local now = math.max(facts.min, math.min(math.floor(cold / threshold * number(hit.ChillEffectMod)), most))
			strength = math.max(strength, now * math.min(number(hit.ChillChance) / 100, 1))
		end
	end
	return strength
end

local function onEnemy(name, kind, value)
	return modLib.createMod("EnemyModifier", "LIST", { mod = modLib.createMod(name, kind, value, "Unique") }, "Unique")
end

local SILENT = {
	-- Asphyxia's Wrath. A Deadeye with Ice Shot lives off this line.
	{ "^Enemies Chilled by your Hits .*[Dd]amage [Tt]aken", function(output)
		local chill = chillOfHits(output)
		return chill > 0 and { onEnemy("DamageTaken", "INC", chill) } or nil
	end },
	-- Heatshiver
	{ "per %d+%% Chill Magnitude on enemy$", function(output)
		local chill = chillOfHits(output)
		return chill > 0 and { onEnemy("Multiplier:ChillEffect", "BASE", chill) } or nil
	end },
	-- Darkness Enthroned and others. Nobody knows which part of the rune's line in the game comes from it.
	{ "effect of Socketed", function() end },
}
-- The modifiers to add, and whether the line is one of these.
local function silent(line, output)
	for _, entry in ipairs(SILENT) do
		if line:find(entry[1]) then return entry[2](output), true end
	end
end

local function eachLine(item, visit)
	local index = 0
	for _, part in ipairs(PARTS) do
		for _, modLine in ipairs(item[part] or { }) do
			if item:CheckModLineVariant(modLine) then
				index = index + 1
				visit(index, modLine)
			end
		end
	end
end

-- The item with other modifiers on some of its lines.
local function variant(item, raw, change)
	local copy = new("Item"):Item(raw)
	copy.id = item.id
	copy:BuildModList()
	eachLine(copy, function(index, modLine)
		if change[index] then modLine.modList, modLine.extra, modLine.range = change[index], nil, nil end
	end)
	copy:BuildModList()
	return copy
end

local function addUp(sums, adds)
	for key, amount in pairs(adds or { }) do sums[key] = (sums[key] or 0) + amount end
	return sums
end

-- "... for each type of Elemental Ailment on Enemy": a number the engine asks for in its Config tab, and zero until then.
local countsNothing
function countsNothing(mod)
	for _, tag in ipairs(mod) do
		if tag.type == "Multiplier" and readOptions().counters[tag.var or ""] then
			local env = build.calcsTab.mainEnv
			if number((tag.actor == "enemy" and env.enemyDB or env.modDB):GetMultiplier(tag.var)) == 0 then return true end
		end
	end
	return type(mod.value) == "table" and type(mod.value.mod) == "table" and countsNothing(mod.value.mod) or false
end

-- What a line the engine knows is worth if its conditions hold for a part of the time only. Nothing if all of it counts as it is.
local function shared(modLine, line, alternating, full)
	local turns = effects.takesTurns(line, alternating)
	local now, part, waits = { }, false, false
	for _, mod in ipairs(modLine.modList or { }) do
		local share, open = turns and 0.5 or 1, false
		for _, asked in ipairs(effects.situations(mod, isSituation)) do
			local portion = effects.share(asked.tag, asked.onEnemy, full)
			if build.configTab.input[optionOf(asked.tag, asked.onEnemy)] then
				-- Switched on already: it counts.
			elseif portion then
				share = share * portion
			elseif not asked.tag.neg then
				open = true
			end
		end
		local free = effects.released(mod, isSituation)
		if turns then free = effects.global(free == mod and copyTable(mod) or free) end
		part, waits = part or share < 1, waits or open or countsNothing(mod)
		if not open then for _, scaled in ipairs((effects.scaled({ free }, share))) do now[#now + 1] = scaled end end
	end
	return part and now or nil, waits
end

-- Puts a unique item into a slot. `calc` is the what-if calculator.
-- Returns the result that is sure, the one with estimates (the same table if there are none), and the open lines.
function M.measure(calc, slotName, item)
	local function outputOf(one) return calc({ repSlotName = slotName, repItem = one }) end
	local full = outputOf(item)
	if not M.isUnique(item) then return full, full, { } end

	local raw, undead = item:BuildRaw(), api.undeadMinions()
	local sure, guess, sureAdds, guessAdds, open = { }, { }, { }, { }, { }
	local before, alternating, averaged = nil, false, false
	eachLine(variant(item, raw, { }), function(index, modLine)
		local line = modLine.line:gsub("\n", " ")
		local rolled = rolledLine(modLine)
		if modLine.extra then
			local made = effects.translate(rolled, before, full, undead) or estimates.translate(rolled, full, undead, item)
			if not made then
				local _, partOf = effects.remark(line)
				if not partOf then open[#open + 1] = rolled end
			elseif made.nothing then
				-- Known, and worth nothing in this build.
			elseif made.text or made.pool or made.situation then
				open[#open + 1] = rolled
			else
				local share = made.share or 1
				averaged = averaged or made.average or share < 1
				local put = made.mods and effects.scaled(made.mods, share) or nil
				if made.estimate then
					guess[index] = put
					addUp(guessAdds, made.adds)
				else
					sure[index] = put
					addUp(sureAdds, made.adds)
				end
			end
		elseif #(modLine.modList or { }) > 0 then
			local now, waits = shared(modLine, line, alternating, full)
			if now then sure[index], averaged = now, true end
			local more, known = silent(line, full)
			waits = waits or known and not more
			if more then
				sure[index] = sure[index] or copyTable(modLine.modList)
				for _, mod in ipairs(more) do table.insert(sure[index], mod) end
			end
			if waits then open[#open + 1] = rolled end
		end
		before = line
		alternating = line:match("^Alternating every") and true or alternating and effects.takesTurns(line, true)
	end)

	local function result(change, adds)
		-- "50% chance to Avoid Death" counts as one more hit survived. Path of Building measures against the hits of a boss, and
		-- one of those can be five times what a low character has in all. Twice as much is the most we believe.
		if adds.pool then adds.pool = math.min(adds.pool, tonumber(full.TotalEHP) or 0) end
		local output = estimates.put(next(change) and outputOf(variant(item, raw, change)) or full, adds)
		-- Protection for a part of the time does not change the hardest hit: in the other part it is as hard as before.
		if averaged and output ~= full then output.ArmyElementalMaximumHitTaken = full.ArmyElementalMaximumHitTaken end
		return output
	end
	local certain = result(sure, sureAdds)
	if not next(guess) and not next(guessAdds) then return certain, certain, open end
	for index, put in pairs(sure) do guess[index] = put end
	return certain, result(guess, addUp(guessAdds, sureAdds)), open
end

-- A new weapon does not have to cost the Sceptre: it can go into the other hand, in place of the Focus or shield. Many
-- minion builds hold a mace and a Sceptre like that. `run` gets a calculator for the character with the Sceptre over there.
-- Items bring skills along, and the engine makes a group for each: they are put back in their old order afterwards.
-- It also switches skills off for a weapon set that cannot use them, and never on again: that is put back as well.
M.OTHER_HAND = "Weapon 1 + Sceptre"
function M.canSwitchHands()
	local tab = build.itemsTab
	local main, other = tab.slots["Weapon 1"], tab.slots["Weapon 2"]
	local sceptre = main and tab.items[main.selItemId]
	return other and sceptre and sceptre.type == "Sceptre" and sceptre or nil
end
function M.withOtherHand(run)
	local sceptre = M.canSwitchHands()
	if not sceptre then return false, "no Sceptre in the main hand" end
	local other = build.itemsTab.slots["Weapon 2"]
	local list, main, before = build.skillsTab.socketGroupList, build.mainSocketGroup, other.selItemId
	local groups, sets = { unpack(list) }, { }
	for index, group in ipairs(groups) do sets[index] = { group.set1, group.set2, group.set3 } end
	other:SetSelItemId(sceptre.id)
	api.recalc()
	local ok, result = pcall(run)
	other:SetSelItemId(before or 0)
	for index = #list, 1, -1 do list[index] = nil end
	for index, group in ipairs(groups) do
		list[index] = group
		group.set1, group.set2, group.set3 = sets[index][1], sets[index][2], sets[index][3]
	end
	build.mainSocketGroup = main
	api.recalc()
	return ok, result
end

-- Every unique the character could wear, with average rolls: { name, base, level, text, slots }.
local SLOTS = { "Weapon 1", "Weapon 2", "Helmet", "Amulet", "Body Armour", "Ring 1", "Ring 2", "Gloves", "Belt", "Boots" }
api.register("plugin.uniques", function(params)
	api.requireBuild()
	local tab, level = build.itemsTab, tonumber(params.level) or build.characterLevel
	local out, switch = { }, M.canSwitchHands()
	for _, item in pairs(main.uniqueDB.list) do
		local needs = item.requirements and item.requirements.level or 0
		-- "No longer obtainable", and prizes of old races.
		local gone = tostring(item.source or ""):find("No longer", 1, true) or item.base and item.base.tags and item.base.tags.demigods
		if item.base and needs <= level and not gone and M.isUnique(item) then
			local slots = { }
			for _, name in ipairs(SLOTS) do
				if tab.slots[name] and tab:IsItemValidForSlot(item, name) then slots[#slots + 1] = name end
			end
			if switch and slots[1] == "Weapon 1" and item.base.tags and item.base.tags.onehand and item.type ~= "Sceptre" then slots[#slots + 1] = M.OTHER_HAND end
			if #slots > 0 then out[#out + 1] = { name = item.title, base = item.baseName, level = needs, text = item:BuildRaw(), slots = slots } end
		end
	end
	table.sort(out, function(a, b) return a.name < b.name end)
	return { list = api.array(out) }
end)

return M
