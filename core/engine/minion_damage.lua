-- How monsters that fight for the player (spectres, tamed beasts) get their damage since patch 1.0.
--
-- Up to then a factor meant for the base damage of their attacks was applied to everything they do,
-- and the engine (release 0.25.0 and the development version) still does that. The patch notes of
-- 1.0.0 describe the correction, and it can be checked against every number they give:
--   spells and added damage   25 / 55 / 70% less at gem level 10 / 20 / 30    (this gives 26 / 56 / 72)
--   added attack damage       Quadrilla 100% more, Mighty Silverfist 363% more (their factors are 2 and 4.63)
--
-- So: the base of their attacks comes from the table for allies, like every other minion; everything
-- gets the fixed 25% more; and added attack damage counts times the monster's own damage factor.
--
-- The engine's files stay as they are. Its function is wrapped, for one calculation (`during`) or for
-- good (`install`, only in a preview variant).
local M = { installed = false }

local function summons(activeSkill)
	local effect = activeSkill and activeSkill.activeEffect and activeSkill.activeEffect.grantedEffect
	local name = effect and effect.minionList and effect.name or ""
	return name:match("^Spectre") or name:match("^Companion") or name:match("^Tamed Companion")
end
M.summons = summons

local function wrap(original)
	return function(env, activeSkill, ...)
		local data = env.data
		local table_ = data.monsterDamageTable
		-- With the same table on both sides the level factor becomes 1 and only the 25% remain.
		if summons(activeSkill) then data.monsterDamageTable = data.monsterAllyDamageTable end
		local results = { pcall(original, env, activeSkill, ...) }
		data.monsterDamageTable = table_
		if not results[1] then error(results[2], 0) end
		local minion = activeSkill.actor and activeSkill.actor.minionData
		if minion and minion.damage and minion.damage ~= 1 and not minion.damageFixup and activeSkill.skillModList and summons(activeSkill.summonSkill) then
			activeSkill.skillModList:NewMod("AddedDamage", "MORE", (minion.damage - 1) * 100, minion.name .. " Damage Multiplier", ModFlag.Attack)
		end
		return unpack(results, 2)
	end
end

-- A support works on those abilities of a minion that it could support. The engine only asks whether
-- the gem could summon something it works on, so "Supported Spells deal 30% more Hit Damage" also
-- raises the attacks of a spectre. Here the ability itself is asked.
function M.withFittingSupports(work)
	local original = calcLib.canGrantedEffectSupportActiveSkill
	calcLib.canGrantedEffectSupportActiveSkill = function(support, activeSkill)
		if not original(support, activeSkill) then return false end
		local summon = activeSkill.summonSkill
		if not summon or not support.requireSkillTypes[1] or support.ignoreMinionTypes then return true end
		return calcLib.doesTypeExpressionMatch(support.requireSkillTypes, summon.skillTypes, activeSkill.skillTypes)
	end
	local results = { pcall(work) }
	calcLib.canGrantedEffectSupportActiveSkill = original
	if not results[1] then error(results[2], 0) end
	return unpack(results, 2)
end

-- Attack speed of a few minions that the data export of patch 1.0.1 lost (Path of Building 0.28.0 and
-- 0.28.1): the line became a SkillData entry for `attackSpeedFinal` without a value, so it counts as 0.
-- The values are the game's, named in the comment next to each line in src/Data/Minions.lua and
-- src/Data/Spectres.lua (`active_skill_attack_speed_+%_final`), and Raging Spirits had theirs in 0.27.0.
-- A value is only filled in where it is missing, and only while the army is calculated.
local LOST_ATTACK_SPEED = {
	SummonedRagingSpirit = 40, -- MonsterSummonedSkullFastAttack1
	["Metadata/Monsters/Wolves/Wolf1"] = -10, -- MonsterAttackSpeedPenalties10
	["Metadata/Monsters/Urchins/SlingUrchin1"] = -10,
	["Metadata/Monsters/Wolves/RottenWolf1_"] = -10,
}
function M.withLostAttackSpeed(work)
	local filled = { }
	for name, value in pairs(LOST_ATTACK_SPEED) do
		local minion = data.minions[name]
		for _, entry in ipairs(minion and minion.modList or { }) do
			local skillData = entry.name == "SkillData" and type(entry.value) == "table" and entry.value
			if skillData and skillData.key == "attackSpeedFinal" and skillData.value == nil then
				skillData.value = value
				filled[#filled + 1] = skillData
			end
		end
	end
	local results = { pcall(work) }
	for _, skillData in ipairs(filled) do skillData.value = nil end
	if not results[1] then error(results[2], 0) end
	return unpack(results, 2)
end

function M.during(calcs, work)
	if M.installed then return work() end
	local original = calcs.buildActiveSkillModList
	calcs.buildActiveSkillModList = wrap(original)
	local results = { pcall(work) }
	calcs.buildActiveSkillModList = original
	if not results[1] then error(results[2], 0) end
	return unpack(results, 2)
end

function M.install(calcs)
	if M.installed then return false end
	calcs.buildActiveSkillModList = wrap(calcs.buildActiveSkillModList)
	M.installed = true
	return true
end

return M
