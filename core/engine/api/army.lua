-- Army DPS: what all minions of a build do together, which the original calculation leaves out.
--
-- The original calculator rates one minion using one of its abilities. Here every ability of every
-- persistent minion in the build is rated by it (with the build's supports, passives, gear and
-- config), and model/army.lua works out what the whole army does while the player gives commands:
-- how many of each there are, which commands are worth the player's time, and what the minions do
-- for each other (gas clouds someone has to detonate, armoured minions a warcry shatters).
--
-- As in combos.lua the sources are kept apart and reported: "game data", "calculator", "patch notes",
-- "poe2db", and assumptions in words with what the total becomes if they are wrong. The original
-- output is never changed; the result is an additional value, ArmyDPS.
local api = require("api.init")
local minionDamage = require("minion_damage")
local model = require("army")

local s_format = string.format

-- Buffs the engine knows no effect for. Text: poe2db.tw, Puppet Master and Archon of Undeath (patch 1.0).
local PUPPET = { damage = 10, speed = 3, ownSpeed = 10, stacks = 5, duration = 8 }
local ARCHON = { more = 25, cooldown = 100, duration = 10 }
-- Command skills that are in the engine's data have a use time of one second.
local COMMAND_TIME = 1
-- Persistent minions come back when a shared timer ends (poe2db.tw, Reviving Minions).
local REVIVE_TIME = 8

-- What one command costs the player at gem level 1 and 20. The engine has no data on these skills
-- (poe2db.tw, pages of the four minions, patch 1.0). Between the two the cost is estimated.
local COMMAND_MANA = {
	GasShotSkeletonSniperMinion = { 8, 85 },
	DestructiveLinkSkeletonBombadierMinion = { 12, 93 },
	ShatteringRoarSkeletalBruteMinion = { 40, 83, from = 13 },
	IceArmourSkeletonMageMinion = { 31, 173, from = 5 },
}

local function commandMana(skillId, gemLevel, multiplier)
	local cost = COMMAND_MANA[skillId]
	if not cost then return nil end
	local from = cost.from or 1
	local f = math.max(math.min((gemLevel - from) / (20 - from), 1), 0)
	return cost[1] * (cost[2] / cost[1]) ^ f * multiplier
end

local units

local function number(value)
	return type(value) == "number" and value == value and math.abs(value) ~= math.huge and value or nil
end

-- ---------------------------------------------------------------- the minions in the build

local function isUnit(skill)
	local group = skill.socketGroup
	return group and group.enabled and skill.minion and skill.minion.minionData and not skill.minion.hostile
		and skill.skillTypes[SkillType.Persistent] and not skill.triggeredBy
end

local linesOf

-- Minions that come and go while their buff is on. They count as one unit: the buff costs its Spirit
-- once, however many of them there are.
local TEMPORARY = { RagingSpiritsPlayer = "spirits", RavenousSwarmPlayer = "swarm" }
-- A fire spell summons a Raging Spirit per 1.5 metres of its radius, or one per projectile that hits,
-- at most 2 per cast (game data and gem text). Flame Wall has no radius; players report two.
local SPIRITS_PER_CAST = 2

-- "Summon 2 additional Infernal Hounds" (Loyal Pack): the engine does not read this line.
local HOUND = "SummonInfernalHoundPlayer"
local function houndsOf(env)
	local count = 1
	for _, line in ipairs(linesOf(env)) do count = count + (tonumber(line:match("Summon (%d+) additional Infernal Hounds?")) or 0) end
	return count
end

