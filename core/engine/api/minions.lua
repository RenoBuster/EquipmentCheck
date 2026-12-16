-- Monsters that fight for the player: which ones there are, choosing one for a Spectre or Tamed
-- Companion gem, and rating them against each other in the build as it is.
--
-- The list and every value come from the engine's data. What the engine has no data for is named:
-- for about two thirds of all monster abilities there is nothing, so a rating can only be as
-- complete as `unknown` says.
local api = require("api.init")

local m_floor = math.floor

-- What a gem can summon: "spectre", "beast" or nothing.
local function kindOf(gem)
	local id = gem and gem.gemData and gem.gemData.grantedEffectId or gem and gem.skillId
	if id == "SummonSpectrePlayer" then return "spectre" end
	if id == "SummonBeastPlayer" then return "beast" end
end
api.summonKind = kindOf

local function libraryOf(kind)
	if kind == "beast" then return build.beastList end
	return build.spectreList
end

-- Only monsters met somewhere in the world can be bound. Unique ones have no such place in the data.
local function eligible(minion, kind)
	if kind == "beast" and minion.monsterCategory ~= "Beast" then return false, "is not a beast" end
	if not (minion.spawnLocation and minion.spawnLocation[1]) then return false, "is found nowhere according to the game data (unique monsters cannot be bound)" end
	return true
end
api.canSummon = eligible

local function round(value, digits)
	local factor = 10 ^ (digits or 0)
	return m_floor(value * factor + 0.5) / factor
end

