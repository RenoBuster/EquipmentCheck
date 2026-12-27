-- Combos: what two skills do together, which the original calculation leaves out.
--
-- The original calculator rates one skill at a time. Here both skills of a combo are rated by it
-- (damage per hit, use time, costs, chains, duration, all with the build's supports, passives,
-- gear and config), and model/plant_trigger.lua works out what happens when they are used in turn.
--
-- Where the numbers come from is kept apart on purpose and reported with every result:
--   "game data"     a stat in the skill's own data
--   "calculator"    output of the original engine for this build
--   "patch notes"   stated by the developers, not in the data
--   assumptions     not stated anywhere; listed in words, with the range they span
-- The original output is never changed; the result is an additional value, ComboDPS.
local api = require("api.init")

local here = (os.getenv("POB_ENGINE_PATH") or "."):gsub("\\", "/")
package.path = here .. "/model/?.lua;" .. package.path
local model = require("plant_trigger")

local s_format = string.format

-- ---------------------------------------------------------------- reading a skill

local function statsOf(skill, part)
	local effect = skill.activeEffect
	local statSet = effect.grantedEffect.statSets[part]
	if not statSet then
		return { }
	end
	local ok, stats = pcall(calcLib.buildSkillInstanceStats, effect, effect.grantedEffect, statSet, build.calcsTab.mainEnv.useAltGemQualityStats)
	return ok and stats or { }
end

local function partLabelled(skill, label)
	for index, statSet in ipairs(skill.activeEffect.grantedEffect.statSets) do
		if statSet.label == label then return index end
	end
end

local function partWithStat(skill, stat)
	for index in ipairs(skill.activeEffect.grantedEffect.statSets) do
		if statsOf(skill, index)[stat] then return index end
	end
end

-- Rate one part of one skill with the original calculator, as if its group were the main skill.
-- Same steps the engine takes for its Full DPS. `override` is the engine's own what-if table.
local function rate(ref, part, override)
	local index
	for i, group in ipairs(build.skillsTab.socketGroupList) do
		if group == ref.group then index = i end
	end
	if not index then
		return nil
	end
	local calcs = build.calcsTab.calcs
	local trial = { }
	for key, value in pairs(override or { }) do trial[key] = value end
	trial.mainSocketGroup = index
	trial.weaponSet = ref.group.usingSkillSet
	-- Which part of a skill is calculated is a setting on the gem.
	local gem = ref.gem
	local previous = gem and gem.statSet
	if gem then
		local selected = { }
		for key, value in pairs(previous or { }) do selected[key] = value end
		selected[ref.effectId] = part
		gem.statSet = selected
	end
	local ok, result = pcall(function()
		local env = calcs.initEnv(build, "CALCULATOR", trial)
		env.triggerSourceCache = { }
		for _, skill in ipairs(env.player.activeSkillList) do
			if skill.socketGroup == ref.group and skill.activeEffect.grantedEffect.id == ref.effectId then
				env.player.mainSkill = skill
				calcs.perform(env, true)
				if skill.activeEffect.statSet.skillFlags and skill.activeEffect.statSet.skillFlags.disable then
					return nil
				end
				return { env.player.output, skill }
			end
		end
	end)
	if gem then gem.statSet = previous end
	if not ok then
		ConPrintf("%s could not be calculated: %s", ref.name, tostring(result))
		return nil
	end
	if result then
		return result[1], result[2]
	end
end

local function number(value)
	return type(value) == "number" and value == value and math.abs(value) ~= math.huge and value or nil
end

-- Damage to one target per use, and how long a use takes.
local function perUse(output)
	local speed = output and (number(output.HitSpeed) or number(output.Speed))
	if not speed or speed <= 0 then
		return nil
	end
	return (number(output.TotalDPS) or 0) / speed, 1 / speed
end

-- ---------------------------------------------------------------- the combos

local function fact(label, value, source)
	return { label = label, value = value, source = source }
end

-- Each kind finds its two skills by what the game data says about them and turns them into the
-- parameters of the model. `measure` returns nil when something needed is missing.
local KINDS = { }