local function find()
	local units, seen = { }, { }
	local env = build.calcsTab.mainEnv
	for _, skill in ipairs(env and env.player and env.player.activeSkillList or { }) do
		if isUnit(skill) then
			local effect = skill.activeEffect
			local key = tostring(skill.socketGroup) .. effect.grantedEffect.id
			local data = skill.minion.minionData
			local temporary = TEMPORARY[effect.grantedEffect.id]
			if not seen[key] and (temporary or data.limit ~= "ActiveRagingSpiritLimit") then
				seen[key] = true
				local gem = effect.srcInstance
				units[#units + 1] = {
					group = skill.socketGroup, gem = gem, effectId = effect.grantedEffect.id, skillList = data.skillList, name = data.name,
					count = effect.grantedEffect.id == HOUND and houndsOf(env) or gem and gem.count or 1, hound = effect.grantedEffect.id == HOUND, near = (data.attackRange or 0) <= 24, range = data.attackRange,
					-- Since patch 1.0 it is the skill that makes a minion count as Undead: every spectre does.
					undead = data.monsterCategory == "Undead" or SkillType.CreatesUndeadMinion and skill.skillTypes[SkillType.CreatesUndeadMinion] or false, monster = minionDamage.summons(skill) and skill.minion.type or nil,
					-- Some sceptres bring the first minions along for free. Needed to learn what one more costs.
					free = skill.skillModList and skill.skillModList:Sum("BASE", skill.skillCfg, "MinionFreeSpiritCount") or 0,
					companion = skill.skillTypes[SkillType.CreatesCompanion] or false, temporary = temporary,
					-- Minions that reserve nothing (an Infernalist's hounds) are there up to their own limit.
					granted = not temporary and not skill.skillTypes[SkillType.MultipleReservation] and not skill.skillTypes[SkillType.CreatesCompanion] and data.limit and skill.skillModList
						and skill.skillModList:Sum("BASE", skill.skillCfg, data.limit) or 0,
				}
			end
		end
	end
	-- Minions that come for free are always there, even if the gem granted by the item says 1.
	for _, unit in ipairs(units) do
		if unit.temporary then
			unit.count, unit.near, unit.undead = math.min(unit.count, 1), false, false
			unit.name = unit.temporary == "spirits" and "Raging Spirits" or "Ravenous Swarm"
		end
		unit.free = math.max(unit.free, unit.granted)
		if unit.free > 0 then unit.count = math.max(unit.count, unit.free) end
	end
	return units
end

-- ---------------------------------------------------------------- rating one ability

-- Some abilities have one usage level but a damage table by monster level. The engine then always
-- reads the first line (a warcry of a level 40 minion hits for 4). Put the line for the minion's
-- level there while calculating. Between two lines the values grow geometrically; that gives the
-- numbers of the 1.0 patch notes exactly (125-187 at minion level 26, 326-489 at level 40).
local function withRightLevel(grantedEffect, minionLevel, work)
	local restore = { }
	if #grantedEffect.levels == 1 then
		for _, statSet in ipairs(grantedEffect.statSets) do
			local levels = statSet.levels
			if #levels > 10 and levels[2] and levels[2].actorLevel then
				local low, high = levels[1], levels[#levels]
				for index = 1, #levels - 1 do
					if levels[index].actorLevel <= minionLevel and levels[index + 1].actorLevel >= minionLevel then
						low, high = levels[index], levels[index + 1]
						break
					end
				end
				local line = { actorLevel = minionLevel, statInterpolation = low.statInterpolation }
				local f = high.actorLevel > low.actorLevel and (minionLevel - low.actorLevel) / (high.actorLevel - low.actorLevel) or 0
				for index, value in ipairs(low) do
					local other = high[index]
					line[index] = (value > 0 and other and other > 0) and math.floor(value * (other / value) ^ f + 0.5) or value
				end
				restore[#restore + 1] = { levels, levels[1] }
				levels[1] = line
			end
		end
	end
	local results = { pcall(work) }
	for _, entry in ipairs(restore) do entry[1][1] = entry[2] end
	if not results[1] then error(results[2], 0) end
	return unpack(results, 2)
end

-- Calculate one part of one ability of a unit, the way the engine does when a person selects it.
local rateAsEngine

local function rate(unit, index, part, override, lines)
	return minionDamage.withLostAttackSpeed(function()
		return minionDamage.withFittingSupports(function()
			-- Spectres and tamed beasts by the rule of patch 1.0, see minion_damage.lua.
			if unit.monster then
				return minionDamage.during(build.calcsTab.calcs, function() return rateAsEngine(unit, index, part, override, lines) end)
			end
			return rateAsEngine(unit, index, part, override, lines)
		end)
	end)
end

function rateAsEngine(unit, index, part, override, lines)
	local groupIndex
	for i, group in ipairs(build.skillsTab.socketGroupList) do
		if group == unit.group then groupIndex = i end
	end
	if not groupIndex then
		return nil
	end
	local calcs, gem = build.calcsTab.calcs, unit.gem
	local trial = { }
	for key, value in pairs(override or { }) do trial[key] = value end
	trial.mainSocketGroup = groupIndex
	trial.weaponSet = unit.group.usingSkillSet
	local saved = { gem.skillMinionSkill, gem.skillMinionSkillStatSetIndexLookup, gem.count }
	gem.skillMinionSkill = index
	gem.skillMinionSkillStatSetIndexLookup = { [unit.effectId] = { [index] = part } }
	gem.count = (unit.free or 0) + 1
	local ok, output, skill, env = pcall(function()
		local env = calcs.initEnv(build, "CALCULATOR", trial)
		env.triggerSourceCache = { }
		local main
		for _, candidate in ipairs(env.player.activeSkillList) do
			if candidate.socketGroup == unit.group and candidate.activeEffect.grantedEffect.id == unit.effectId then main = candidate end
		end
		if not main or not main.minion then return nil end
		env.player.mainSkill = main
		-- "for each different type of Persistent Minion": the engine counts the types for the player but
		-- looks the number up on the minion, where it is missing. Put it there. (Should the engine ever
		-- ask the player instead, this line has no effect.)
		local types, seen = 0, { }
		for _, other in ipairs(units()) do
			if other.count > 0 and not seen[other.effectId] then
				seen[other.effectId] = true
				types = types + 1
			end
		end
		env.modDB:NewMod("MinionModifier", "LIST", { mod = modLib.createMod("Multiplier:PersistentMinionTypes", "BASE", types, "Army") }, "Army")
		for _, line in ipairs(lines or { }) do
			if line.mods then
				for _, entry in ipairs(line.mods) do
					env.modDB:NewMod("MinionModifier", "LIST", { mod = modLib.createMod(entry.name, "BASE", entry.value, line.source, entry.flags) }, line.source)
				end
			else
				-- The engine's reader only knows whole numbers ("3.4%" becomes something else entirely), so it
				-- reads the line with 100 and the real value is put in afterwards.
				local mods, rest = modLib.parseMod((line.text:gsub("#", "100")))
				if not mods or rest then error("the engine does not understand \"" .. line.text .. "\"") end
				for _, mod in ipairs(copyTable(mods)) do
					if type(mod.value) == "table" and mod.value.mod then
						mod.value.mod.value = mod.value.mod.value / 100 * line.value
					else
						mod.value = mod.value / 100 * line.value
					end
					env.modDB:AddMod(modLib.setSource(mod, "Army"))
				end
			end
		end
		local grantedEffect = env.data.skills[main.minion.minionData.skillList[index]]
		if not grantedEffect then
			calcs.perform(env, true)
		else
			withRightLevel(grantedEffect, main.minion.level, function() calcs.perform(env, true) end)
		end
		return env.minion and env.minion.output, main, env
	end)
	gem.skillMinionSkill, gem.skillMinionSkillStatSetIndexLookup, gem.count = saved[1], saved[2], saved[3]
	if not ok then
		ConPrintf("%s could not be calculated: %s", unit.name, tostring(output))
		return nil
	end
	return output, skill, env
end

local function average(output)
	return output and number(output.AverageDamage) or 0
end

-- What kind of command an ability is, read from its data.
local function commandKind(grantedEffect)
	local stats, labels = { }, { }
	for index, statSet in ipairs(grantedEffect.statSets) do
		labels[statSet.label or ""] = index
		for _, stat in ipairs(statSet.stats or { }) do stats[stat] = true end
		for _, pair in ipairs(statSet.constantStats or { }) do stats[pair[1]] = pair[2] end
	end
	if not stats.is_commandable_skill then
		return nil, stats, labels
	end
	local description = grantedEffect.description or ""
	if stats.command_minion_target_ally_below_x_life then return "detonate", stats, labels end
	if labels["Explosion"] and (labels["Gas Cloud"] or labels["Poison Cloud"]) then return "cloud", stats, labels end
	if stats["rime_damage_taken_+%_final"] then return "armour", stats, labels end
	if description:match("Consuming Freeze on enemies and allies") then return "roar", stats, labels end
	if description:match("fallen Skeletons") then return "fallen", stats, labels end
	return "strike", stats, labels
end

-- What the supports of a unit say that the engine has no rule for. Read at the moment of rating, so
-- that a support that is only being tried out counts too.
local function readSupports(unit)
	local lamb, perType = false, 0
	for _, gem in ipairs(unit.group.gemList) do
		if gem.enabled and gem.gemData and gem.gemData.grantedEffect.support then
			for _, line in ipairs(api.uncountedLines(gem.gemData.name)) do
				if line:match("always considered to be Detonatable") then lamb = true end
				perType = perType + (tonumber(line:match("deal ([%d%.]+)%% more [dD]amage for each different type of Reviving Undead Minion")) or 0)
			end
		end
	end
	return lamb, perType
end

-- Everything the model needs to know about one unit.
local function rateUnit(unit, override, lines, known, texts)
	local data = build.data
	local lamb, perType = readSupports(unit)
	local result = { name = unit.name, near = unit.near, sacrifice = lamb, kindred = unit.undead, perType = perType, commands = { }, basic = 0, basicRate = 0, extra = 0, left = { } }
	local env
	local abilities = { }
	for index, skillId in ipairs(unit.skillList or { }) do
		local grantedEffect = data.skills[skillId]
		if grantedEffect and grantedEffect.statSets then
			local kind, stats, labels = commandKind(grantedEffect)
			if not kind then
				for part, statSet in ipairs(grantedEffect.statSets) do
					if statSet.label ~= "Hidden" then
						local output, skill, e = rate(unit, index, part, override, lines)
						if output then
							env = env or e
							result.life = number(output.Life) or result.life
							-- How hard one elemental hit may be before the minion dies of it, by its weakest resistance.
							local resist = math.min(number(output.FireResist) or 0, number(output.ColdResist) or 0, number(output.LightningResist) or 0)
							local taken = e.minion and calcLib.mod(e.minion.modDB, nil, "DamageTaken", "ElementalDamageTaken") or 1
							if result.life then result.resist, result.survives = resist, (result.life + (number(output.EnergyShield) or 0)) / math.max((1 - resist / 100) * taken, 0.01) end
							result.spiritSkill = skill
							local damage, dps = average(output), number(output.TotalDPS) or 0
							-- Arc and the like: the chance of a hit to Shock and how strong the Shock is, both from the calculator.
							local shock = (number(output.ShockChance) or 0) > 0 and (number(output.ShockDuration) or 0) > 0 and {
								chance = output.ShockChance / 100 * (number(output.HitChance) or 100) / 100, duration = output.ShockDuration,
								effect = math.min(build.data.nonDamagingAilment.Shock.default * (number(output.ShockEffectMod) or 1), build.data.nonDamagingAilment.Shock.max),
							} or nil
							abilities[#abilities + 1] = { shock = shock, name = grantedEffect.name, damage = damage, dps = dps, cooldown = number(output.Cooldown) or 0, pieces = SkillType.Grenade and grantedEffect.skillTypes[SkillType.Grenade] and math.max(number(output.ProjectileCount) or 1, 1) or 1,
								primed = stats.crushing_blow, detonates = SkillType.Detonator and grantedEffect.skillTypes[SkillType.Detonator] or false }
						end
					end
				end
			else
				local command = { kind = kind, label = grantedEffect.name }
				if kind == "cloud" then
					local explosion = rate(unit, index, labels["Explosion"], override, lines)
					command.damage, command.cooldown = average(explosion), explosion and number(explosion.Cooldown)
					local landing = rate(unit, index, labels["Impact"] or 1, override, lines)
					command.landing = average(landing)
					-- One command can drop several arrows (Multishot); each of them leaves a cloud.
					command.clouds = landing and math.max(number(landing.ProjectileCount) or 1, 1) or 1
					command.damage = command.damage * command.clouds
					command.duration = known and known[skillId .. "duration"]
					if not command.duration then
						local cloud = rate(unit, index, labels["Gas Cloud"] or labels["Poison Cloud"], override, lines)
						command.duration = cloud and number(cloud.Duration)
					end
				else
					local output = rate(unit, index, 1, override, lines)
					command.damage, command.cooldown, command.duration = average(output), output and number(output.Cooldown), output and number(output.Duration)
				end
				if known and command.duration then known[skillId .. "duration"] = command.duration end
				local main = result.spiritSkill
				if main then
					command.mana = commandMana(skillId, main.activeEffect.level or 20, main.skillModList:More(main.skillCfg, "SupportManaMultiplier"))
				end
				command.threshold = stats.command_minion_target_ally_below_x_life
				command.conditional = kind == "strike" and command.damage <= 0
				if command.cooldown and command.cooldown > 0 and not command.conditional then
					result.commands[#result.commands + 1] = command
				elseif command.conditional then
					result.left[#result.left + 1] = "Command: " .. grantedEffect.name .. " (no damage of its own)"
				end
			end
		end
	end
	-- A projectile and its explosion can be two abilities of one name: the first has the cooldown and no
	-- damage, the second the damage and no cooldown. The explosion cannot come more often.
	for _, ability in ipairs(abilities) do
		for _, other in ipairs(abilities) do
			if other ~= ability and other.name == ability.name and other.damage <= 0 and other.cooldown > 0 and ability.damage > 0 and ability.cooldown <= 0 then
				ability.cooldown, ability.dps = other.cooldown, ability.damage / other.cooldown
			end
		end
	end
	for _, ability in ipairs(abilities) do
		local damage, name = ability.damage, ability.name
		if damage > 0 then
			local uses = ability.dps / damage
			if uses > 12 then
				-- No creature attacks 30 times a second; such entries are gaps in the monster data.
				result.left[#result.left + 1] = name .. " (implausible attack time in the game data)"
			elseif name:match("Death") then
				result.left[#result.left + 1] = name .. " (only when it dies)"
			elseif ability.cooldown > 0 then
				if ability.primed then
					result.left[#result.left + 1] = name .. " (only against enemies that are Primed for Stun)"
				else
					result.cooldownAttacks = result.cooldownAttacks or { }
					-- Each grenade of a throw explodes on its own; the calculator shows one of them.
					table.insert(result.cooldownAttacks, { name = name, damage = damage, uses = uses, pieces = ability.pieces, shock = ability.shock })
					if ability.detonates then result.detonates = (result.detonates or 0) + uses end
				end
			elseif ability.dps > result.basic * result.basicRate then
				result.basic, result.basicRate, result.basicName, result.basicShock = damage, uses, name, ability.shock
			end
		end
	end
	for _, attack in ipairs(result.cooldownAttacks or { }) do
		result.extra = result.extra + math.max(attack.damage * attack.pieces - result.basic, 0) * attack.uses
		result.extraOne = (result.extraOne or 0) + math.max(attack.damage - result.basic, 0) * attack.uses
	end
	local shocks = { }
	local function shocking(shock, perSecond)
		if shock and perSecond > 0 then shocks[#shocks + 1] = { perSecond = perSecond, chance = shock.chance, effect = shock.effect, duration = shock.duration } end
	end
	shocking(result.basicShock, result.basicRate)
	for _, attack in ipairs(result.cooldownAttacks or { }) do shocking(attack.shock, attack.uses * attack.pieces) end
	if #shocks > 0 then result.shocks = shocks end
	-- What most of its damage comes from.
	result.mainAttack = result.basicName
	local most = result.basic * result.basicRate
	for _, attack in ipairs(result.cooldownAttacks or { }) do
		local dps = attack.damage * attack.pieces * attack.uses
		if dps > most then most, result.mainAttack = dps, attack.name end
	end
	local skill = result.spiritSkill
	if skill then
		result.cost = number(skill.skillData.SpiritReservedBase) or 0
		result.free = math.max(unit.free or 0, result.cost <= 0 and unit.count or 0)
	else
		-- No Spirit at all (a djinn from an ascendancy): it is there as often as the build says.
		result.cost, result.free = 0, math.max(unit.free or 0, unit.count or 0)
	end
	-- As many as there are at a time.
	if unit.temporary then
		local bodies = unit.temporary == "spirits" and (texts and texts.spirits and texts.spirits.bodies or 0) or 0
		if unit.temporary == "swarm" and skill then
			for _, set in ipairs(skill.activeEffect.grantedEffect.statSets) do
				local found = calcLib.buildSkillInstanceStats({ level = skill.activeEffect.level, quality = skill.activeEffect.quality or 0 }, skill.activeEffect.grantedEffect, set, false)
				bodies = math.max(bodies, found.ravenous_swarm_maximum_swarm_count or 0)
			end
		end
		result.bodies, result.kindred, result.free = bodies, false, 0
		result.basicRate, result.extra, result.extraOne = result.basicRate * bodies, result.extra * bodies, (result.extraOne or 0) * bodies
		for _, shock in ipairs(shocks) do shock.perSecond = shock.perSecond * bodies end
	end
	return result, env
end

-- One monster in the place of whatever the gem summons (see minions.lua). The gem is set to it by the caller.
function api.rateMinion(group, gem, id)
	local minion = build.data.minions[id]
	local unit = { group = group, gem = gem, effectId = gem.skillId or gem.gemData.grantedEffectId, skillList = minion.skillList, name = minion.name, count = 1, free = 0, granted = 0,
		near = (minion.attackRange or 0) <= 24, range = minion.attackRange, undead = api.summonKind(gem) == "spectre" or minion.monsterCategory == "Undead", monster = id }
	return rateUnit(unit)
end

-- ---------------------------------------------------------------- texts the engine does not read

-- Lines on allocated passives and worn items, including those of a what-if.
function linesOf(env)
	local lines = { }
	for _, node in pairs(env.allocNodes or { }) do
		for _, line in ipairs(node.sd or { }) do lines[#lines + 1] = line end
	end
	for _, item in pairs(env.player.itemList or { }) do
		for _, key in ipairs({ "implicitModLines", "explicitModLines", "enchantModLines", "runeModLines" }) do
			for _, modLine in ipairs(item[key] or { }) do
				lines[#lines + 1] = modLine.range and itemLib.applyRange(modLine.line, modLine.range, modLine.valueScalar) or modLine.line
			end
		end
	end
	return lines
end

-- A Demon Magus (Infernalist) casts the spells that are socketed with it, so they cost the player no time.
local function castByMinion(group)
	for _, gem in ipairs(group.gemList) do
		if gem.enabled and gem.gemData and gem.gemData.grantedEffectId == "DemonMagusPlayer" then return true end
	end
	return false
end

-- Since patch 1.0.0c (16 December 2026) the fire spells of a Demon Magus bring Raging Spirits as well. How often
-- he casts is written down nowhere, so this is a guess, and army.get says so.
local MAGUS_SHARE = 0.5

-- He casts what is socketed with him in turn.
local function spellsInGroup(env, group)
	local count = 0
	for _, skill in ipairs(env.player.activeSkillList) do
		if skill.socketGroup == group and skill.skillTypes[SkillType.Spell] and not skill.minion and not skill.activeEffect.grantedEffect.support then count = count + 1 end
	end
	return math.max(count, 1)
end

-- How many Raging Spirits there are at a time: they live for a few seconds, and each cast of a fire
-- spell brings one or two. Nothing if neither the player nor a Demon Magus has such a spell.
local function spiritsOf(env)
	local source, spells, magus = nil, { }, { }
	for _, skill in ipairs(env.player.activeSkillList) do
		local effect, group = skill.activeEffect.grantedEffect, skill.socketGroup
		if group and group.enabled then
			if TEMPORARY[effect.id] == "spirits" then
				source = skill
			elseif skill.skillTypes[SkillType.Spell] and skill.skillTypes[SkillType.Fire] and not skill.minion and not skill.triggeredBy and not effect.support then
				local radius = tonumber(skill.skillData and skill.skillData.radius) or 0
				for _, set in ipairs(effect.statSets) do
					for _, pair in ipairs(set.constantStats or { }) do
						if pair[1] == "active_skill_base_area_of_effect_radius" then radius = math.max(radius, pair[2]) end
					end
				end
				local several = not skill.skillTypes[SkillType.Projectile] or SkillType.Sustained and skill.skillTypes[SkillType.Sustained]
				for _, set in ipairs(effect.statSets) do
					for _, pair in ipairs(set.constantStats or { }) do
						if pair[1] == "base_number_of_projectiles" and pair[2] > 1 then several = true end
					end
				end
				-- A single projectile hits once. An area without a radius in the data is Flame Wall.
				local each = (skill.skillTypes[SkillType.Projectile] or radius <= 0) and (several and SPIRITS_PER_CAST or 1) or math.min(math.max(math.floor(radius / 15), 1), SPIRITS_PER_CAST)
				-- Spell Cascade adds an area on either side, and each area brings its own.
				for _, support in ipairs(skill.effectList or { }) do
					for _, set in ipairs(support.grantedEffect.support and support.grantedEffect.statSets or { }) do
						for _, pair in ipairs(set.constantStats or { }) do
							if pair[1] == "support_spell_cascade_number_of_cascades_per_side" then each = math.min(each * (1 + 2 * pair[2]), SPIRITS_PER_CAST) end
						end
					end
				end
				local line = effect.levels[skill.activeEffect.level] or { }
				local mods, cfg = skill.skillModList or env.modDB, skill.skillModList and skill.skillCfg or nil
				local time = math.max((effect.castTime or 1) / math.max(calcLib.mod(mods, cfg, "Speed"), 0.1), 0.1)
				-- As the calculator does it: what supports multiply, then "less cost" and cost efficiency.
				local cost = (line.cost and tonumber(line.cost.Mana) or 0) * mods:More(cfg, "SupportManaMultiplier")
					* math.max(calcLib.mod(mods, cfg, "ManaCost", "Cost"), 0) / math.max(calcLib.mod(mods, cfg, "ManaCostEfficiency", "CostEfficiency"), 0.01)
				if castByMinion(group) then
					-- The speed and the costs of the player are not his.
					magus[#magus + 1] = { name = effect.name, perSecond = MAGUS_SHARE / spellsInGroup(env, group) / math.max(effect.castTime or 1, 0.1) * each }
				else
					spells[#spells + 1] = { name = effect.name, each = each, time = time, cost = cost, curse = skill.skillTypes[SkillType.AppliesCurse] or false }
				end
			end
		end
	end
	-- Nearly as fast is good enough: of those the one that costs the least mana per spirit.
	local fastest, spell = 0, nil
	for _, one in ipairs(spells) do fastest = math.max(fastest, one.each / one.time) end
	for _, one in ipairs(spells) do
		if one.each / one.time >= fastest * 0.6 and (not spell or one.cost / one.each < spell.cost / spell.each) then spell = one end
	end
	if not source or not source.skillModList or not spell and #magus == 0 then return nil end
	local limit = source.skillModList:Sum("BASE", source.skillCfg, "ActiveRagingSpiritLimit")
	local duration = 5 * calcLib.mod(source.skillModList, source.skillCfg, "Duration", "PrimaryDuration", "SkillAndDamagingAilmentDuration")
	if limit <= 0 or duration <= 0 then return nil end
	local his, names = 0, { }
	for _, one in ipairs(magus) do his, names[#names + 1] = his + one.perSecond * duration, one.name end
	his = math.min(his, limit)
	local found = { bodies = his, limit = limit, casts = 0, share = 0, mana = 0, each = 0, magus = his > 0 and his or nil, magusSpells = table.concat(names, " and ") }
	-- What he leaves open the player has to cast.
	if spell and limit - his > 0.05 then
		local casts = (limit - his) / duration / spell.each
		-- A moment for walking and everything else is always needed.
		found.share = math.min(casts * spell.time, 0.8)
		found.casts = found.share / spell.time
		found.name, found.curse, found.mana, found.each = spell.name, spell.curse, found.casts * spell.cost, spell.each
		found.bodies = math.min(his + found.casts * spell.each * duration, limit)
	end
	return found
end

local function readTexts(env)
	local found = { puppetChance = 0, puppetStacks = 0, puppetEffect = 0, puppetDuration = 0, archonChance = 0, offerings = 0 }
	for _, line in ipairs(linesOf(env)) do
		line = line:gsub("\n", " ")
		local function add(key, pattern)
			local value = tonumber(line:match(pattern))
			if value then found[key] = found[key] + value end
		end
		add("puppetChance", "([%d%.]+)%% Surpassing Chance to gain a Puppet Master stack whenever you use a Command Skill")
		add("puppetStacks", "%+([%d%.]+) maximum stacks of Puppet Master")
		add("puppetEffect", "([%d%.]+)%% increased Effect of Puppet Master")
		add("puppetDuration", "([%d%.]+)%% increased Duration of each Puppet Master stack")
		add("archonChance", "([%d%.]+)%% chance to gain Archon of Undeath when you use a Command [sS]kill")
		add("offerings", "([%d%.]+)%% increased Minion Damage while you have at least two different active Offerings")
	end
	-- Offerings are active skills; two of them have to be in the build.
	local offerings = { }
	for _, skill in ipairs(env.player.activeSkillList) do
		local group = skill.socketGroup
		if group and group.enabled and skill.activeEffect.grantedEffect.name:match("Offering$") then offerings[skill.activeEffect.grantedEffect.name] = true end
	end
	local count = 0
	for _ in pairs(offerings) do count = count + 1 end
	found.offeringTypes = count
	-- Flame Wall adds Fire damage to projectiles that pass through it, those of allies too. The engine
	-- only gives it to the player. Someone has to cast it: the player, or a Demon Magus with the gem.
	for _, skill in ipairs(env.player.activeSkillList) do
		local effect, group = skill.activeEffect.grantedEffect, skill.socketGroup
		if effect.name == "Flame Wall" and group and group.enabled and not found.wall then
			local stats = { }
			for _, set in ipairs(effect.statSets) do
				for stat, value in pairs(calcLib.buildSkillInstanceStats({ level = skill.activeEffect.level, quality = skill.activeEffect.quality or 0 }, effect, set, false)) do stats[stat] = math.max(stats[stat] or value, value) end
			end
			local low, high = stats.flame_wall_minimum_added_fire_damage, stats.flame_wall_maximum_added_fire_damage
			if low and high then
				found.wall = {
					min = low, max = high, byMinion = castByMinion(group), castTime = effect.castTime or 1,
					duration = (stats.base_skill_effect_duration or 6000) / 1000 * (skill.skillModList and calcLib.mod(skill.skillModList, skill.skillCfg, "Duration", "PrimaryDuration", "SkillAndDamagingAilmentDuration") or 1),
				}
			end
		end
	end
	found.spirits = spiritsOf(env)
	return found
end

-- The buffs that depend on how often the player gives commands, as modifier lines for the engine.
local function buffsFor(texts, usesPerSecond)
	local stacks = 0
	if texts.puppetChance > 0 then
		stacks = math.min(PUPPET.stacks + texts.puppetStacks, usesPerSecond * texts.puppetChance / 100 * PUPPET.duration * (1 + texts.puppetDuration / 100))
	end
	local effect = 1 + texts.puppetEffect / 100
	local uptime = 0
	if texts.archonChance > 0 and usesPerSecond > 0 then
		uptime = ARCHON.duration / (ARCHON.duration + 1 / (usesPerSecond * texts.archonChance / 100))
	end
	local lines = { }
	if texts.wall then
		lines[#lines + 1] = { source = "Flame Wall", mods = { { name = "FireMin", value = texts.wall.min, flags = ModFlag.Projectile }, { name = "FireMax", value = texts.wall.max, flags = ModFlag.Projectile } } }
	end
	if stacks > 0 then
		lines[#lines + 1] = { text = "Minions deal #% increased Damage with Command Skills", value = PUPPET.damage * stacks * effect }
		lines[#lines + 1] = { text = "Minions have #% increased Attack and Cast Speed", value = PUPPET.speed * stacks * effect }
	end
	if uptime > 0 then
		lines[#lines + 1] = { text = "Minions have #% increased Cooldown Recovery Rate with Command Skills", value = ARCHON.cooldown * uptime }
	end
	if texts.offerings > 0 and texts.offeringTypes >= 2 then
		lines[#lines + 1] = { text = "Minions deal #% increased Damage", value = texts.offerings }
	end
	return lines, stacks, uptime, stacks * PUPPET.ownSpeed * effect
end

-- ---------------------------------------------------------------- the army as a whole

local cache = { }

function units()
	api.requireBuild()
	if cache.env ~= build.calcsTab.mainEnv then
		cache = { env = build.calcsTab.mainEnv, units = find(), known = { } }
	end
	return cache.units
end

-- A skill of the player that detonates things, as the data defines it.
local function playerDetonator(env)
	if not SkillType.Detonator then return nil end
	for _, skill in ipairs(env.player.activeSkillList) do
		local group = skill.socketGroup
		if group and group.enabled and not skill.minion and not skill.triggeredBy and skill.skillTypes[SkillType.Detonator] and not skill.activeEffect.grantedEffect.support then
			return skill.activeEffect.grantedEffect.name
		end
	end
end

local function rateAll(list, override, lines, texts)
	local rated, env = { }, nil
	for index, unit in ipairs(list) do
		rated[index], env = rateUnit(unit, override, lines, cache.known, texts), env
	end
	return rated
end

local function countsOf(list)
	local counts = { }
	for index, unit in ipairs(list) do counts[index] = unit.count end
	return counts
end

local function rulesFor(list, rated, env, ownSpeed, texts)
	local sacrifice = false
	for index, unit in ipairs(list) do
		if unit.count > 0 and rated[index].sacrifice then sacrifice = true end
	end
	local speed = env.modDB:Sum("INC", nil, "Speed")
	-- Offerings have to be cast again and again; that time is missing for commands.
	local upkeep, offerings = 0, { }
	for _, skill in ipairs(env.player.activeSkillList) do
		local group, effect = skill.socketGroup, skill.activeEffect.grantedEffect
		if group and group.enabled and effect.name:match("Offering$") and not offerings[effect.name] and skill.skillModList then
			local duration
			for _, pair in ipairs(effect.statSets[1].constantStats or { }) do
				if pair[1] == "base_skill_effect_duration" then duration = pair[2] / 1000 end
			end
			if duration then
				offerings[effect.name] = true
				offerings[#offerings + 1] = effect.name
				duration = duration * calcLib.mod(skill.skillModList, skill.skillCfg, "Duration", "PrimaryDuration", "SkillAndDamagingAilmentDuration")
				if castByMinion(group) then offerings.byMinion = true else upkeep = upkeep + (effect.castTime or 1) / (1 + speed / 100) / duration end
			end
		end
	end
	if texts.wall and not texts.wall.byMinion and not (texts.spirits and texts.spirits.name == "Flame Wall") then upkeep = upkeep + texts.wall.castTime / (1 + speed / 100) / texts.wall.duration end
	-- Raging Spirits only come while the player casts, and that time is missing for commands too.
	if texts.spirits then upkeep = upkeep + texts.spirits.share end
	return {
		offerings = offerings, upkeep = upkeep, wall = texts.wall,
		perMinionCooldown = true, uses = 1 / COMMAND_TIME * (1 + (speed + (ownSpeed or 0)) / 100) * math.max(1 - upkeep, 0), playerDetonates = playerDetonator(env) and true or false,
		canSacrifice = sacrifice, reviveTime = REVIVE_TIME,
		-- Shocked according to the Config tab: then it is in every number already.
		noShock = env.enemyDB:Flag(nil, "Condition:Shocked") or false, taken = env.enemyDB:Sum("INC", nil, "DamageTaken"),
	}
end

-- Rate and evaluate the army while the player gives `uses` commands per second.
local function measureAt(list, override, env, texts, counts, uses)
	local lines, stacks, uptime, ownSpeed = buffsFor(texts, uses)
	local rated = rateAll(list, override, lines, texts)
	for index, unit in ipairs(list) do
		if unit.hound then rated[index].free = counts[index] end
	end
	-- "25% more" only holds for Undead and only while the buff is up.
	if uptime > 0 then
		local factor = 1 + ARCHON.more / 100 * uptime
		for index, unit in ipairs(list) do
			if unit.undead then
				rated[index].basic = rated[index].basic * factor
				rated[index].extra = rated[index].extra * factor
				for _, command in ipairs(rated[index].commands) do
					command.damage = command.damage * factor
					command.landing = command.landing and command.landing * factor
				end
			end
		end
	end
	local rules = rulesFor(list, rated, env, ownSpeed, texts)
	return { list = list, rated = rated, rules = rules, result = model.evaluate(rated, counts, rules), counts = counts, texts = texts, stacks = stacks, uptime = uptime, uses = uses, env = env }
end

-- Some buffs come from giving commands and in turn let the player give more of them. For the build
-- as it stands this is repeated until it settles. A what-if takes over the settled rate, so that
-- it and the build it is compared with are measured alike.
local function measure(override, settledUses)
	local list = units()
	if #list == 0 then return nil end
	local calcs = build.calcsTab.calcs
	local env = override and next(override) and calcs.initEnv(build, "CALCULATOR", override) or build.calcsTab.mainEnv
	local texts, counts = readTexts(env), countsOf(list)
	for index, unit in ipairs(list) do
		if unit.hound and unit.count > 0 then counts[index] = houndsOf(env) end
		-- Switched off for a what-if: the passive that grants it is taken away.
		if unit.group and not unit.group.enabled then counts[index] = 0 end
	end
	if texts.wall then
		-- Flame Wall only helps projectiles. Grenades explode, which the calculator does not count as a
		-- projectile hit, so for an army of grenadiers it is left out, with the time to cast it.
		local function total(measured)
			local sum = measured.result.basic + measured.result.extra
			for index, info in ipairs(measured.rated) do
				for _, command in ipairs(info.commands) do sum = sum + counts[index] * (command.damage or 0) end
			end
			return sum
		end
		local wall = texts.wall
		local with = total(measureAt(list, override, env, texts, counts, 0))
		texts.wall = nil
		if with > total(measureAt(list, override, env, texts, counts, 0)) * 1.001 then texts.wall = wall else texts.wallUseless = true end
	end
	if settledUses then
		return measureAt(list, override, env, texts, counts, settledUses)
	end
	local plain = measureAt(list, override, env, texts, counts, 0)
	local measured = plain
	if texts.puppetChance > 0 or texts.archonChance > 0 then
		for _ = 1, 5 do
			local uses = measured.result.usesPerSecond
			if math.abs(uses - measured.uses) < 0.004 then break end
			measured = measureAt(list, override, env, texts, counts, uses)
		end
	else
		measured.uses = measured.result.usesPerSecond
	end
	measured.plain = plain.result
	return measured
end

local function base()
	units()
	if cache.base == nil then
		local ok, measured = pcall(measure)
		if not ok then ConPrintf("Army could not be calculated: %s", tostring(measured)) end
		cache.base = ok and measured or false
	end
	return cache.base or nil
end

local function mainIsUnit()
	local main = build.skillsTab.socketGroupList[build.mainSocketGroup]
	for _, unit in ipairs(units()) do
		if unit.group == main then return true end
	end
	return false
end

-- The army's damage for the build as it stands, if its main skill is one of the minions.
function api.armyDPS()
	if not mainIsUnit() then return nil end
	local measured = base()
	return measured and measured.result.dps or nil
end

-- The elemental hit that kills a minion: the geometric mean over all kinds, each counting as much as
-- the Spirit spent on it. (Not by damage: more damage would then look like more life.) Damage alone
-- says nothing about whether the minions live to deal it.
local function toughnessOf(measured)
	local sum, weights = 0, 0
	for index, info in ipairs(measured.rated) do
		local count = measured.counts[index] or 0
		-- Free minions hardly count, but an army of nothing else has a value too.
		local weight = math.max(count - (info.free or 0), 0) * (info.cost or 0) + 0.01 * count
		if weight > 0 and (info.survives or 0) > 0 then
			sum, weights = sum + weight * math.log(info.survives), weights + weight
		end
	end
	return weights > 0 and math.exp(sum / weights) or nil
end

-- The mana per second that keeping this army going costs the player: commands and, for Raging
-- Spirits, the spell that calls them.
local function manaOf(measured)
	local spirits = measured.texts.spirits
	return (measured.result.manaPerSecond or 0) + (spirits and spirits.mana or 0)
end

function api.armyMana()
	local measured = mainIsUnit() and base()
	return measured and manaOf(measured) or nil
end

function api.armyToughness()
	if not mainIsUnit() then return nil end
	local measured = base()
	return measured and toughnessOf(measured) or nil
end

-- The army with its numbers adjusted to the Spirit there is. This is what Spirit and reservation
-- efficiency are worth to a minion build.
local function limitsOf(measured)
	local limits = { }
	for index, unit in ipairs(measured.list) do
		-- One companion of a kind; hounds come from the ascendancy, as many as it says.
		if unit.hound then limits[index] = measured.counts[index] elseif unit.companion or unit.temporary then limits[index] = 1 end
	end
	return limits
end

local function adjusted(measured, output)
	local limits = limitsOf(measured)
	local budget = model.spirit(measured.rated, measured.counts) + (number(output.SpiritUnreserved) or 0)
	return model.quick(measured.rated, measured.counts, budget, measured.rules, limits)
end

-- How many Undead minions the build has, for effects that count them.
function api.undeadMinions()
	local count = 0
	for _, unit in ipairs(units()) do if unit.undead then count = count + unit.count end end
	return count
end

function api.armyBestDPS()
	if not mainIsUnit() then return nil end
	local measured = base()
	if not measured then return nil end
	cache.best = cache.best or adjusted(measured, build.calcsTab.mainOutput)
	return cache.best.dps
end

-- The same two for a what-if, whose normal output is given. How often commands are given is taken
-- from the build as it stands.
function api.armyWhatIf(override, output)
	if not mainIsUnit() then return nil end
	local from = base()
	if not from then return nil end
	local ok, measured = pcall(measure, override, from.uses)
	if not ok or not measured then return 0, 0 end
	return measured.result.dps, adjusted(measured, output).dps, toughnessOf(measured), manaOf(measured)
end

-- ---------------------------------------------------------------- reports

local function round(value, digits)
	local scale = 10 ^ (digits or 0)
	return math.floor(value * scale + 0.5) / scale
end

local function copyRules(rules, changes)
	local copy = { }
	for key, value in pairs(rules) do copy[key] = value end
	for key, value in pairs(changes or { }) do copy[key] = value end
	return copy
end

api.register("army.get", function()
	local measured = base()
	if not measured then
		return { army = false }
	end
	local list, rated, result, rules, counts = measured.list, measured.rated, measured.result, measured.rules, measured.counts
	local rows, single, left = { }, 0, { }
	for index, unit in ipairs(list) do
		local info = rated[index]
		-- With what a support adds for every kind of Undead minion in the army (Muster).
		local boost = 1 + info.perType / 100 * result.types
		if result.shock then boost = boost * result.shock.factor end
		local alone, extra = info.basic * info.basicRate * boost, info.extra * boost
		single = math.max(single, (alone + extra) / math.max(info.bodies or 1, 1))
		for _, text in ipairs(info.left) do left[#left + 1] = unit.name .. ": " .. text end
		rows[#rows + 1] = {
			name = unit.name, count = unit.count, bodies = info.bodies, group = nil, dpsEach = alone + extra, dps = unit.count * (alone + extra), attack = info.mainAttack,
			spiritEach = info.cost, free = info.free, spirit = math.max(unit.count - info.free, 0) * info.cost, life = info.life, elementalResist = info.resist, survivesElementalHit = info.survives, near = unit.near or nil,
			commands = api.array((function()
				local out = { }
				for i, command in ipairs(info.commands) do
					out[i] = { name = command.label, damage = command.damage > 0 and command.damage * boost or nil, cooldown = round(command.cooldown, 2) }
				end
				return out
			end)()),
		}
		for i, group in ipairs(build.skillsTab.socketGroupList) do
			if group == unit.group then rows[#rows].group = i end
		end
	end
	local parts = { }
	for _, row in ipairs(rows) do
		if row.count > 0 and row.dps > 0 then parts[#parts + 1] = { label = s_format("%.0f× %s attacking", row.bodies or row.count, row.name), dps = row.dps } end
	end
	for _, command in ipairs(result.commands) do
		parts[#parts + 1] = { label = command.label .. (command.hits and s_format(" (%d explosions)", command.hits) or ""), dps = command.dps, perSecond = round(command.perSecond, 2) }
	end
	if result.lost > 0 then parts[#parts + 1] = { label = "Attacks skipped for commands", dps = -result.lost } end

	local assumptions = #result.commands > 0 and {
		"You give commands without a pause and do nothing else. One use takes 1 second before speed bonuses, like the command skills that are in the game data.",
		"One use orders one minion, and every minion has its own cooldown. The game text does not say it.",
		"All minions are alive and reach the target.",
	} or {
		"No command would add damage here, so none is given: all of this is what the minions do by themselves.",
		"All minions are alive and reach the target.",
	}
	-- Damage only counts as long as they live, and the model has nobody hitting back.
	local frail = { }
	for index, info in ipairs(rated) do
		if counts[index] > 0 and info.survives and not frail[list[index].name] then
			frail[list[index].name] = true
			frail[#frail + 1] = s_format("%s %s", list[index].name, formatNumSep(s_format("%d", info.survives)))
		end
	end
	if #frail > 0 then
		assumptions[#assumptions] = "All minions are alive and reach the target. The elemental hit that kills one of them: " .. table.concat(frail, ", ") .. "."
	end
	local kept = { unpack(rules.offerings or { }) }
	if rules.wall then kept[#kept + 1] = "Flame Wall" end
	if #kept > 0 then
		assumptions[#assumptions + 1] = s_format("%s: kept up all the time%s.", table.concat(kept, " and "), rules.upkeep - (measured.texts.spirits and measured.texts.spirits.share or 0) > 0.005 and s_format("; casting takes %d%% of your time", math.floor((rules.upkeep - (measured.texts.spirits and measured.texts.spirits.share or 0)) * 100 + 0.5)) or measured.texts.spirits and "" or " by your Demon Magus")
	end
	local spirits, swarm = measured.texts.spirits, nil
	for index, info in ipairs(rated) do
		if counts[index] > 0 and list[index].temporary == "swarm" then swarm = info.bodies end
		if list[index].temporary == "spirits" and counts[index] <= 0 then spirits = nil end
	end
	if spirits then
		local own = spirits.casts > 0 and s_format(" For that you cast %s %.1f times a second (%d of them each), which takes %d%% of your time and %.0f mana per second. %s", spirits.name, spirits.casts, spirits.each, math.floor(spirits.share * 100 + 0.5), spirits.mana, spirits.curse and "Their damage does not depend on the level of that spell, but the curse does: at a low level it does not affect high-level monsters." or "The level of that spell does not matter for them, so a low one saves mana.") or ""
		local his = spirits.magus and s_format(" %s come from your Demon Magus, who casts %s. That is counted as if he cast half of the time: how often he does is not known.", spirits.casts > 0 and s_format("%.0f", spirits.magus) or "They", spirits.magusSpells) or ""
		assumptions[#assumptions + 1] = s_format("%.0f Raging Spirits at a time.", spirits.bodies) .. his .. own
	end
	if swarm then
		assumptions[#assumptions + 1] = s_format("Ravenous Swarm: %d swarms at a time, and you stand within 4 metres of the target.", swarm)
	end
	if rules.wall then
		assumptions[#assumptions + 1] = s_format("Every projectile of your minions passes through Flame Wall and gets %d to %d added Fire damage. The skill text says so for allies; the calculator only gives it to you.", rules.wall.min, rules.wall.max)
	end
	if measured.texts.wallUseless then
		assumptions[#assumptions + 1] = "Flame Wall adds nothing to this army: its Fire damage goes to projectiles, and these minions do not hit with projectiles. Grenades explode."
	end
	local thrown = false
	for index, info in ipairs(rated) do
		for _, attack in ipairs(info.cooldownAttacks or { }) do
			if attack.pieces > 1 and counts[index] > 0 and not thrown then
				thrown = true
				assumptions[#assumptions + 1] = s_format("%s: each throw has %.4g grenades, and all of them explode at the target.", attack.name, attack.pieces)
			end
		end
	end
	for _, unit in ipairs(list) do
		if unit.monster then
			assumptions[#assumptions + 1] = "Spectres and tamed beasts are calculated by the rule of patch 1.0: their level factor only counts for the base damage of attacks. The calculator's own number still uses the old rule, which gives far too much for spells and added damage."
			break
		end
	end
	local has = { clouds = result.armyDetonates }
	for _, command in ipairs(result.commands) do
		if command.detonator then has.clouds = true end
		if command.hits then has.roar = true end
	end
	if has.clouds then
		assumptions[#assumptions + 1] = result.armyDetonates and "Gas clouds are set off by the Detonator attacks of your own minions (Explosive Grenade), which come often enough, and the target stands in all of them."
			or rules.playerDetonates and s_format("Every gas cloud is set off by your own Detonator skill (%s) within its duration, and the target stands in all of them.", playerDetonator(measured.env))
			or "Every gas cloud is set off by the minion the Arsonist blows up (a Detonator since patch 1.0), and the target stands in all of them. One minion is missing until it revives."
	end
	if has.roar then
		assumptions[#assumptions + 1] = s_format("All %d minions that fight next to the target carry Ice Armour when the warcry consumes it, and each of them explodes next to the target. The game data gives the explosion a radius of 2.4 metres and no limit per enemy.", result.near)
	end
	for _, info in ipairs(rated) do
		if info.perType > 0 then
			assumptions[#assumptions + 1] = s_format("Muster: %d%% more damage for each of the %d different kinds of Undead minions in the army.", info.perType, result.types)
			break
		end
	end
	if result.shock then
		local who, seen = { }, { }
		for index, info in ipairs(rated) do
			if info.shocks and counts[index] > 0 and not seen[list[index].name] then
				seen[list[index].name] = true
				who[#who + 1] = list[index].name
			end
		end
		assumptions[#assumptions + 1] = s_format("%s Shocks the target, which then takes %.0f%% increased Damage from everyone. That holds %d%% of the time, from the calculator's chance per hit and the number of hits. It needs a target that lives for several seconds, such as a boss.", table.concat(who, " and "), result.shock.effect, math.floor(result.shock.uptime * 100 + 0.5))
	end
	if measured.stacks > 0 then assumptions[#assumptions + 1] = s_format("Puppet Master: %.1f stacks on average from your command uses (8 seconds each, values from poe2db).", measured.stacks) end
	if measured.uptime > 0 then assumptions[#assumptions + 1] = s_format("Archon of Undeath: active %d%% of the time from your command uses (values from poe2db). A pause after it ends is not known and not counted.", math.floor(measured.uptime * 100 + 0.5)) end

	local function variant(label, changes) return { label = label, dps = model.evaluate(rated, counts, copyRules(rules, changes)).dps } end
	local variants = { }
	if #result.commands > 0 then
		variants = {
			variant("One cooldown for all minions of a kind together", { perMinionCooldown = false }),
			variant("You give a command only every other time", { uses = rules.uses / 2 }),
			variant("Half of the explosions miss the target", { share = 0.5 }),
			variant("You give no commands at all", { uses = 0 }),
		}
		local several = false
		local single = { }
		for index, info in ipairs(rated) do
			single[index] = info
			for _, command in ipairs(info.commands) do
				if (command.clouds or 1) > 1 then several = true end
			end
			if several and single[index] == info then
				local copy = { }
				for key, value in pairs(info) do copy[key] = value end
				copy.commands = { }
				for i, command in ipairs(info.commands) do
					local one = { }
					for key, value in pairs(command) do one[key] = value end
					one.damage = command.damage / (command.clouds or 1)
					copy.commands[i] = one
				end
				single[index] = copy
			end
		end
		if several then table.insert(variants, 1, { label = "Only one cloud per command reaches the target", dps = model.evaluate(single, counts, rules).dps }) end
		if (measured.stacks > 0 or measured.uptime > 0) and measured.plain then
			variants[#variants + 1] = { label = measured.uptime > 0 and (measured.stacks > 0 and "Archon of Undeath and Puppet Master never active" or "Archon of Undeath never active") or "Puppet Master never active", dps = measured.plain.dps }
		end
	end
	local function without(kind, part, label)
		local fewer = { }
		for index, info in ipairs(rated) do
			fewer[index] = info
			if list[index].temporary == kind then
				fewer[index] = copyRules(info)
				fewer[index].basicRate, fewer[index].extra = info.basicRate * part, info.extra * part
			end
		end
		variants[#variants + 1] = { label = label, dps = model.evaluate(fewer, counts, rules).dps }
	end
	if spirits then
		without("spirits", 0.5, "Half as many Raging Spirits")
		if spirits.magus and spirits.casts > 0 then without("spirits", spirits.magus / spirits.bodies, "You cast nothing, only your Demon Magus does") end
		without("spirits", 0, spirits.magus and "Nobody casts, so there are no Raging Spirits" or "You cast nothing, so there are no Raging Spirits")
	end
	if swarm then without("swarm", 0, "You keep your distance, so Ravenous Swarm does nothing") end
	if result.shock then variants[#variants + 1] = variant("The target is never Shocked", { noShock = true }) end
	if thrown then variants[#variants + 1] = variant("Only one grenade of each throw hits the target", { onePiece = true }) end
	if rules.wall then
		local texts = copyRules(measured.texts)
		texts.wall = nil
		local ok, without = pcall(measureAt, list, nil, measured.env, texts, counts, measured.uses)
		if ok and without then variants[#variants + 1] = { label = "No projectile passes through Flame Wall", dps = without.result.dps } end
	end
	-- Snipers can lay clouds, but nothing in the build sets them off: worth pointing out.
	local clouds, used = false, false
	for index, info in ipairs(rated) do
		for _, command in ipairs(info.commands) do
			if command.kind == "cloud" and counts[index] > 0 then clouds = true end
		end
	end
	for _, command in ipairs(result.commands) do used = used or command.detonator end
	used = used or result.armyDetonates
	if clouds and not used then
		table.insert(variants, 1, variant("If something set off the gas clouds (an Arsonist with Sacrificial Lamb II on other minions, or a Detonator skill of your own)", { playerDetonates = true }))
	end
	local facts = {
		{ label = "Command uses per second", value = round(result.usesPerSecond, 2), source = "simulation" },
		{ label = "Mana for commands per second", value = round(result.mana, 1), source = "poe2db" },
		{ label = "Mana regenerated per second", value = round(number(build.calcsTab.mainOutput.ManaRegenRecovery) or number(build.calcsTab.mainOutput.ManaRegen) or 0, 1), source = "calculator" },
		{ label = "Spirit used by the army", value = model.spirit(rated, counts), source = "calculator" },
	}
	for index, unit in ipairs(list) do
		for _, command in ipairs(rated[index].commands) do
			if command.damage > 0 then
				facts[#facts + 1] = { label = command.label .. (command.kind == "cloud" and ": explosion of one cloud" or command.kind == "roar" and ": one explosion" or ""), value = round(command.damage / (command.clouds or 1), 1), source = "calculator" }
			end
			if command.clouds then facts[#facts + 1] = { label = command.label .. ": clouds per command", value = round(command.clouds, 2), source = "calculator" } end
			facts[#facts + 1] = { label = command.label .. ": cooldown in seconds", value = round(command.cooldown, 2), source = "calculator" }
		end
	end
	local notIncluded = { "Zombies, Bone Constructs and other minions made from corpses, and your own damage.", "Damaging ailments, Chill and Freeze, and poison.", "Effects that need a minion to have Revived Recently." }
	for _, text in ipairs(left) do notIncluded[#notIncluded + 1] = text end
	return {
		army = true, dps = result.dps, oneMinion = single, isMain = mainIsUnit(), units = api.array(rows), parts = api.array(parts),
		usesPerSecond = round(result.usesPerSecond, 2), spirit = model.spirit(rated, counts), spiritFree = number(build.calcsTab.mainOutput.SpiritUnreserved),
		manaPerSecond = round(result.mana, 1), manaRegen = round(number(build.calcsTab.mainOutput.ManaRegenRecovery) or number(build.calcsTab.mainOutput.ManaRegen) or 0, 1),
		facts = api.array(facts), assumptions = api.array(assumptions), notIncluded = api.array(notIncluded), variants = api.array(variants),
		shock = result.shock,
		puppetMasterStacks = round(measured.stacks, 2), archonUptime = round(measured.uptime, 2),
	}
end)

-- The best numbers of each minion for the Spirit the build has. Considers the minions whose gems
-- are in the build; nothing is changed.
api.register("army.plan", function(params)
	local measured = base()
	if not measured then
		api.fail("There is no persistent minion in this build. Add the minion gems to choose from first.", "no_army")
	end
	local used = model.spirit(measured.rated, measured.counts)
	local free = number(build.calcsTab.mainOutput.SpiritUnreserved) or 0
	local budget = tonumber(params.spirit) or (used + free)
	local limits = limitsOf(measured)
	-- `assumeDetonator`: plan as if something set off gas clouds even if the build has nothing for it.
	local rules = params.assumeDetonator and copyRules(measured.rules, { playerDetonates = true }) or measured.rules
	local plan, steps, complete = model.plan(measured.rated, budget, rules, limits, measured.counts)
	local rows = { }
	for index, unit in ipairs(measured.list) do
		local groupIndex
		for i, group in ipairs(build.skillsTab.socketGroupList) do
			if group == unit.group then groupIndex = i end
		end
		rows[#rows + 1] = { name = unit.name, group = groupIndex, now = unit.count, best = plan.counts[index], bodies = measured.rated[index].bodies, spiritEach = measured.rated[index].cost, free = measured.rated[index].free }
	end
	return { spirit = budget, spiritUsed = model.spirit(measured.rated, plan.counts), dpsNow = measured.result.dps, dps = plan.result.dps, units = api.array(rows), armiesTried = steps, complete = complete }
end)
