-- Build lifecycle: create, load, save, summary, class and level.
local api = require("api.init")
local overlay = require("overlay")

local m_floor = math.floor

local function classList(tree)
	local list = { }
	for classId, class in pairs(tree.classes) do
		local ascendancies = { }
		for ascendId, ascend in pairs(class.classes) do
			if ascendId > 0 then
				ascendancies[#ascendancies + 1] = { id = ascendId, name = ascend.name }
			end
		end
		table.sort(ascendancies, function(a, b) return a.id < b.id end)
		list[#list + 1] = {
			id = classId,
			name = class.name,
			startNodeId = class.startNodeId,
			baseStr = class.base_str, baseDex = class.base_dex, baseInt = class.base_int,
			ascendancies = api.array(ascendancies),
		}
	end
	table.sort(list, function(a, b) return a.id < b.id end)
	return list
end

-- The desktop top bar shows "used / max" pairs in one formatted string. Reading the
-- numbers back out of it keeps us in step with upstream instead of copying the maths.
local function readPoints()
	local display = build.controls.pointDisplay
	local text = api.strip(display and display.str or "")
	local pairsFound = { }
	for used, max in text:gmatch("(%d+)%s*/%s*(%d+)") do
		pairsFound[#pairsFound + 1] = { used = tonumber(used), max = tonumber(max) }
	end
	local points = { weaponSets = api.array() }
	if #pairsFound >= 2 then
		points.passives = pairsFound[1]
		points.ascendancy = pairsFound[#pairsFound]
		for i = 2, #pairsFound - 1 do
			points.weaponSets[#points.weaponSets + 1] = pairsFound[i]
		end
	end
	points.hint = display and display.req and api.strip(display.req) or nil
	return points
end

local function statRows()
	local rows = { }
	for _, row in ipairs(build.controls.statBox.list) do
		if row[1] or row[2] then
			rows[#rows + 1] = { label = row[1], value = row[2], small = (row.height or 16) < 16 or nil, center = row.align == "CENTER_X" or nil }
		else
			rows[#rows + 1] = { gap = true }
		end
	end
	-- What the main skill does together with a second one (combos.lua), right below its own DPS.
	local dps, combo = api.comboDPS()
	if dps then
		local at = 1
		for index, row in ipairs(rows) do
			if row.label and api.strip(row.label):match("^Hit DPS") then at = index + 1 end
		end
		table.insert(rows, at, { label = "^7Combo DPS:", value = "^7" .. formatNumSep(string.format("%.1f", dps)), key = "combo", hint = combo.title })
	end
	-- What all minions do together (army.lua), above the numbers of the one the engine shows.
	local army = api.armyDPS()
	if army then
		table.insert(rows, 1, { label = "^7Army DPS:", value = "^7" .. formatNumSep(string.format("%.1f", army)), key = "army", hint = "All minions together" })
		local tough = api.armyToughness()
		if tough then table.insert(rows, 2, { label = "^7Minion Elemental Max Hit:", value = "^7" .. formatNumSep(string.format("%d", tough)) }) end
		table.insert(rows, tough and 3 or 2, { gap = true })
	end
	return rows
end

-- Raw numbers for programmatic use (comparisons, the assistant). Only plain values.
local function numericOutput(output)
	local result = { }
	for key, value in pairs(output) do
		local kind = type(value)
		if kind == "number" then
			if value == value and value ~= math.huge and value ~= -math.huge then
				result[key] = value
			end
		elseif kind == "boolean" or kind == "string" then
			result[key] = value
		end
	end
	return api.object(result)
end
api.numericOutput = numericOutput

function api.summary(opts)
	api.requireBuild()
	local spec = build.spec
	local env = build.calcsTab.mainEnv
	local mainSkill = env and env.player and env.player.mainSkill
	local warnings = { }
	for _, line in ipairs(build.controls.warnings.lines or { }) do
		warnings[#warnings + 1] = api.strip(line)
	end
	local result = {
		name = build.buildName,
		level = build.characterLevel,
		levelAuto = build.characterLevelAutoMode,
		classId = spec.curClassId,
		className = spec.curClassName,
		ascendClassId = spec.curAscendClassId,
		ascendClassName = spec.curAscendClassName,
		treeVersion = spec.treeVersion,
		points = readPoints(),
		mainSocketGroup = build.mainSocketGroup,
		mainSkillName = mainSkill and mainSkill.activeEffect and mainSkill.activeEffect.grantedEffect and mainSkill.activeEffect.grantedEffect.name or nil,
		stats = api.array(statRows()),
		warnings = api.array(warnings),
		revision = build.outputRevision,
	}
	if not opts or opts.output ~= false then
		result.output = numericOutput(build.calcsTab.mainOutput)
		result.output.ComboDPS = api.comboDPS()
		result.output.ArmyDPS = api.armyDPS()
		result.output.ArmyBestDPS = api.armyBestDPS()
		result.output.ArmyElementalMaximumHitTaken = api.armyToughness()
	end
	return result
end

api.register("sys.info", function()
	local versions = { }
	for _, version in ipairs(treeVersionList) do
		versions[#versions + 1] = { id = version, name = treeVersions[version].display }
	end
	return {
		pobVersion = launch.versionNumber,
		latestTreeVersion = latestTreeVersion,
		treeVersions = versions,
		classes = classList(main:LoadTree(latestTreeVersion)),
		bootSeconds = api.bootSeconds,
		variant = overlay.name and { name = overlay.name, title = overlay.title, about = overlay.about, applied = api.array(overlay.applied), skipped = api.array(overlay.skipped) } or nil,
		memoryMB = m_floor(collectgarbage("count") / 1024),
	}
end)

api.register("build.new", function(params)
	if GlobalCache and GlobalCache.cachedData then
		wipeGlobalCache()
	end
	main:SetMode("BUILD", false, params.name or "New build")
	api.frame()
	api.drainPopups()
	if params.classId then
		build.spec:SelectClass(params.classId)
	end
	if params.ascendClassId then
		build.spec:SelectAscendClass(params.ascendClassId)
	end
	if params.level then
		build.characterLevel = math.min(math.max(m_floor(params.level), 1), 100)
		build.characterLevelAutoMode = false
		build.configTab:BuildModList()
	end
	api.recalc()
	return api.summary()
end)

api.register("build.loadXml", function(params)
	if type(params.xml) ~= "string" or #params.xml < 20 then
		api.fail("That does not look like a Path of Building build.", "bad_build")
	end
	if not params.xml:find("<PathOfBuilding2", 1, true) then
		if params.xml:find("<PathOfBuilding[%s>]") then
			api.fail("This build is for Path of Exile 1. This tool only reads Path of Exile 2 builds.", "poe1_build")
		end
		api.fail("That does not look like a Path of Building build.", "bad_build")
	end
	if GlobalCache and GlobalCache.cachedData then
		wipeGlobalCache()
	end
	-- convertBuild = true: bring older builds to the current calculation version right away
	-- instead of opening the desktop conversion dialog.
	main:SetMode("BUILD", false, params.name or "Imported build", params.xml, true)
	api.frame()
	local notices = api.drainPopups()
	if main.mode ~= "BUILD" or not build.spec then
		api.fail("The build could not be loaded.", "bad_build")
	end
	api.recalc()
	local summary = api.summary()
	summary.notices = api.array(notices)
	return summary
end)

api.register("build.saveXml", function()
	api.requireBuild()
	local xml = build:SaveDB("web")
	if not xml then
		api.checkPrompt()
		api.fail("The build could not be saved.", "save_failed")
	end
	return { xml = xml, name = build.buildName }
end)

api.register("build.summary", function(params)
	return api.summary(params)
end)

api.register("build.setName", function(params)
	api.requireBuild()
	build.buildName = tostring(params.name or ""):sub(1, 120)
	return { name = build.buildName }
end)

api.register("build.setLevel", function(params)
	api.requireBuild()
	if params.auto then
		build.characterLevelAutoMode = true
	else
		build.characterLevel = math.min(math.max(m_floor(tonumber(params.level) or 1), 1), 100)
		build.characterLevelAutoMode = false
		build.controls.characterLevel:SetText(build.characterLevel)
	end
	build.controls.levelScalingButton.label = build.characterLevelAutoMode and "Auto" or "Manual"
	build.configTab:BuildModList()
	build.modFlag = true
	api.recalc()
	return api.summary()
end)

-- Changing class resets the tree unless the new class start is already connected,
-- exactly like the desktop app. `force` stands for clicking "Continue" in its dialog.
api.register("build.setClass", function(params)
	api.requireBuild()
	local spec = build.spec
	local classId = tonumber(params.classId)
	if not classId or not spec.tree.classes[classId] then
		api.fail("Unknown class.", "bad_class")
	end
	if classId ~= spec.curClassId then
		local wouldReset = spec:CountAllocNodes() > 0 and not spec:IsClassConnected(classId)
		if wouldReset and not params.force then
			return { needsConfirm = true, reason = "reset_tree" }
		end
		spec:SelectClass(classId)
		spec:AddUndoState()
		build.treeTab.viewer.searchStrCached = ""
	end
	if params.ascendClassId ~= nil then
		spec:SelectAscendClass(tonumber(params.ascendClassId) or 0)
		spec:AddUndoState()
	end
	api.recalc()
	return api.summary()
end)

api.register("build.setAscendancy", function(params)
	api.requireBuild()
	local spec = build.spec
	local ascendClassId = tonumber(params.ascendClassId) or 0
	local class = spec.tree.classes[spec.curClassId]
	if not class.classes[ascendClassId] then
		api.fail("This class has no such ascendancy.", "bad_ascendancy")
	end
	spec:SelectAscendClass(ascendClassId)
	spec:AddUndoState()
	api.recalc()
	return api.summary()
end)

api.register("build.notes.get", function()
	api.requireBuild()
	return { text = build.notesTab.controls.edit.buf or "" }
end)

api.register("build.notes.set", function(params)
	api.requireBuild()
	build.notesTab.controls.edit:SetText(tostring(params.text or ""))
	build.notesTab.modFlag = true
	return { ok = true }
end)