-- Arrows that stay in the ground and burst whenever a Chaining Lightning beam chains to them.
KINDS[#KINDS + 1] = {
	id = "lightning-rods",
	object = "arrow", objects = "arrows",
	isPlanter = function(skill)
		-- Shockchain Arrow leaves such an arrow too, but only after its last chain and with damage
		-- of its own; the data does not say enough to place it in a rotation.
		return #skill.activeEffect.grantedEffect.statSets == 1 and statsOf(skill, 1).lightning_rod_number_of_chains_allowed
	end,
	isTrigger = function(skill)
		return statsOf(skill, 1).skill_lightning_rod_burst_delay_ms_override_on_damaging_lightning_rod
			and statsOf(skill, 1).lightning_arrow_maximum_number_of_extra_targets
			and partWithStat(skill, "number_of_chains")
	end,
	measure = function(combo, override)
		local planter, trigger = combo.planter, combo.trigger
		local rod, rodSkill = rate(planter, 1, override)
		local arrow, arrowSkill = rate(trigger, 1, override)
		local beam = rate(trigger, partWithStat(trigger.skill, "number_of_chains"), override)
		local burst, plantTime = perUse(rod)
		local direct, triggerTime = perUse(arrow)
		if not burst or not direct or not beam then
			return nil
		end
		local rodStats, arrowStats = statsOf(rodSkill, 1), statsOf(arrowSkill, 1)
		local limit, charges = rodStats.number_of_lightning_rods_allowed, rodStats.lightning_rod_number_of_chains_allowed
		local beams, chains = arrowStats.lightning_arrow_maximum_number_of_extra_targets, math.floor(number(beam.ChainMax) or 0)
		local delay = arrowStats.skill_lightning_rod_burst_delay_ms_override_on_damaging_lightning_rod / 1000
		local duration = number(rod.Duration) or (rodStats.base_skill_effect_duration or 0) / 1000
		local extraBurst = math.min((rodStats["lightning_rod_%_chance_for_additional_burst_on_landing"] or 0) / 100, 1)
		local perPlant = math.max(number(rod.ProjectileCount) or 1, 1)
		local reach = beams * chains
		if limit < 1 or charges < 1 or reach < 1 or duration <= 0 then
			return nil
		end
		return {
			outputs = { planter = rod, trigger = arrow },
			params = {
				plantTime = plantTime, triggerTime = triggerTime, perPlant = perPlant, limit = limit, charges = charges, duration = duration, delay = delay,
				reach = reach, landingHits = 1 + extraBurst, landingDamage = burst, burstDamage = burst, triggerDamage = direct,
			},
			facts = {
				fact("Damage of one burst", burst, "calculator"),
				fact(planter.name .. " arrows per use", perPlant, "calculator"),
				fact("Arrows active at once, at most", limit, "game data"),
				fact("Bursts before an arrow is used up", charges, "game data"),
				fact("Arrow duration in seconds", duration, "calculator"),
				fact("Extra bursts on landing", extraBurst, "game data"),
				fact("Beams per " .. trigger.name .. " hit", beams, "game data"),
				fact("Chains per beam", chains, "calculator"),
				fact("Seconds from being chained to until the burst", delay, "game data"),
			},
			assumptions = {
				s_format("One %s hit sets off up to %d arrows: %d beams with %d chains each. The first hit of a beam is not counted, because the text only says that beams chain to the arrows.", trigger.name, reach, beams, chains),
				"Beams are fired even when the target stands alone. The game text speaks of beams at nearby enemies and says nothing about a lone target.",
				"No arrow is set off twice by the same hit (patch notes 0.5.0: several beams no longer chain onto the same target).",
				"All arrows stand close enough to the target, and bursts of several arrows hit it independently. The data names no limit for that, unlike for Rain of Arrows.",
			},
			notIncluded = {
				"Beams that chain from an arrow back to the target.",
				"Further enemies, walls or extra " .. trigger.name .. " projectiles that would fire more beams.",
				"Ailments such as Ignite or Poison.",
			},
			variants = {
				{ label = "Beams can hit an arrow first, then chain", change = { reach = beams * (chains + 1) } },
				perPlant > 1 and { label = "Only one arrow per use lands near the target", change = { perPlant = 1 } } or false,
				{ label = "Half of the bursts miss the target", change = { hitShare = 0.5 } },
				{ label = "Three in four bursts miss the target", change = { hitShare = 0.25 } },
				{ label = "A lone target gets no beams at all", change = { reach = 0 } },
			},
		}
	end,
}

