-- Corrections to the game data of a preview variant.
--
-- The calculation engine's own files stay untouched. After it has loaded, a list of changes from
-- changes/<variant>.lua is applied to its data tables in memory. The live site has no variant and
-- never runs any of this.
--
-- Every change looks before it acts: if the engine already knows the stat, already holds the new
-- value or no longer holds the old one, the change is left out and reported as such. A list can
-- therefore stay in place while the engine catches up, without anything counting twice.
local M = { name = nil, applied = { }, skipped = { } }

local mod, flag, skill
mod = function(name, kind, value, flags, keywordFlags, ...)
	return { name = name, type = kind, value = value, flags = flags or 0, keywordFlags = keywordFlags or 0, ... }
end
flag = function(name, ...) return mod(name, "FLAG", true, 0, 0, ...) end
skill = function(key, value, ...) return mod("SkillData", "LIST", { key = key, value = value }, 0, 0, ...) end

local function note(list, change, reason)
	list[#list + 1] = { about = change.about, what = change.what, source = change.source, reason = reason }
end

local function near(a, b)
	return a and b and math.abs(a - b) <= math.max(1e-6, math.abs(b) * 1e-3)
end

local function setsOf(effect, wanted)
	local found = { }
	for index, set in ipairs(effect.statSets or { }) do
		if not wanted or wanted == index or wanted == set.label then found[#found + 1] = set end
	end
	return found
end

local apply = { }

-- A stat the data contains but the calculator has no meaning for.
--   { stat = "...", map = { mods..., div/mult/value }, skills = { ids } or nil for every skill, replace = true if the effect changed }
function apply.stat(change)
	if change.skills then
		local done = 0
		for _, id in ipairs(change.skills) do
			local effect = data.skills[id]
			for _, set in ipairs(effect and effect.statSets or { }) do
				local has = false
				for _, stat in ipairs(set.stats or { }) do has = has or stat == change.stat end
				for _, list in ipairs({ set.constantStats or { }, effect.qualityStats or { }, effect.altQualityStats or { } }) do
					for _, pair in ipairs(list) do has = has or pair[1] == change.stat end
				end
				-- `replace`: the effect itself has changed, so the meaning the calculator knows is the old one.
				if has and (change.replace or not set.statMap[change.stat]) then
					local map = copyTable(change.map)
					for _, entry in ipairs(map) do
						entry.source = effect.modSource
						if type(entry.value) == "table" and entry.value.mod then entry.value.mod.source = effect.modSource end
						for _, tag in ipairs(entry) do
							if tag.type == "GlobalEffect" then effect.hasGlobalEffect = true end
						end
					end
					rawset(set.statMap, change.stat, map)
					done = done + 1
				end
			end
		end
		return done > 0, "the calculator already knows this value"
	end
	if rawget(data.skillStatMap, change.stat) then return false, "the calculator already knows this value" end
	for _, effect in pairs(data.skills) do
		for _, set in ipairs(effect.statSets or { }) do
			if rawget(set.statMap, change.stat) then return false, "the calculator already knows this value" end
		end
	end
	data.skillStatMap[change.stat] = change.map
	return true
end

-- A fixed value of a skill: { skill = id, set = label/index or nil for all, const = stat, value = new, was = old or nil when it is missing }
function apply.const(change)
	local effect = data.skills[change.skill]
	if not effect then return false, "the skill does not exist in this data" end
	local done, reason = 0, "the old value is not there"
	for _, set in ipairs(setsOf(effect, change.set)) do
		set.constantStats = set.constantStats or { }
		local at
		for index, pair in ipairs(set.constantStats) do
			if pair[1] == change.const then at = index end
		end
		if at and near(set.constantStats[at][2], change.value) then
			reason = "the data already has the new value"
		elseif change.value == false then
			if at then table.remove(set.constantStats, at) done = done + 1 end
		elseif change.was and at and near(set.constantStats[at][2], change.was) then
			set.constantStats[at] = { change.const, change.value }
			done = done + 1
		elseif not change.was and not at then
			set.constantStats[#set.constantStats + 1] = { change.const, change.value }
			done = done + 1
		end
	end
	return done > 0, reason
end

-- A value per gem level, known at one or two levels. In between, the relation of new to old is
-- interpolated, so the skill keeps the way it grows.
--   { skill, level = "cooldown" | "baseMultiplier" | ..., points = { { level, old, new }, ... } }          on the gem itself
--   { skill, set, level = "baseMultiplier", points = ... }                                               on one part of the skill
--   { skill, set, stat = "spell_minimum_base_fire_damage", points = ... }                                 a damage table
-- `scale` converts the written number into the stored one (0.01 for percentages of attack damage),
-- `whole` rounds down to whole numbers.
function apply.level(change)
	local effect = data.skills[change.skill]
	if not effect then return false, "the skill does not exist in this data" end
	local points = change.points
	local function ratio(level)
		local first, last = points[1], points[#points]
		local a, b = first[3] / first[2], last[3] / last[2]
		if #points == 1 or level <= first[1] then return a end
		if level >= last[1] then return b end
		return a + (b - a) * (level - first[1]) / (last[1] - first[1])
	end
	local done, reason = 0, "the old value is not there"
	local function adjust(levels, key)
		local scale = change.scale or 1
		local isOld, isNew = true, true
		for _, point in ipairs(points) do
			local row = levels[point[1]] or levels[1]
			local value = row and row[key]
			if not value then return end
			local old, new = point[2] * scale, point[3] * scale
			if math.abs(value - old) > math.abs(old) * 0.01 + 1e-6 then isOld = false end
			if math.abs(value - new) > math.abs(new) * 0.01 + 1e-6 then isNew = false end
		end
		if isNew then reason = "the data already has the new value" end
		if not isOld or isNew then return end
		for level, row in pairs(levels) do
			if type(level) == "number" and row[key] then
				local value = row[key] * ratio(level)
				row[key] = change.whole and math.floor(value + 0.0001) or value
			end
		end
		done = done + 1
	end
	if not change.set and not change.stat then
		adjust(effect.levels, change.level)
	else
		for _, set in ipairs(setsOf(effect, change.set)) do
			if change.stat then
				for index, stat in ipairs(set.stats or { }) do
					if stat == change.stat and set.levels then adjust(set.levels, index) end
				end
			elseif set.levels then
				adjust(set.levels, change.level)
			end
		end
	end
	return done > 0, reason
end

-- A stat that a skill no longer has: { skill, set, drop = stat }
function apply.drop(change)
	local effect = data.skills[change.skill]
	if not effect then return false, "the skill does not exist in this data" end
	local done = 0
	for _, set in ipairs(setsOf(effect, change.set)) do
		local present = false
		for index = #(set.constantStats or { }), 1, -1 do
			if set.constantStats[index][1] == change.drop then
				table.remove(set.constantStats, index)
				present = true
			end
		end
		for _, stat in ipairs(set.stats or { }) do
			-- The position in this list links to the damage tables, so the stat stays and only loses its meaning.
			if stat == change.drop then present = true end
		end
		if present then
			rawset(set.statMap, change.drop, { })
			done = done + 1
		end
	end
	return done > 0, "the data no longer has it"
end

-- A property of a gem that is gone, e.g. its cooldown: { skill, remove = { "cooldown", "storedUses" } }
function apply.remove(change)
	local effect = data.skills[change.skill]
	if not effect then return false, "the skill does not exist in this data" end
	local done = 0
	for _, level in pairs(effect.levels or { }) do
		for _, key in ipairs(change.remove) do
			if level[key] ~= nil then
				level[key] = nil
				done = done + 1
			end
		end
	end
	return done > 0, "the data no longer has it"
end

-- A field of a skill, minion or base: { skill = id, field = "castTime", value = new, was = old }
function apply.field(change)
	local target = change.skill and data.skills[change.skill] or change.base and data.itemBases[change.base] or change.minion and data.minions[change.minion]
	for _, key in ipairs(change.path or { }) do target = target and target[key] end
	if not target then return false, "it does not exist in this data" end
	if near(target[change.field], change.value) then return false, "the data already has the new value" end
	if not near(target[change.field], change.was) then return false, "the old value is not there" end
	target[change.field] = change.value
	return true
end

-- A switch on the Config tab that stands for a fixed amount: { option = var, was = 20, value = 30 }
-- The amount has to be in its tooltip, which is how an engine that already has the new one is recognised.
function apply.option(change)
	local options = package.loaded["Modules.ConfigOptions"]
	for _, option in ipairs(type(options) == "table" and options or { }) do
		if option.var == change.option then
			local old, new = "-" .. change.was .. "%", "-" .. change.value .. "%"
			local from, to = tostring(option.tooltip):find(old, 1, true)
			if not from then return false, "the engine already has another amount" end
			option.tooltip = option.tooltip:sub(1, from - 1) .. new .. option.tooltip:sub(to + 1)
			local original = option.apply
			option.apply = function(value, modList, enemyModList, ...)
				local counts = { #modList, #enemyModList }
				local result = original(value, modList, enemyModList, ...)
				for index, list in ipairs({ modList, enemyModList }) do
					for position = counts[index] + 1, #list do
						if list[position].value == change.was then list[position].value = change.value end
					end
				end
				return result
			end
			return true
		end
	end
	return false, "there is no such switch"
end

-- A rule that is not a number in the data: { rule = "monster damage" }, see minion_damage.lua.
function apply.rule(change)
	assert(change.rule == "monster damage", "unknown rule")
	return require("minion_damage").install(package.loaded["Modules.CalcBase"]), "it is already in place"
end

-- New wording of a modifier the parser does not read yet: { line = pattern, like = the wording it knows, or a function returning modifiers }
local wordings = { }
function apply.wording(change)
	local ok, mods, rest = true, nil, nil
	if change.example then ok, mods, rest = pcall(modLib.parseMod, change.example) end
	if ok and mods and #mods > 0 and not (rest and rest:match("%S")) then return false, "the calculator already reads this wording" end
	wordings[#wordings + 1] = change
	return true
end

local function installWordings()
	if #wordings == 0 then return end
	local original = modLib.parseMod
	modLib.parseMod = function(line, ...)
		local mods, rest = original(line, ...)
		if mods and #mods > 0 and not (rest and rest:match("%S")) then return mods, rest end
		for _, change in ipairs(wordings) do
			local found = { tostring(line):match(change.line) }
			if found[1] then
				if type(change.like) == "function" then
					return change.like(unpack(found)), nil
				end
				local again, left = original((tostring(line):gsub(change.line, change.like)), ...)
				if again and #again > 0 and not (left and left:match("%S")) then return again, left end
			end
		end
		return mods, rest
	end
	-- The passive tree was read before the new wordings were known. Read those passives again that
	-- had lines without an effect.
	M.passives = 0
	for _, tree in pairs(__mainObject__ and __mainObject__.main and __mainObject__.main.tree or { }) do
		for _, node in pairs(type(tree) == "table" and tree.nodes or { }) do
			if (node.unknown or node.extra) and node.sd and node.mods then
				local before = #(node.modList or { })
				node.unknown, node.extra = nil, nil
				tree:ProcessStats(node)
				if #(node.modList or { }) ~= before then M.passives = M.passives + 1 end
			end
		end
	end
end

local function kindOf(change)
	if change.map then return "stat" end
	if change.drop then return "drop" end
	if change.option then return "option" end
	if change.rule then return "rule" end
	if change.remove then return "remove" end
	if change.const then return "const" end
	if change.points then return "level" end
	if change.field then return "field" end
	if change.line then return "wording" end
end

function M.install(name)
	if not name or name == "" then return M end
	assert(name:match("^[%w_-]+$"), "bad variant name")
	local list = require("changes." .. name)({ mod = mod, flag = flag, skill = skill })
	M.name, M.title, M.about = name, list.title, list.about
	for _, change in ipairs(list) do
		local kind = kindOf(change)
		local ok, done, reason = pcall(apply[kind], change)
		if not ok then
			note(M.skipped, change, "could not be applied: " .. tostring(done))
		elseif done then
			note(M.applied, change)
		else
			note(M.skipped, change, reason)
		end
	end
	installWordings()
	return M
end

return M
