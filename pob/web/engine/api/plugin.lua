-- Interface for the ExileCore2 plugin "Equipment Check".
--
-- The plugin sends what it reads from the game (passives, gems, gear, character values).
-- Here it becomes an ordinary PoB build that items can be measured against.
--
--   plugin.load   { level, class, ascendancy, passives, weaponSets, gems, monsters, items, jewels, stats, main }
--   plugin.check  { list = { { key, slot, text, old } } }
--   plugin.uniques { level } -> every unique the character could wear, see plugin_uniques.lua
--   plugin.take   { } -> the same data from a loaded build, only for tests

local api = require("api.init")
local uniques = require("api.plugin_uniques")

-- The core runs next to the game: better to clean up often than to hold a lot of memory
collectgarbage("setpause", 115)
collectgarbage("setstepmul", 400)

-- Values the game knows and PoB should arrive at as well. Whatever is missing or too much is evened out by a custom mod.
local COMPARE = {
	{ "str", "Str", "%+d to Strength" },
	{ "dex", "Dex", "%+d to Dexterity" },
	{ "int", "Int", "%+d to Intelligence" },
	{ "spirit", "Spirit", "%+d to Spirit" },
	{ "life", "Life", "%+d to maximum Life" },
	{ "es", "EnergyShield", "%+d to maximum Energy Shield" },
	{ "fire", "FireResistTotal", "%+d%% to Fire Resistance" },
	{ "cold", "ColdResistTotal", "%+d%% to Cold Resistance" },
	{ "lightning", "LightningResistTotal", "%+d%% to Lightning Resistance" },
	{ "chaos", "ChaosResistTotal", "%+d%% to Chaos Resistance" },
}

-- Skills an item brings along. The game gives the id of the gem, PoB wants the name: "Grants Skill: Level 7 Skeletal Warrior Minion".
-- If it is missing altogether, the base brings it, then at the highest level the character can use.
local currentLevel = 1
local gemOf
local function skillName(path)
	local id = gemOf(path)
	for _, gem in pairs(id and data.gemsByGameId[id] or { }) do return gem.baseTypeName or gem.name, gem end
end

local function usableLevel(name)
	for _, gem in pairs(data.gems) do
		if (gem.baseTypeName == name or gem.name == name) and gem.grantedEffect then
			local best = 1
			for level, row in pairs(gem.grantedEffect.levels or { }) do
				if level <= 20 and (row.levelRequirement or 0) <= currentLevel then best = math.max(best, level) end
			end
			return best
		end
	end
	return 1
end

local grantBases
-- Base types with a skill of their own. Some names exist more than once, then one with a skill counts.
local function grantsOf(baseName)
	if not grantBases then
		grantBases = { }
		for _, base in pairs(data.itemBases) do
			if base.name and base.implicit and base.implicit:find("Grants Skill:", 1, true) then grantBases[base.name] = base.implicit end
		end
	end
	return grantBases[baseName or ""]
end