-- Gas clouds that a Detonator skill sets off.
KINDS[#KINDS + 1] = {
	id = "gas-clouds",
	object = "cloud", objects = "clouds",
	isPlanter = function(skill)
		local types = skill.activeEffect.grantedEffect.skillTypes
		return partLabelled(skill, "Explosion") and partLabelled(skill, "Arrow") and (partLabelled(skill, "Poison Cloud") or partLabelled(skill, "Gas Cloud")) and types[SkillType.Attack]
	end,
	isTrigger = function(skill)
		local types = skill.activeEffect.grantedEffect.skillTypes
		return SkillType.Detonator and types[SkillType.Detonator] and not types[SkillType.Minion] and not skill.minion and not skill.skillData.triggered and not skill.triggeredBy
	end,
	measure = function(combo, override)
		local planter, trigger = combo.planter, combo.trigger
		local cloudPart = partLabelled(planter.skill, "Poison Cloud") or partLabelled(planter.skill, "Gas Cloud")
		local arrow = rate(planter, partLabelled(planter.skill, "Arrow"), override)
		local cloud, cloudSkill = rate(planter, cloudPart, override)
		local explosion = rate(planter, partLabelled(planter.skill, "Explosion"), override)
		local detonator = rate(trigger, 1, override)
		local landing, plantTime = perUse(arrow)
		local burst = perUse(explosion)
		local direct, triggerTime = perUse(detonator)
		if not landing or not burst or not direct or not cloud then
			return nil
		end
		-- A cooldown would leave time for other things in between; that is a different rotation.
		if (number(arrow.Cooldown) or 0) > 0 or (number(detonator.Cooldown) or 0) > 0 then
			return nil, "cooldown"
		end
		local cloudStats = statsOf(cloudSkill, cloudPart)
		local duration = number(cloud.Duration) or (cloudStats.base_skill_effect_duration or 0) / 1000
		if duration <= 0 then
			return nil
		end
		local perPlant = math.max(number(arrow.ProjectileCount) or 1, 1)
		local stated = cloudStats.number_of_poison_cloud_allowed
		local limit = stated or math.ceil(duration / plantTime * perPlant)
		return {
			outputs = { planter = arrow, trigger = detonator },
			params = {
				plantTime = plantTime, triggerTime = triggerTime, perPlant = perPlant, limit = limit, charges = 1, duration = duration, delay = 0,
				reach = math.huge, landingHits = 1 / perPlant, landingDamage = landing, burstDamage = burst, triggerDamage = direct,
			},
			facts = {
				fact("Damage of one explosion", burst, "calculator"),
				fact("Damage of the arrow itself", landing, "calculator"),
				fact("Clouds per use", perPlant, "calculator"),
				fact("Clouds at once, at most", limit, stated and "game data" or "duration"),
				fact("Cloud duration in seconds", duration, "calculator"),
			},
			assumptions = {
				"One " .. trigger.name .. " sets off every cloud that is there, and the target stands in all of them.",
				"Explosions of several clouds hit the target independently. The data names no limit for that.",
			},
			notIncluded = { "Poison from the clouds.", "The area a cloud gains while it lasts.", "Clouds set off by Ignited enemies." },
			variants = {
				{ label = "Half of the explosions miss the target", change = { hitShare = 0.5 } },
				{ label = "Only one cloud reaches the target", change = { limit = 1 } },
			},
		}
	end,
}

-- ---------------------------------------------------------------- finding them in the build

local function refOf(skill)
	local effect = skill.activeEffect
	return { skill = skill, group = skill.socketGroup, gem = effect.srcInstance, effectId = effect.grantedEffect.id, name = effect.grantedEffect.name }
end

