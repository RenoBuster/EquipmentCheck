-- "Plant and trigger": one skill leaves objects behind, another sets them off.
--
-- Plain arithmetic over time, no game rules and no engine access. Every number comes in
-- through `p`; api/combos.lua fills it from the game data and the original calculator.
--
-- p.plantTime      seconds one use of the planting skill takes
-- p.triggerTime    seconds one use of the triggering skill takes
-- p.perPlant       objects left behind per use (may be fractional: an average)
-- p.limit          most objects that can exist at once
-- p.charges        how often one object can be set off before it is gone
-- p.duration       seconds an object lasts
-- p.delay          seconds between being set off and the burst; the object is busy meanwhile
-- p.reach          most objects one use of the triggering skill sets off (math.huge = all)
-- p.landingHits    hits on the target per object when it lands (0 = none)
-- p.landingDamage  damage of one such hit
-- p.burstDamage    damage of one burst
-- p.triggerDamage  damage one use of the triggering skill does to the target itself
-- p.hitShare       share of landing hits and bursts that reach the target (default 1)
local M = { }

local huge, ceil, floor, max, min = math.huge, math.ceil, math.floor, math.max, math.min

-- Repeat "plants uses of the planting skill, then triggers uses of the triggering skill" until
-- the pattern has settled, then count what happens over a window of at least one object lifetime.
function M.simulate(p, plants, triggers)
	local objects = { } -- in the order they were planted: { charges, expires, ready }
	local carry = 0
	local now = 0
	local cycle = plants * p.plantTime + triggers * p.triggerTime
	local settle = max(p.duration + cycle, cycle * 3)
	local landed, bursts, planted, triggered, activeSum, activeCount = 0, 0, 0, 0, 0, 0
	local started

	local function purge()
		local kept = 0
		for i = 1, #objects do
			local object = objects[i]
			if object.charges > 0 and object.expires > now then
				kept = kept + 1
				objects[kept] = object
			end
		end
		for i = #objects, kept + 1, -1 do objects[i] = nil end
	end

	local function plant()
		now = now + p.plantTime
		purge()
		carry = carry + p.perPlant
		local count = floor(carry + 1e-9)
		carry = carry - count
		for _ = 1, count do
			objects[#objects + 1] = { charges = p.charges, expires = now + p.duration, ready = now }
		end
		while #objects > p.limit do table.remove(objects, 1) end
		if started then
			planted = planted + 1
			landed = landed + count * p.landingHits
		end
	end

	local function trigger()
		now = now + p.triggerTime
		purge()
		local ready = { }
		for i = 1, #objects do
			if objects[i].ready <= now + 1e-9 then ready[#ready + 1] = objects[i] end
		end
		if started then
			activeSum, activeCount = activeSum + #objects, activeCount + 1
		end
		if #ready > p.reach then
			-- Which ones are hit is not known; take those that waited longest, so none is favoured.
			table.sort(ready, function(a, b)
				if a.ready ~= b.ready then return a.ready < b.ready end
				return a.expires < b.expires
			end)
		end
		local count = min(#ready, p.reach)
		for i = 1, count do
			ready[i].charges = ready[i].charges - 1
			ready[i].ready = now + p.delay
		end
		if started then
			triggered = triggered + 1
			bursts = bursts + count
		end
	end

	local measuredFrom
	while true do
		if not started and now >= settle then
			started, measuredFrom = true, now
		elseif started and now - measuredFrom >= settle then
			break
		end
		for _ = 1, plants do plant() end
		for _ = 1, triggers do trigger() end
	end

	local seconds = now - measuredFrom
	local share = p.hitShare or 1
	local landing = landed * share * p.landingDamage / seconds
	local burst = bursts * share * p.burstDamage / seconds
	local direct = triggered * p.triggerDamage / seconds
	return {
		plants = plants, triggers = triggers, seconds = cycle,
		dps = landing + burst + direct,
		landingDPS = landing, burstDPS = burst, triggerDPS = direct,
		landingPerSecond = landed / seconds, burstsPerSecond = bursts / seconds,
		plantsPerSecond = planted / seconds, triggersPerSecond = triggered / seconds,
		averageActive = activeCount > 0 and activeSum / activeCount or 0,
	}
end

-- The rotation with the most damage. Among rotations within `tolerance` of the best one, the one
-- that plants most in a row is returned: "fill up, then shoot" is what a person can play.
function M.best(p, tolerance)
	tolerance = tolerance or 0.02
	local limit = p.limit
	local maxPlants = max(1, ceil(limit / p.perPlant - 1e-9))
	maxPlants = min(maxPlants, 20, max(1, ceil(p.duration / p.plantTime)))
	local perUse = min(p.reach, limit)
	local maxTriggers = min(40, ceil(p.charges * limit / max(perUse, 1)) + 2)
	local results, best = { }, nil
	for plants = 1, maxPlants do
		for triggers = 1, maxTriggers do
			local result = M.simulate(p, plants, triggers)
			results[#results + 1] = result
			if not best or result.dps > best.dps then best = result end
		end
	end
	local chosen = best
	for _, result in ipairs(results) do
		if result.dps >= best.dps * (1 - tolerance) and (result.plants > chosen.plants or (result.plants == chosen.plants and result.dps > chosen.dps)) then
			chosen = result
		end
	end
	return chosen, best
end

return M