local function withSkills(text)
	text = text:gsub("GrantsSkillId: ([^\n|]+)|(%d+)", function(path, level)
		local name = skillName(path)
		level = tonumber(level)
		return name and string.format("Grants Skill: Level %d %s", level > 0 and level or usableLevel(name), name) or "Unknown granted skill"
	end)
	if text:find("Grants Skill:", 1, true) then return text end
	local rarity = text:match("Rarity: (%a+)")
	local lines = { }
	for line in (text .. "\n"):gmatch("(.-)\n") do lines[#lines + 1] = line end
	local implicit = grantsOf(lines[3])
	if not rarity or not implicit then return text end
	local add = { }
	for low, high, name in implicit:gmatch("Grants Skill: Level %((%d+)%-(%d+)%) ([^\n]+)") do
		add[#add + 1] = string.format("Grants Skill: Level %d %s", usableLevel(name), name)
	end
	if #add == 0 then return text end
	return (text:gsub("Implicits: (%d+)", function(count) return string.format("Implicits: %d\n%s", tonumber(count) + #add, table.concat(add, "\n")) end, 1))
end

local function escape(text)
	return (tostring(text or ""):gsub("&", "&amp;"):gsub("<", "&lt;"):gsub(">", "&gt;"):gsub('"', "&quot;"))
end

local idTable, idVersion
-- "lightning14" -> 4. Some ids end in underscores that the game does not always deliver.
local function nodeOf(id, version)
	-- "#123" already is the number in the tree
	local number = tostring(id):match("^#(%d+)$")
	if number then return tonumber(number) end
	if not idTable or idVersion ~= version then
		idTable, idVersion = { }, version
		for node, name in pairs(require("passive_ids")[version] or { }) do
			idTable[name:lower():gsub("_+$", "")] = node
		end
	end
	return idTable[tostring(id):lower():gsub("_+$", "")]
end

local gemTable
function gemOf(path)
	if not gemTable then
		gemTable = { }
		for id in pairs(data.gemsByGameId) do
			gemTable[id:match("([^/]+)$"):lower()] = id
		end
	end
	return gemTable[tostring(path):match("([^/]+)$"):lower()]
end

-- Class and ascendancy: from the ascendancy points, otherwise the class the game shows, otherwise from the build plan,
-- otherwise from the start of the tree. Two classes share each start (Witch and Sorceress), and some passives do
-- something else for each of them. So the plan of another class must never decide while the game knows better.
local function classOf(tree, params, nodes)
	local taken = { }
	for _, node in ipairs(nodes) do taken[node] = true end
	local function startsHere(class)
		local start = class.startNodeId and tree.nodes[class.startNodeId]
		if not start then return false end
		if taken[start.id] then return true end
		for _, other in pairs(start.linkedId or { }) do
			if taken[other] then return true end
		end
		return false
	end
	local function find(internal)
		for _, class in pairs(tree.classes) do
			for _, ascend in pairs(class.classes or { }) do
				if ascend.internalId and ascend.internalId:lower() == tostring(internal):lower() then return class, ascend end
			end
		end
	end
	for _, id in ipairs(params.passives or { }) do
		local internal = tostring(id):match("^[Aa]scendancy(%a+%d+)")
		if internal then
			local class, ascend = find(internal)
			if class then return class, ascend end
		end
	end
	for _, class in pairs(tree.classes) do
		if params.class and class.name == params.class and startsHere(class) then return class end
	end
	local planned, plannedAscend
	if params.ascendancy then planned, plannedAscend = find(params.ascendancy) end
	-- Test data with an old tree only has numbers instead of names, so the points do not reveal the ascendancy
	if params.treeVersion and params.treeVersion ~= latestTreeVersion then return planned, plannedAscend end
	if planned and startsHere(planned) then return planned end
	for _, class in pairs(tree.classes) do
		if startsHere(class) then return class end
	end
	return planned or tree.classes[1] or tree.classes[0]
end

-- "2 gems unknown: a, b" - with names, so the log shows what the problem is
local function unknownNote(list, what)
	if #list == 0 then return nil end
	local shown = { }
	for i = 1, math.min(12, #list) do shown[i] = tostring(list[i]):match("([^/]+)$") or "?" end
	return #list .. " " .. what .. " unknown: " .. table.concat(shown, ", ") .. (#list > 12 and " ..." or "")
end

-- Spectres and tamed beasts are whatever the player bound. The gem does not say which monster that is, the game only
-- shows the monsters that are there: { spectre = { id, ... }, beast = { id, ... } }.
local monsterTable
local function monsterOf(path)
	if not monsterTable then
		monsterTable = { }
		for id in pairs(data.spectres) do monsterTable[id:lower():gsub("_+$", "")] = id end
	end
	return monsterTable[tostring(path):lower():gsub("@.*$", ""):gsub("_+$", "")]
end

local SUMMONS = { SummonSpectrePlayer = "spectre", SummonBeastPlayer = "beast" }
local function summonKind(id)
	for _, gem in pairs(data.gemsByGameId[id] or { }) do if SUMMONS[gem.grantedEffectId] then return SUMMONS[gem.grantedEffectId] end end
end

local function gemLine(gem, monsters, missing)
	local id = gemOf(gem.id)
	if not id then return nil end
	local kind, extra = summonKind(id), ""
	if kind then
		-- Two gems of a kind: each gets its own monster if there are as many
		local list = monsters[kind] or { }
		local monster = #list > 1 and table.remove(list, 1) or list[1]
		if monster then extra = string.format(' skillMinion="%s" skillMinionCalcs="%s"', escape(monster), escape(monster)) else missing[#missing + 1] = kind end
	end
	return string.format('<Gem enabled="true" enableGlobal1="true" enableGlobal2="true" count="1" level="%d" quality="%d" gemId="%s"%s/>',
		math.max(1, tonumber(gem.level) or 1), tonumber(gem.quality) or 0, escape(id), extra)
end

local function buildXml(params, notes)
	-- In the game the newest tree always applies, only test data names an older one
	local version = params.treeVersion or latestTreeVersion
	local tree = main:LoadTree(version)
	local nodes, sets, unknown = { }, { { }, { } }, { }
	for _, id in ipairs(params.passives or { }) do
		local node = nodeOf(id, version)
		-- Rewards of quests are points as well. Where the player had a choice the game does not say which one it was: left out
		local reward = tostring(id):lower():match("^questflag")
		if reward and not (node and tree.nodes[node] and not tree.nodes[node].options) then
			node = nil
		elseif node and tree.nodes[node] then
			nodes[#nodes + 1] = node
			local set = params.weaponSets and tonumber(params.weaponSets[id])
			if set == 1 or set == 2 then table.insert(sets[set], node) end
		else
			unknown[#unknown + 1] = id
		end
	end
	notes[#notes + 1] = unknownNote(unknown, "passives")
	local class, ascend = classOf(tree, params, nodes)

	local out = { '<?xml version="1.0" encoding="UTF-8"?>', "<PathOfBuilding2>" }
	local function add(text, ...) out[#out + 1] = select("#", ...) > 0 and string.format(text, ...) or text end
	add('<Build level="%d" targetVersion="0_1" characterLevelAutoMode="false" className="%s" ascendClassName="%s" mainSocketGroup="1" viewMode="ITEMS">',
		params.level or 1, escape(class.name), escape(ascend and ascend.name or "None"))
	local monsters, unknownSummons = { }, { }
	for kind, list in pairs(params.monsters or { }) do
		monsters[kind] = { }
		for _, path in ipairs(list) do
			local id = monsterOf(path)
			if id then
				table.insert(monsters[kind], id)
				add('<%s id="%s"/>', kind == "beast" and "BeastCompanion" or "Spectre", escape(id))
			end
		end
	end
	add("</Build>")

	add('<Items activeItemSet="1" showStatDifferences="true">')
	local slots, sockets, count = { }, { }, 0
	for _, item in ipairs(params.items or { }) do
		count = count + 1
		add('<Item id="%d">\n%s\n</Item>', count, escape(withSkills(item.text)))
		slots[#slots + 1] = string.format('<Slot name="%s" itemId="%d"/>', escape(item.slot), count)
	end
	for _, item in ipairs(params.jewels or { }) do
		local node = tonumber(item.node) or item.x and tree.jewelSlots and tree.jewelSlots[item.x + 1]
		if node then
			count = count + 1
			add('<Item id="%d">\n%s\n</Item>', count, escape(item.text))
			sockets[#sockets + 1] = string.format('<Socket nodeId="%d" itemId="%d"/>', node, count)
		end
	end
	add('<ItemSet id="1" title="Default" weaponSet="%d">', params.weaponSet == 2 and 2 or 1)
	for _, line in ipairs(slots) do add((line:gsub("%%", "%%%%"))) end
	add("</ItemSet></Items>")

	add('<Skills activeSkillSet="1" defaultGemLevel="normalMaximum" defaultGemQuality="0"><SkillSet id="1" title="Default">')
	local groups, noGem = { }, { }
	for _, gem in ipairs(params.gems or { }) do
		local line = gemLine(gem, monsters, unknownSummons)
		if line then
			add('<Skill enabled="true" mainActiveSkill="1" mainActiveSkillCalcs="1" set1="true" set2="true" set3="true">')
			add((line:gsub("%%", "%%%%")))
			for _, support in ipairs(gem.supports or { }) do
				local one = gemLine(support, monsters, unknownSummons)
				if one then add((one:gsub("%%", "%%%%"))) else noGem[#noGem + 1] = support.id end
			end
			add("</Skill>")
			groups[#groups + 1] = gem.id
		else
			noGem[#noGem + 1] = gem.id
		end
	end
	notes[#notes + 1] = unknownNote(noGem, "gems")
	add("</SkillSet></Skills>")

	add('<Tree activeSpec="1"><Spec title="Default" treeVersion="%s" classInternalId="%d" classId="%d" ascendancyInternalId="%s" ascendClassId="%d" secondaryAscendClassId="nil" masteryEffects="" nodes="%s">',
		version, class.integerId or 0, class.integerId or 0, escape(ascend and ascend.internalId or ""), ascend and 1 or 0, table.concat(nodes, ","))
	for i = 1, 2 do
		if #sets[i] > 0 then add('<WeaponSet%d nodes="%s"/>', i, table.concat(sets[i], ",")) end
	end
	add("<Sockets>" .. table.concat(sockets, "") .. "</Sockets></Spec></Tree>")
	add("</PathOfBuilding2>")
	return table.concat(out, "\n"), nodes, unknownSummons
end

local function customMods(text)
	local set = build.configTab.configSets[build.configTab.activeConfigSetId]
	set.customModsList = { { title = "Equipment Check", enabled = true, text = text } }
	build.configTab:BuildModList()
	api.recalc()
end

local function damageStat(output)
	return (output.ArmyBestDPS or 0) > 0 and "ArmyBestDPS" or (output.ComboDPS or 0) > 0 and "ComboDPS" or (output.CombinedDPS or 0) > 0 and "CombinedDPS" or "TotalDPS"
end

-- The skill with the most damage, or the wanted one. Some skills have several parts and ways to deal damage
-- (projectile, explosion), those are tried as well.
-- "known" is the result of the last time: as long as the gems do not change it saves trying everything.
local function chooseMain(wish, known)
	local best, value, list, army = nil, -1, { }, false
	local function set(group, index, active, skill, part)
		build.mainSocketGroup = index
		build.calcsTab.input.skill_number = index
		group.mainActiveSkill, group.mainActiveSkillCalcs = active, active
		local from = skill and skill.activeEffect and skill.activeEffect.srcInstance
		if from and part then
			from.statSet = from.statSet or { }
			from.statSet[skill.activeEffect.grantedEffect.id] = part
		end
		api.recalc()
	end
	if known and known.index then
		local group = build.skillsTab.socketGroupList[known.index]
		local skill = group and (group.displaySkillList or { })[known.active]
		if skill then
			set(group, known.index, known.active, skill, known.part)
			if api.summary().mainSkillName == known.name then return known.name, nil, known end
		end
	end
	for index, group in ipairs(build.skillsTab.socketGroupList) do
		-- Explosions and thorns come on the side, they are no skill anyone picks gear for
		local skills = group.enabled and group.source ~= "Explode" and group.source ~= "Thorns" and group.displaySkillList or { }
		local highest
		for active = 1, #skills do
			local skill = skills[active]
			local effect = skill.activeEffect.grantedEffect
			-- Minions count as a whole army: it is the same no matter which of them is selected
			local unit = effect.skillTypes and (effect.skillTypes[SkillType.Minion] or effect.skillTypes[SkillType.CreatesMinion])
			local parts = unit and army and 0 or math.max(1, math.min(6, #(effect.statSets or { })))
			for part = 1, parts do
				set(group, index, active, skill, part)
				local summary = api.summary()
				local stat = damageStat(summary.output)
				local now = tonumber(summary.output[stat]) or 0
				-- "Command" and the like show the same army once more
				local again = stat == "ArmyBestDPS" and army
				if not again and summary.mainSkillName and now > 0 and now < math.huge and (not highest or now > highest.damage) then
					highest = { name = summary.mainSkillName, damage = now, stat = stat, index = index, active = active, part = part }
				end
				if stat == "ArmyBestDPS" then army = true break end
			end
			-- The list is created anew during the calculation
			skills = group.displaySkillList or skills
		end
		if highest then
			set(group, index, highest.active, skills[highest.active], highest.part)
			list[#list + 1] = highest
			local now = wish and highest.name == wish and math.huge or highest.damage
			if now > value then best, value = highest, now end
		end
	end
	if best then
		local group = build.skillsTab.socketGroupList[best.index]
		set(group, best.index, best.active, (group.displaySkillList or { })[best.active], best.part)
	end
	table.sort(list, function(a, b) return a.damage > b.damage end)
	return best and best.name, list, best
end

-- Compares with the values from the game and evens out differences with custom mods. Attributes first, life and shield
-- depend on them. Percentage increases amplify the correction, so every step is followed by measuring what it did.
local function calibrate(stats)
	local rows, lines = { }, { }
	local function read()
		local output = build.calcsTab.mainOutput
		for _, row in ipairs(rows) do row.now = tonumber(output[row.stat]) or 0 end
	end
	for index, one in ipairs(COMPARE) do
		local want = tonumber(stats[one[1]])
		if want then rows[#rows + 1] = { name = one[1], stat = one[2], text = one[3], game = want, first = index <= 3, total = 0, gain = 1 } end
	end
	read()
	for _, row in ipairs(rows) do row.pob = row.now end
	for round = 1, 6 do
		local changed = false
		for _, row in ipairs(rows) do
			if row.step and row.step ~= 0 then row.gain = math.min(20, math.max(0.2, (row.now - row.before) / row.step)) end
			row.before, row.step = row.now, 0
			local missing = row.game - row.now
			if row.first == (round == 1) or round > 2 then
				local step = missing / row.gain
				-- Careful at the first attempt: how strongly the mod works is not known yet
				if not row.tried and not row.first and (row.name == "es" or row.name == "life") then step = step / 4 end
				row.tried = true
				step = step >= 0 and math.floor(step + 0.5) or -math.floor(0.5 - step)
				if step ~= 0 and math.abs(missing) >= 1 then row.step, row.total, changed = step, row.total + step, true end
			end
		end
		if changed then
			lines = { }
			for _, row in ipairs(rows) do
				if row.total ~= 0 then lines[#lines + 1] = string.format(row.text, row.total) end
			end
			customMods(table.concat(lines, "\n"))
			read()
		elseif round > 2 then
			break
		end
	end
	local out = { }
	for _, row in ipairs(rows) do out[#out + 1] = { name = row.name, game = row.game, pob = row.pob, after = row.now } end
	return out, lines
end

-- PoB creates skills from ascendancy and weapon itself, but without the supports the player put into them.
-- Those are in our own group: move them over and remove the duplicate group.
local function mergeGranted()
	local groups, gone = build.skillsTab.socketGroupList, { }
	for _, granted in ipairs(groups) do
		local source = granted.source and granted.gemList[1]
		if source and source.skillId then
			for index, own in ipairs(groups) do
				local first = own.gemList[1]
				if not own.source and not gone[own] and first and first.skillId == source.skillId then
					for i = 2, #own.gemList do table.insert(granted.gemList, own.gemList[i]) end
					gone[own] = true
					break
				end
			end
		end
	end
	local changed = false
	for index = #groups, 1, -1 do
		if gone[groups[index]] then
			table.remove(groups, index)
			changed = true
		end
	end
	if changed then
		build.mainSocketGroup, build.calcsTab.input.skill_number = 1, 1
		for _, group in ipairs(groups) do build.skillsTab:ProcessSocketGroup(group) end
		api.recalc()
	end
end

-- The worn items as they were measured last, by slot. Hundreds of items are compared with the same one.
local wornCache = { }

-- An item tried in the main hand takes both hands for Path of Building if its type is missing from weaponTypeInfo, and
-- Sceptres are: the Focus or shield in the other hand was left out. Sceptres have no weapon data, so only that check reads it.
local function sceptreTakesOneHand()
	if data and data.weaponTypeInfo and not data.weaponTypeInfo.Sceptre then data.weaponTypeInfo.Sceptre = { oneHand = true, melee = false, label = "Sceptre" } end
end

api.register("plugin.load", function(params)
	local notes = { }
	wornCache = { }
	sceptreTakesOneHand()
	currentLevel = tonumber(params.level) or 1
	local xml, nodes, unknownSummons = buildXml(params, notes)
	local function load()
		api.handlers["build.loadXml"]({ xml = xml, name = "Equipment Check" })
		local lost = 0
		for _, node in ipairs(nodes) do
			if not build.spec.allocNodes[node] then lost = lost + 1 end
		end
		return lost
	end
	local lost = load()
	-- Which passive belongs to which weapon set only the build plan knows. The plan of another character
	-- assigns points others depend on, and half the tree is cut off: then better without
	if lost > 0 and next(params.weaponSets or { }) then
		params.weaponSets, notes = nil, { }
		xml, nodes = buildXml(params, notes)
		lost = load()
	end
	if lost > 0 then notes[#notes + 1] = lost .. " of " .. #nodes .. " passives not connected" end
	mergeGranted()
	for name, value in pairs(params.config or { }) do build.configTab.input[name] = value end
	if params.config then customMods("") end
	local compare, lines = { }, { }
	if params.stats then compare, lines = calibrate(params.stats) end
	local name, skills, choice = chooseMain(params.main, params.choice)
	local summary = api.summary()
	local stat = damageStat(summary.output)
	collectgarbage("collect")
	collectgarbage("collect")
	return {
		memory = math.floor(collectgarbage("count") / 1024),
		class = summary.className, ascendancy = summary.ascendClassName, skill = name, skills = skills and api.array(skills) or nil, choice = choice, stat = stat,
		damage = summary.output[stat], pool = summary.output.TotalEHP, minions = summary.output.ArmyElementalMaximumHitTaken,
		unknownSummons = #unknownSummons > 0 and unknownSummons[1] or nil,
		compare = api.array(compare), fixed = api.array(lines), notes = api.array(notes),
		xml = params.export and build:SaveDB("plugin") or nil,
	}
end)

local function made(text)
	local item = new("Item"):Item(withSkills(text))
	item:BuildModList()
	return item
end

local function unreadOf(item)
	local count = 0
	for _, line in ipairs(item.explicitModLines) do
		if line.extra then count = count + 1 end
	end
	return count
end

local function percent(a, b)
	a, b = tonumber(a) or 0, tonumber(b) or 0
	return b > 0 and (a / b - 1) * 100 or 0
end

-- One item in its slot: { sure, guess, open }, see plugin_uniques.lua.
local function measure(calc, slot, text)
	local item = made(text)
	if not item.base then return nil, "unknown base" end
	local sure, guess, open, drawback = uniques.measure(calc, slot, item)
	if not sure then return nil, "no result" end
	return { sure = sure, guess = guess, open = open, drawback = drawback, unread = uniques.isUnique(item) and #open or unreadOf(item) }
end

local function missing(output, name) return (tonumber(output["Req" .. name]) or 0) - (tonumber(output[name]) or 0) end

-- Put items into their slot one after the other and measure the change.
api.register("plugin.check", function(params)
	api.requireBuild()
	local calc, reference = api.calculator()
	local damage = damageStat(reference)
	local plain = { sure = reference, guess = reference, open = { }, unread = 0 }
	local out = { }
	local function change(after, base)
		return percent(after[damage], base[damage]), percent(after.TotalEHP, base.TotalEHP), percent(after.ArmyElementalMaximumHitTaken, base.ArmyElementalMaximumHitTaken)
	end
	-- Items to try with the Sceptre in the other hand come last and share one switch
	local switched = { }
	local function tryOne(one, calc)
		local slot = one.slot == uniques.OTHER_HAND and "Weapon 1" or one.slot
		-- The comparison is with the old item put in the same way: some values change by the act of replacing alone
		local base = plain
		if one.old then
			local known = wornCache[slot]
			if not known or known.text ~= one.old then
				local ok, before = pcall(measure, calc, slot, one.old)
				known = { text = one.old, result = ok and before or plain }
				wornCache[slot] = known
			end
			base = known.result
		end
		local row = { key = one.key }
		local ok, after, problem = pcall(measure, calc, slot, one.text)
		if ok and after then
			row.damage, row.pool, row.minions = change(after.sure, base.sure)
			-- Effects that depend on the fight, on either side
			if after.guess ~= after.sure or base.guess ~= base.sure then
				local guess = { }
				guess.damage, guess.pool, guess.minions = change(after.guess, base.guess)
				row.guess = guess
			end
			-- Only report what is newly missing because of the swap
			for _, name in ipairs({ "Str", "Dex", "Int" }) do
				local short = missing(after.sure, name)
				if short > 0 and short > missing(base.sure, name) then row.unusable, row.short = true, math.max(row.short or 0, math.ceil(short)) end
			end
			local left = tonumber(after.sure.SpiritUnreserved) or 0
			if left < 0 and left < (tonumber(base.sure.SpiritUnreserved) or 0) then row.spirit = math.ceil(-left) end
			row.unread, row.oldUnread = after.unread, base.unread
			row.open = #after.open > 0 and api.array(after.open) or nil
			row.drawback = after.drawback or nil
			row.oldOpen = #base.open > 0 and api.array(base.open) or nil
		else
			row.error = "item: " .. tostring(ok and problem or after)
		end
		out[#out + 1] = row
	end
	for _, one in ipairs(params.list or { }) do
		if one.slot == uniques.OTHER_HAND then switched[#switched + 1] = one else tryOne(one, calc) end
	end
	if #switched > 0 then
		-- What is worn has to be measured before the hands change
		if switched[1].old and not (wornCache["Weapon 1"] and wornCache["Weapon 1"].text == switched[1].old) then
			local ok, before = pcall(measure, calc, "Weapon 1", switched[1].old)
			wornCache["Weapon 1"] = { text = switched[1].old, result = ok and before or plain }
		end
		local done = #out
		local ok, problem = uniques.withOtherHand(function()
			local there = api.calculator()
			for _, one in ipairs(switched) do tryOne(one, there) end
		end)
		if not ok then
			for index = #out - done + 1, #switched do out[#out + 1] = { key = switched[index].key, error = "other hand: " .. tostring(problem) } end
		end
	end
	return { stat = damage, rows = api.array(out) }
end)

-- Only for tests: read a finished build the way the plugin would see it in the game.
api.register("plugin.take", function()
	api.requireBuild()
	local spec = build.spec
	local ids = require("passive_ids")[spec.treeVersion] or { }
	local out = { treeVersion = spec.treeVersion, weaponSet = build.itemsTab.activeItemSet.weaponSet, level = build.characterLevel, passives = { }, weaponSets = api.object({ }), gems = { }, items = { }, jewels = { }, stats = { } }
	for id, node in pairs(spec.allocNodes) do
		local name = ids[id] or "#" .. id
		out.passives[#out.passives + 1] = name
		if (node.allocMode or 0) > 0 then out.weaponSets[name] = node.allocMode end
	end
	table.sort(out.passives)
	out.monsters = { spectre = api.array({ }), beast = api.array({ }) }
	local ascend = spec.curAscendClass
	out.ascendancy = ascend and ascend.internalId or nil
	for _, group in ipairs(build.skillsTab.socketGroupList) do
		if group.enabled and (not group.source or group.source:match("^Tree") or group.source:match("^Item")) then
			local skill, supports = nil, { }
			for _, gem in ipairs(group.gemList) do
				if gem.enabled and gem.gemData and gem.gemData.gameId then
					local one = { id = gem.gemData.gameId, level = gem.level, quality = gem.quality }
					local kind = summonKind(gem.gemData.gameId)
					if kind and gem.skillMinion then table.insert(out.monsters[kind], gem.skillMinion) end
					if gem.gemData.grantedEffect and gem.gemData.grantedEffect.support then
						supports[#supports + 1] = one
					elseif skill then
						out.gems[#out.gems + 1] = one
					else
						skill = one
						out.gems[#out.gems + 1] = one
					end
				end
			end
			if skill then skill.supports = api.array(supports) end
		end
	end
	for _, slot in ipairs(build.itemsTab.orderedSlots) do
		local item = build.itemsTab.items[slot.selItemId]
		if item and not slot.nodeId and not slot.slotName:match("Set 3") then
			out.items[#out.items + 1] = { slot = slot.slotName, text = item:BuildRaw() }
		end
	end
	for node, id in pairs(spec.jewels) do
		local item = build.itemsTab.items[id]
		if item and spec.allocNodes[node] then out.jewels[#out.jewels + 1] = { node = node, text = item:BuildRaw() } end
	end
	for _, row in ipairs(COMPARE) do out.stats[row[1]] = tonumber(build.calcsTab.mainOutput[row[2]]) or 0 end
	out.testConfig = api.object({ })
	for name, value in pairs(build.configTab.input) do out.testConfig[name] = value end
	return out
end)