local function find()
	local env = build.calcsTab.mainEnv
	local found = { }
	if not env or not env.player or not env.player.activeSkillList then
		return found
	end
	for _, kind in ipairs(KINDS) do
		local planters, triggers, seen = { }, { }, { }
		for _, skill in ipairs(env.player.activeSkillList) do
			local group = skill.socketGroup
			local key = tostring(group) .. (skill.activeEffect and skill.activeEffect.grantedEffect.id or "")
			if group and group.enabled and not seen[key] and skill.activeEffect and skill.activeEffect.grantedEffect.statSets and not skill.activeEffect.grantedEffect.support then
				seen[key] = true
				if kind.isPlanter(skill) then planters[#planters + 1] = refOf(skill) end
				if kind.isTrigger(skill) then triggers[#triggers + 1] = refOf(skill) end
			end
		end
		for _, planter in ipairs(planters) do
			for _, trigger in ipairs(triggers) do
				if planter.group ~= trigger.group then
					found[#found + 1] = { kind = kind, planter = planter, trigger = trigger, title = trigger.name .. " + " .. planter.name }
				end
			end
		end
	end
	return found
end

-- The combos of the build as it stands, looked up once per calculation.
local cache = { }
local function combos()
	api.requireBuild()
	if cache.env ~= build.calcsTab.mainEnv then
		cache = { env = build.calcsTab.mainEnv, list = find() }
	end
	return cache.list
end

local function mainGroup()
	return build.skillsTab.socketGroupList[build.mainSocketGroup]
end

-- The combos the main skill takes part in.
local function mainCombos()
	local list, group = { }, mainGroup()
	for _, combo in ipairs(combos()) do
		if combo.planter.group == group or combo.trigger.group == group then list[#list + 1] = combo end
	end
	return list
end

local function comboDPS(combo, override)
	local ok, measured = pcall(combo.kind.measure, combo, override)
	if not ok then
		ConPrintf("Combo %s could not be calculated: %s", combo.title, tostring(measured))
	end
	if not ok or not measured then
		return nil
	end
	return model.best(measured.params).dps, measured
end

-- The best combo value of the main skill, or nil if it has none.
local function bestDPS(override)
	local best, bestCombo
	for _, combo in ipairs(mainCombos()) do
		local dps = comboDPS(combo, override)
		if dps and (not best or dps > best) then best, bestCombo = dps, combo end
	end
	return best, bestCombo
end

-- The main skill's combo value for the build as it stands. Calculated once per calculation.
function api.comboDPS()
	combos()
	if cache.dps == nil then
		local dps, combo = bestDPS()
		cache.dps, cache.combo = dps or false, combo
	end
	return cache.dps or nil, cache.combo
end

-- Some passives grant a skill (Infernal Hound, Demon Magus). The engine's what-if without such a
-- passive keeps the skill, so the passive would look worthless. Here the skill goes with it.
local function grantedBy(override)
	local groups = { }
	for node in pairs(override and override.removeNodes or { }) do
		for _, group in ipairs(build.skillsTab.socketGroupList) do
			if group.enabled and group.source == "Tree:" .. tostring(node.id) then groups[#groups + 1] = group end
		end
	end
	return groups
end

local function without(groups, run)
	if #groups == 0 then return run() end
	for _, group in ipairs(groups) do group.enabled = false end
	local ok, result = pcall(run)
	for _, group in ipairs(groups) do group.enabled = true end
	if not ok then error(result, 0) end
	return result
end

-- A weapon tried in the main hand takes the off-hand away, unless the engine's list of weapon kinds says it is held
-- in one hand. The Sceptre is missing there (it has no weapon data), so trying one on drops the Focus or shield
-- next to it, which the game does not. For the time of such a calculation the list gets what the item itself says.
-- Nothing else reads this entry: only weapons with weapon data are looked up in it otherwise.
local function oneHanded(override, run)
	local item = override and override.repItem
	local kind = item and item.base and item.base.type
	if not kind or data.weaponTypeInfo[kind] or not (item.base.tags and item.base.tags.onehand) then return run() end
	data.weaponTypeInfo[kind] = { oneHand = true, melee = false, label = kind }
	local ok, result = pcall(run)
	data.weaponTypeInfo[kind] = nil
	if not ok then error(result, 0) end
	return result
end

-- The engine's what-if calculator, with ComboDPS added to every output it returns. Builds
-- without a combo or an army get the engine's numbers as they are.
function api.calculator()
	local calcFunc, baseOutput = build.calcsTab:GetMiscCalculator()
	local dps, army = api.comboDPS(), api.armyDPS()
	if not dps and not army then
		return function(override, ...)
			local extra = { ... }
			return without(grantedBy(override), function() return oneHanded(override, function() return calcFunc(override, unpack(extra)) end) end)
		end, baseOutput
	end
	baseOutput.ComboDPS, baseOutput.ArmyDPS, baseOutput.ArmyBestDPS = dps, army, api.armyBestDPS()
	baseOutput.ArmyElementalMaximumHitTaken, baseOutput.ArmyManaPerSecond = api.armyToughness(), api.armyMana()
	return function(override, ...)
		local extra = { ... }
		return without(grantedBy(override), function()
			local output = oneHanded(override, function() return calcFunc(override, unpack(extra)) end)
			if dps then output.ComboDPS = bestDPS(override) or 0 end
			if army then
				local now, best, tough, mana = api.armyWhatIf(override, output)
				output.ArmyDPS, output.ArmyBestDPS, output.ArmyElementalMaximumHitTaken = now or 0, best or 0, tough or 0
				output.ArmyManaPerSecond = mana or 0
			end
			return output
		end)
	end, baseOutput
end

-- ---------------------------------------------------------------- the full report

local function round(value, digits)
	local scale = 10 ^ (digits or 0)
	return math.floor(value * scale + 0.5) / scale
end

local function report(combo)
	local dps, measured = comboDPS(combo)
	if not dps then
		return nil
	end
	local kind, planter, trigger = combo.kind, combo.planter, combo.trigger
	local params = measured.params
	local rotation = model.best(params)
	local alone = {
		trigger = number(measured.outputs.trigger.TotalDPS) or 0,
		planter = number(measured.outputs.planter.TotalDPS) or 0,
	}
	local bestAlone = math.max(alone.trigger, alone.planter)
	local mana = rotation.plantsPerSecond * (number(measured.outputs.planter.ManaCost) or 0) + rotation.triggersPerSecond * (number(measured.outputs.trigger.ManaCost) or 0)
	local variants = { }
	for _, variant in ipairs(measured.variants) do
		if variant then
			local changed = { }
			for key, value in pairs(params) do changed[key] = value end
			for key, value in pairs(variant.change) do changed[key] = value end
			variants[#variants + 1] = { label = variant.label, dps = math.max(model.best(changed).dps, bestAlone) }
		end
	end
	local facts = { }
	for i, item in ipairs(measured.facts) do facts[i] = { label = item.label, value = round(item.value, 2), source = item.source } end
	return {
		id = kind.id, title = combo.title, planter = planter.name, trigger = trigger.name,
		isMain = planter.group == mainGroup() or trigger.group == mainGroup(),
		dps = dps, alone = alone, gainPercent = bestAlone > 0 and (dps / bestAlone * 100 - 100) or nil,
		rotation = {
			plants = rotation.plants, triggers = rotation.triggers, seconds = round(rotation.seconds, 2),
			text = s_format("%d× %s, then %d× %s", rotation.plants, planter.name, rotation.triggers, trigger.name),
			averageActive = round(rotation.averageActive, 1), burstsPerSecond = round(rotation.burstsPerSecond, 1),
		},
		parts = api.array({
			{ label = trigger.name .. " itself", dps = rotation.triggerDPS },
			{ label = planter.name .. (kind.id == "gas-clouds" and " arrows hitting" or " landing"), dps = rotation.landingDPS },
			{ label = kind.id == "gas-clouds" and "Clouds set off" or s_format("Bursts set off by %s", trigger.name), dps = rotation.burstDPS },
		}),
		manaPerSecond = round(mana, 1),
		facts = api.array(facts), assumptions = api.array(measured.assumptions), notIncluded = api.array(measured.notIncluded), variants = api.array(variants),
	}
end

-- Every combo of the build in full.
api.register("combos.get", function()
	local list = { }
	for _, combo in ipairs(combos()) do
		list[#list + 1] = report(combo)
	end
	table.sort(list, function(a, b) return a.dps > b.dps end)
	return { combos = api.array(list) }
end)