local function skillsOf(minion)
	local known, unknown, seen = { }, 0, { }
	for _, id in ipairs(minion.skillList or { }) do
		local skill = build.data.skills[id]
		if not skill then
			unknown = unknown + 1
		elseif skill.name and not seen[skill.name] then
			seen[skill.name] = true
			known[#known + 1] = skill.name
		end
	end
	return known, unknown
end

-- Several monsters share a name. Called by its name, the one with the most known abilities is meant.
local byName = { }
local function named(name, kind)
	if not byName[kind] then
		local best = { }
		for id in pairs(build.data.spectres) do
			local minion = build.data.minions[id]
			if eligible(minion, kind) then
				local key, count = minion.name:lower(), #skillsOf(minion)
				local other = best[key]
				if not other or count > other.count or count == other.count and id < other.id then best[key] = { id = id, count = count } end
			end
		end
		byName[kind] = best
	end
	local found = byName[kind][name:lower()]
	return found and found.id
end

local function describe(id, kind)
	local minion = build.data.minions[id]
	local known, unknown = skillsOf(minion)
	return {
		id = id, name = minion.name, nameIsEnough = named(minion.name, kind) == id or nil, category = minion.monsterCategory,
		spirit = kind == "beast" and nil or minion.spectreReservation, spiritPercent = kind == "beast" and minion.companionReservation or nil,
		life = minion.life, damage = minion.damage, attackTime = minion.attackTime,
		recommended = minion.extraFlags and (kind == "beast" and minion.extraFlags.recommendedBeast or kind ~= "beast" and minion.extraFlags.recommendedSpectre) and true or nil,
		skills = api.array(known), unknown = unknown, found = api.array({ unpack(minion.spawnLocation or { }, 1, 4) }),
	}
end

local function getGem(params)
	local group = build.skillsTab.socketGroupList[tonumber(params.group) or 0]
	if not group then api.fail("This skill group does not exist.", "bad_group") end
	local wanted = tonumber(params.gem)
	for index, gem in ipairs(group.gemList) do
		if (not wanted or wanted == index) and kindOf(gem) then return gem, kindOf(gem), group end
	end
	api.fail("There is no Spectre or Companion gem in this skill group.", "no_summon_gem")
end

api.register("minions.library", function(params)
	api.requireBuild()
	local kind = params.kind == "beast" and "beast" or "spectre"
	local query = tostring(params.query or ""):lower()
	local hits = { }
	for id in pairs(build.data.spectres) do
		local minion = build.data.minions[id]
		if eligible(minion, kind) and (not params.category or minion.monsterCategory == params.category) then
			local text = (minion.name .. " " .. (minion.monsterCategory or "") .. " " .. table.concat((skillsOf(minion)), " ")):lower()
			if query == "" or text:find(query, 1, true) then hits[#hits + 1] = describe(id, kind) end
		end
	end
	table.sort(hits, function(a, b)
		if (a.recommended or false) ~= (b.recommended or false) then return a.recommended or false end
		if a.name ~= b.name then return a.name < b.name end
		return a.id < b.id
	end)
	local total, limit = #hits, math.min(tonumber(params.limit) or 40, 400)
	while #hits > limit do hits[#hits] = nil end
	return { kind = kind, total = total, monsters = api.array(hits) }
end)

local function select(gem, kind, id)
	local library = libraryOf(kind)
	if not isValueInArray(library, id) then table.insert(library, id) end
	gem.skillMinion, gem.skillMinionCalcs = id, id
	gem.skillMinionSkill, gem.skillMinionSkillCalcs = nil, nil
end

-- The monster itself, by id or by its exact name.
local function findMonster(params, kind)
	if params.monster and build.data.spectres[params.monster] then return params.monster end
	local name = tostring(params.name or params.monster or "")
	return named(name, kind) or api.fail("No monster that can be bound is called \"" .. name .. "\".", "bad_monster")
end

api.register("minions.choose", function(params)
	api.requireBuild()
	local gem, kind, group = getGem(params)
	local id = findMonster(params, kind)
	local minion = build.data.minions[id]
	local ok, reason = eligible(minion, kind)
	if not ok then api.fail(minion.name .. " " .. reason .. ".", "cannot_summon") end
	select(gem, kind, id)
	local result = api.afterSkillChange(group)
	result.monster = describe(id, kind)
	return result
end)

-- Every monster in the place of the one the gem summons now: what one of them does with the
-- supports, gear and passives of the build, and what that is per Spirit. Takes a while, so it can be
-- done in parts (`offset`), or for some monsters only (`monsters`).
api.register("minions.rank", function(params)
	api.requireBuild()
	local gem, kind, group = getGem(params)
	local library = libraryOf(kind)
	local ids = { }
	if type(params.monsters) == "table" then
		ids = params.monsters
	else
		for id in pairs(build.data.spectres) do
			local minion = build.data.minions[id]
			if eligible(minion, kind) and #skillsOf(minion) > 0 and (not params.category or minion.monsterCategory == params.category) then ids[#ids + 1] = id end
		end
		table.sort(ids)
	end
	-- The engine also renames the gem after the monster it calculates.
	local saved, name = { gem.skillMinion, gem.skillMinionCalcs, gem.skillMinionSkill, gem.skillMinionSkillCalcs, #library }, gem.nameSpec
	local rows, offset = { }, math.max(tonumber(params.offset) or 0, 0)
	local started, budget, done = os.clock(), tonumber(params.seconds) or 25, offset
	local ok, problem = pcall(function()
		for position = offset + 1, #ids do
			local id = ids[position]
			local minion = build.data.minions[id]
			if minion then
				library[saved[5] + 1] = id
				gem.skillMinion = id
				local rated = api.rateMinion(group, gem, id)
				if rated then
					local row = describe(id, kind)
					row.dps = round(rated.basic * rated.basicRate + rated.extra, 1)
					row.attack = rated.mainAttack
					row.extra = rated.extra > 0 and round(rated.extra, 1) or nil
					row.cost, row.left = round(rated.cost, 1), #rated.left > 0 and rated.left or nil
					row.perSpirit = rated.cost > 0 and round(row.dps / rated.cost, 2) or nil
					row.spirit, row.totalLife = minion.spectreReservation, rated.life and round(rated.life) or nil
					rows[#rows + 1] = row
				end
			end
			done = position
			if os.clock() - started > budget then break end
		end
	end)
	gem.skillMinion, gem.skillMinionCalcs, gem.skillMinionSkill, gem.skillMinionSkillCalcs = saved[1], saved[2], saved[3], saved[4]
	gem.nameSpec = name
	while #library > saved[5] do table.remove(library) end
	if not ok then error(problem, 0) end
	local by = params.by == "dps" and "dps" or "perSpirit"
	table.sort(rows, function(a, b) return (a[by] or 0) > (b[by] or 0) end)
	local limit = tonumber(params.limit) or 25
	while #rows > limit do rows[#rows] = nil end
	return { kind = kind, by = by, monsters = api.array(rows), rated = done - offset, total = #ids, next = done < #ids and done or nil }
end)
