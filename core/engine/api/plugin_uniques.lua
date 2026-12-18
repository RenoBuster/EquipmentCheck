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
	options = { own = { }, enemy = { } }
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

local function number(value) return type(value) == "number" and value == value and value or 0 end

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

-- The item with other modifiers on some of its lines, or without a line (false).
local function variant(item, raw, change)
	local copy = new("Item"):Item(raw)
	copy.id = item.id
	copy:BuildModList()
	eachLine(copy, function(index, modLine)
		if change[index] == false then
			modLine.disabled = true
		elseif change[index] then
			modLine.modList, modLine.extra, modLine.range = change[index], nil, nil
		end
	end)
	copy:BuildModList()
	return copy
end

local function addUp(sums, adds)
	for key, amount in pairs(adds or { }) do sums[key] = (sums[key] or 0) + amount end
	return sums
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
		part, waits = part or share < 1, waits or open
		if not open then for _, scaled in ipairs((effects.scaled({ free }, share))) do now[#now + 1] = scaled end end
	end
	return part and now or nil, waits
end

-- Some passives raise the numbers on a piece ("30% increased bonuses gained from Equipped Quiver"). What we work out for a
-- line without a number must not grow with them.
local function raisedBy(item, slotName)
	local names = { "EffectOfBonusesFrom" .. slotName }
	if item.type == "Quiver" or item.type == "Focus" or item.type == "Wand" then names[2] = "EffectOfBonusesFrom" .. item.type end
	return math.max(build.calcsTab.mainEnv.modDB:Sum("INC", nil, unpack(names)), 0) / 100
end
local function times(mods, factor)
	local out = { }
	for index, mod in ipairs(mods) do
		local copy = copyTable(mod)
		local inner = type(copy.value) == "table" and copy.value.mod or copy
		if type(inner.value) == "number" then inner.value = inner.value * factor end
		out[index] = copy
	end
	return out
end

local function same(one, other)
	for key, value in pairs(one) do
		if type(value) == "number" and value == value and math.abs(value - (tonumber(other[key]) or 0)) > math.abs(value) * 1e-6 + 1e-6 then return false end
	end
	return true
end

-- "Only for Banners": nothing this character misses.
local function forOthers(text) return text:find("^Only ") ~= nil end
local function isDrawback(made) return tostring(made.why or made.text or ""):lower():find("^a drawback") ~= nil end
-- Pure luck: "50% chance to Avoid Death" saves one hit in two that would kill. On average that is one more hit, but it does
-- not make the hardest hit you can take any harder. So it only counts with what depends on the fight, not for sure.
local function isLuck(line) return line:find("chance to Avoid Death", 1, true) ~= nil end

-- Puts a unique item into a slot. `calc` is the what-if calculator.
-- Returns the result that is sure, the one with estimates (the same table if there are none), the open lines, and whether one
-- of the open lines is a drawback. An item like that looks better than it is.
function M.measure(calc, slotName, item)
	local function outputOf(one) return calc({ repSlotName = slotName, repItem = one }) end
	local full = outputOf(item)
	if not M.isUnique(item) then return full, full, { }, false end

	local raw, undead, raised = item:BuildRaw(), api.undeadMinions(), raisedBy(item, slotName)
	local sure, guess, sureAdds, guessAdds, open, most = { }, { }, { }, { }, { }, { }
	local before, alternating, averaged, drawback = nil, false, false, false
	local function take(index, modLine, line, rolled, made)
		drawback = drawback or isDrawback(made)
		if made.nothing then
			-- Known, and worth nothing in this build.
		elseif made.words or made.waits then
			if not forOthers(made.words or made.waits) then open[#open + 1] = rolled end
		elseif made.text or made.pool or made.situation then
			open[#open + 1] = rolled
			-- "Take 100 Chaos damage per second per Endurance Charge": damage over time is in none of our numbers
			drawback = drawback or rolled:find("^Take %d") ~= nil and not rolled:find(" less ")
			-- "-10% to all Elemental Resistances per Power Charge": tried below with the most one can have
			if made.situation and not modLine.extra and made.mods then most[index] = made.mods end
		else
			local share = made.share or 1
			averaged = averaged or made.average or share < 1
			local put = made.mods and effects.scaled(made.mods, share) or nil
			if put and raised > 0 and not line:find("%d") then put = times(put, 1 / (1 + raised)) end
			if made.estimate or isLuck(rolled) then
				guess[index] = put
				addUp(guessAdds, made.adds)
			else
				sure[index] = put
				addUp(sureAdds, made.adds)
				if isDrawback(made) then open[#open + 1] = rolled end
			end
		end
	end
	eachLine(variant(item, raw, { }), function(index, modLine)
		local line = modLine.line:gsub("\n", " ")
		local rolled = rolledLine(modLine)
		local mods = modLine.modList or { }
		if modLine.extra then
			local made = effects.translate(rolled, before, full, undead) or estimates.translate(rolled, full, undead, item)
			if made then
				take(index, modLine, line, rolled, made)
			else
				local _, partOf = effects.remark(line)
				if not partOf then open[#open + 1] = rolled end
			end
		elseif #mods > 0 then
			local now, waits = shared(modLine, line, alternating, full)
			if now then sure[index], averaged = now, true end
			if waits then
				open[#open + 1] = rolled
			elseif not now and not line:match("^Grants Skill") then
				-- Read, but without effect as long as something is missing that the engine does not find by itself
				local made = estimates.explain(rolled, mods, full, undead, item)
				-- Words are only for lines that change no number. Most lines have none, so this is rarely calculated
				if made and not made.nothing and (made.words or made.waits or made.text or made.situation) and not same(full, outputOf(variant(item, raw, { [index] = false }))) then made = nil end
				if made then take(index, modLine, line, rolled, made) end
			end
		end
		before = line
		alternating = line:match("^Alternating every") and true or alternating and effects.takesTurns(line, true)
	end)

	local function result(change, adds)
		local output = estimates.put(next(change) and outputOf(variant(item, raw, change)) or full, adds)
		-- Protection for a part of the time does not change the hardest hit: in the other part it is as hard as before.
		if averaged and output ~= full then output.ArmyElementalMaximumHitTaken = full.ArmyElementalMaximumHitTaken end
		return output
	end
	if next(most) and not drawback then
		local output = outputOf(variant(item, raw, most))
		for _, stat in ipairs({ "TotalEHP", "ArmyBestDPS", "CombinedDPS", "TotalDPS" }) do
			if number(output[stat]) < number(full[stat]) * 0.97 then drawback = true end
		end
	end
	local certain = result(sure, sureAdds)
	if not next(guess) and not next(guessAdds) then return certain, certain, open, drawback end
	for index, put in pairs(sure) do guess[index] = put end
	return certain, result(guess, addUp(guessAdds, sureAdds)), open, drawback
end

-- A new weapon does not have to cost the Sceptre: it can go into the other hand, in place of the Focus or shield. Many
-- minion builds hold a mace and a Sceptre like that. `run` gets a calculator for the character with the Sceptre over there.
-- The engine tidies up the skills whenever an item changes and leaves them that way: the order of the groups, skills switched
-- off for a weapon set, the number of the main skill. All of that is written down before and put back after.
M.OTHER_HAND = "Weapon 1 + Sceptre"
local function plainValues(from)
	local out = { }
	for key, value in pairs(from) do if type(value) ~= "table" then out[key] = value end end
	return out
end
local function putBack(into, values)
	for key, value in pairs(into) do if type(value) ~= "table" and values[key] == nil then into[key] = nil end end
	for key, value in pairs(values) do into[key] = value end
end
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
	local groups, values, input = { unpack(list) }, { }, plainValues(build.calcsTab.input)
	for index, group in ipairs(groups) do values[index] = plainValues(group) end
	local set = build.skillsTab.skillSets[build.skillsTab.activeSkillSetId]
	local shelf, kept = set and set.removedSocketGroupList or { }, { }
	for key, group in pairs(shelf) do kept[key] = group end
	other:SetSelItemId(sceptre.id)
	api.recalc()
	local ok, result = pcall(run)
	other:SetSelItemId(before or 0)
	local function restore()
		for index = #list, 1, -1 do list[index] = nil end
		for index, group in ipairs(groups) do
			list[index] = group
			putBack(group, values[index])
		end
		for key in pairs(shelf) do shelf[key] = nil end
		for key, group in pairs(kept) do shelf[key] = group end
		build.mainSocketGroup = main
		putBack(build.calcsTab.input, input)
	end
	-- Twice: the first calculation with the old items may tidy up once more
	for _ = 1, 2 do
		restore()
		api.recalc()
	end
	return ok, result
end

-- Strength, Dexterity and Intelligence that the character lacks for an item, with what the item itself gives.
-- More than a ring can make up for is hopeless, and not calculating those items saves up to a third of the time.
local HOPELESS = 10
local ATTRIBUTES = { { "str", "Str", "Strength" }, { "dex", "Dex", "Dexterity" }, { "int", "Int", "Intelligence" } }
local function lacksAttributes(item)
	local output, needs = build.calcsTab.mainOutput, item.requirements or { }
	for _, one in ipairs(ATTRIBUTES) do
		local short = (tonumber(needs[one[1] .. "Mod"]) or tonumber(needs[one[1]]) or 0) - number(output[one[2]])
		if short > HOPELESS then
			eachLine(item, function(_, modLine)
				local low, high, what = modLine.line:match("^%+%(?(%d+)%-?(%d*)%)? to (.+)$")
				if what and (what:find(one[3], 1, true) or what:find("all Attributes", 1, true)) then short = short - (tonumber(high) or tonumber(low)) end
			end)
			if short > HOPELESS then return true end
		end
	end
	return false
end

-- Every unique the character could wear, with average rolls: { name, base, level, text, slots, boss, type, twoHand }.
-- boss: the only monster or place it drops from, as Path of Building names it. Those are often expensive.
local SLOTS = { "Weapon 1", "Weapon 2", "Helmet", "Amulet", "Body Armour", "Ring 1", "Ring 2", "Gloves", "Belt", "Boots" }
api.register("plugin.uniques", function(params)
	api.requireBuild()
	local tab, level = build.itemsTab, tonumber(params.level) or build.characterLevel
	local out, switch = { }, M.canSwitchHands()
	for _, item in pairs(main.uniqueDB.list) do
		local needs = item.requirements and item.requirements.level or 0
		-- "No longer obtainable", and prizes of old races.
		local gone = tostring(item.source or ""):find("No longer", 1, true) or item.base and item.base.tags and item.base.tags.demigods
		if item.base and needs <= level and not gone and M.isUnique(item) and not lacksAttributes(item) then
			local slots = { }
			for _, name in ipairs(SLOTS) do
				if tab.slots[name] and tab:IsItemValidForSlot(item, name) then slots[#slots + 1] = name end
			end
			if switch and slots[1] == "Weapon 1" and item.base.tags and item.base.tags.onehand and item.type ~= "Sceptre" then slots[#slots + 1] = M.OTHER_HAND end
			local boss = tostring(item.source or ""):match("^Drops from unique{(.-)}")
			if #slots > 0 then out[#out + 1] = { name = item.title, base = item.baseName, level = needs, text = item:BuildRaw(), slots = slots, boss = boss, type = item.type, twoHand = item.base.tags and item.base.tags.twohand or nil } end
		end
	end
	table.sort(out, function(a, b) return a.name < b.name end)
	return { list = api.array(out) }
end)

return M
