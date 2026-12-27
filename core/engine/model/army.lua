-- An army of minions under one commander.
--
-- Plain arithmetic, no game rules and no engine access. Every number comes in through the unit
-- list; api/army.lua fills it from the game data and the original calculator.
--
-- Each minion attacks on its own all the time. On top of that the player gives commands, one per
-- use, and each use takes time. So commands compete for the same seconds: this module spends
-- them where they do the most damage.
--
-- Commands may cost mana (command.mana); the total per second is reported, not limited here.
--
-- unit = {
--   basic        damage of one ordinary attack          basicRate   attacks per second
--   extra        damage per second of other attacks it uses by itself
--   extraOne     the same if only one grenade of each throw hits (rules.onePiece)
--   detonates    how often per second its own attacks set off gas clouds
--   cost, free   Spirit per minion, and how many are free
--   near         fights next to the target
--   kindred      counts as one of the "different types"; perType = % more damage for each of those
--   commands     list of { kind, damage, cooldown, duration }
--       kind "strike"     does `damage`
--       kind "cloud"      leaves a cloud worth `damage` once something detonates it (plus `landing`)
--       kind "detonate"   sets off every cloud and does `damage`; one minion dies doing it
--       kind "armour"     makes nearby minions count as frozen
--       kind "roar"       every frozen minion next to the target does `damage`
--       kind "fallen"     does `damage` per fallen minion
--   shocks       list of { perSecond, chance (0 to 1 per hit), effect (% increased damage taken), duration }
-- }
-- rules = { perMinionCooldown, uses = command uses per second, playerDetonates, canSacrifice, reviveTime, share = part of the extra hits that reach the target,
--   noShock, taken = % increased damage the target takes already }
local M = { }

local huge, max, min, floor = math.huge, math.max, math.min, math.floor

-- How much more damage a target takes that the army goes on hitting, because some of the hits Shock it.
-- Only the strongest Shock counts at a time. A Shock holds if at least one hit within its duration inflicted it.
function M.shock(units, counts, rules)
	local sources = { }
	for i, unit in ipairs(units) do
		for _, shock in ipairs((counts[i] or 0) > 0 and not rules.noShock and unit.shocks or { }) do
			local hits = counts[i] * shock.perSecond * shock.duration
			if shock.chance > 0 and hits > 0 then sources[#sources + 1] = { effect = shock.effect, up = 1 - (1 - min(shock.chance, 1)) ^ hits } end
		end
	end
	if #sources == 0 then return nil end
	table.sort(sources, function(a, b) return a.effect > b.effect end)
	local average, without = 0, 1
	for _, source in ipairs(sources) do
		average = average + source.effect * source.up * without
		without = without * (1 - source.up)
	end
	local taken = 1 + (rules.taken or 0) / 100
	return { uptime = 1 - without, effect = average / (1 - without), factor = (taken + average / 100) / taken }
end

function M.evaluate(units, counts, rules)
	local result = { basic = 0, extra = 0, commands = { }, usesPerSecond = 0, lost = 0, mana = 0 }
	local share = rules.share or 1
	local near, types = 0, 0
	for i, unit in ipairs(units) do
		if unit.kindred and (counts[i] or 0) > 0 then types = types + 1 end
	end
	local function boost(unit) return 1 + (unit.perType or 0) / 100 * types end
	for i, unit in ipairs(units) do
		local n, factor = counts[i] or 0, boost(unit)
		result.basic = result.basic + n * unit.basic * unit.basicRate * factor
		result.extra = result.extra + n * ((rules.onePiece and unit.extraOne or unit.extra) or 0) * factor
		if unit.near then near = near + n end
	end
	result.types = types

	-- What is on offer: how often each command can be used at most, and what one use is worth.
	local offer, byKind = { }, { }
	for i, unit in ipairs(units) do
		local n = counts[i] or 0
		if n > 0 then
			for _, command in ipairs(unit.commands or { }) do
				local rate = (rules.perMinionCooldown and n or 1) / command.cooldown
				local factor = boost(unit)
				if factor ~= 1 then
					local stronger = { }
					for key, value in pairs(command) do stronger[key] = value end
					stronger.damage = (command.damage or 0) * factor
					stronger.landing = command.landing and command.landing * factor
					command = stronger
				end
				local entry = { unit = unit, command = command, maxRate = rate, lostBasic = unit.basic * factor }
				byKind[command.kind] = byKind[command.kind] or { }
				table.insert(byKind[command.kind], entry)
			end
		end
	end
	local function total(kind)
		local rate, cooldown = 0, huge
		for _, entry in ipairs(byKind[kind] or { }) do
			rate = rate + entry.maxRate
		end
		return rate
	end

	-- Clouds need something that sets them off before they vanish. One detonation takes all of them.
	local detonator
	if byKind.cloud then
		local duration = huge
		for _, entry in ipairs(byKind.cloud) do duration = min(duration, entry.command.duration) end
		local own = 0
		for i, unit in ipairs(units) do own = own + (counts[i] or 0) * (unit.detonates or 0) end
		if own * duration >= 1 then
			-- Minions whose own attacks are Detonators do it along the way; no command is needed.
			detonator = { uses = 0, byArmy = true }
		elseif rules.playerDetonates then
			detonator = { uses = 1 / duration, byPlayer = true }
		elseif byKind.detonate and rules.canSacrifice then
			local best = byKind.detonate[1]
			-- Once per cloud lifetime is enough; it cannot come faster than its cooldown.
			detonator = { uses = min(1 / duration, total("detonate")), entry = best }
		end
	end
	local fallen = detonator and not detonator.byPlayer and not detonator.byArmy and 1 or 0

	for _, entry in ipairs(byKind.strike or { }) do
		offer[#offer + 1] = { label = entry.command.label, value = entry.command.damage * share - entry.lostBasic, gross = entry.command.damage * share, perUse = 1, maxRate = entry.maxRate, entry = entry }
	end
	if fallen > 0 then
		for _, entry in ipairs(byKind.fallen or { }) do
			offer[#offer + 1] = { label = entry.command.label, value = entry.command.damage * fallen * share - entry.lostBasic, gross = entry.command.damage * fallen * share, perUse = 1, maxRate = entry.maxRate, entry = entry }
		end
	end
	if detonator then
		for _, entry in ipairs(byKind.cloud) do
			local gross = entry.command.damage * share + (entry.command.landing or 0)
			offer[#offer + 1] = { label = entry.command.label, value = gross - entry.lostBasic, gross = gross, perUse = 1, maxRate = entry.maxRate, entry = entry, cloud = true }
		end
	end
	if byKind.roar and byKind.armour and near > 0 then
		local roar, armour = byKind.roar[1], byKind.armour[1]
		local gross = roar.command.damage * near * share
		-- Two uses for one round of explosions: armour first, then the roar that consumes it.
		offer[#offer + 1] = { label = armour.command.label .. " + " .. roar.command.label, value = gross - roar.lostBasic - armour.lostBasic, gross = gross, perUse = 2, maxRate = min(total("roar"), total("armour")), entry = roar, hits = near }
	end
	table.sort(offer, function(a, b) return a.value / a.perUse > b.value / b.perUse end)

	local left = rules.uses
	local usesClouds
	for _, item in ipairs(offer) do
		if item.value > 0 and left > 1e-9 then
			if item.cloud and not usesClouds then
				usesClouds = true
				left = left - detonator.uses
			end
			local rate = min(item.maxRate, max(left, 0) / item.perUse)
			if rate > 0 then
				left = left - rate * item.perUse
				result.commands[#result.commands + 1] = { label = item.label, perSecond = rate, dps = rate * item.gross, hits = item.hits, uses = rate * item.perUse }
				result.mana = result.mana + rate * (item.entry.command.mana or 0) + (item.perUse == 2 and rate * (byKind.armour[1].command.mana or 0) or 0)
				result.lost = result.lost + rate * (item.gross - item.value)
			end
		end
	end
	if usesClouds and detonator.byArmy then
		result.armyDetonates = true
	elseif usesClouds then
		local damage = detonator.entry and detonator.entry.command.damage or 0
		result.commands[#result.commands + 1] = { label = detonator.entry and detonator.entry.command.label or "Your own Detonator skill", perSecond = detonator.uses, dps = detonator.uses * damage, uses = detonator.uses, detonator = true, byPlayer = detonator.byPlayer }
		if detonator.entry then
			result.mana = result.mana + detonator.uses * (detonator.entry.command.mana or 0)
			-- The minion that blew up is missing until the revive timer ends.
			local cheapest = huge
			for i, unit in ipairs(units) do
				if (counts[i] or 0) > 0 and unit.sacrifice then cheapest = min(cheapest, unit.basic * unit.basicRate * boost(unit)) end
			end
			result.lost = result.lost + min(detonator.uses * rules.reviveTime, 1) * (cheapest < huge and cheapest or 0)
		end
	end
	result.usesPerSecond = max(rules.uses - max(left, 0), 0)
	result.commandDPS = 0
	for _, entry in ipairs(result.commands) do result.commandDPS = result.commandDPS + entry.dps end
	result.near = near
	result.dps = result.basic + result.extra + result.commandDPS - result.lost
	result.shock = M.shock(units, counts, rules)
	if result.shock then
		local factor = result.shock.factor
		for _, key in ipairs({ "basic", "extra", "commandDPS", "lost", "dps" }) do result[key] = result[key] * factor end
		for _, entry in ipairs(result.commands) do entry.dps = entry.dps * factor end
	end
	return result
end

function M.spirit(units, counts)
	local total = 0
	for i, unit in ipairs(units) do
		total = total + max((counts[i] or 0) - (unit.free or 0), 0) * unit.cost
	end
	return total
end

-- Adjust an army to a Spirit budget one minion at a time: take away what is missed least while it
-- costs too much, then add what gains most per Spirit. Quick, for comparing many what-ifs.
function M.fill(units, counts, budget, rules, limits)
	local now = { }
	for i = 1, #units do now[i] = counts[i] or 0 end
	local value = M.evaluate(units, now, rules).dps
	local function cost(i, n) return max(n - (units[i].free or 0), 0) * units[i].cost end
	local used = M.spirit(units, now)
	while used > budget + 1e-9 do
		local best
		for i, unit in ipairs(units) do
			local saved = now[i] > 0 and cost(i, now[i]) - cost(i, now[i] - 1) or 0
			if saved > 0 then
				now[i] = now[i] - 1
				local loss = (value - M.evaluate(units, now, rules).dps) / saved
				now[i] = now[i] + 1
				if not best or loss < best.loss then best = { i = i, loss = loss, saved = saved } end
			end
		end
		if not best then break end
		now[best.i] = now[best.i] - 1
		used = used - best.saved
		value = M.evaluate(units, now, rules).dps
	end
	-- One more of a kind, or one each of two kinds that only pay off together.
	local function room(i, extra)
		-- A kind without a price is only there as often as it comes for free.
		if units[i].cost <= 0 and now[i] + extra > (units[i].free or 0) then return false end
		return not (limits and limits[i] and now[i] + extra > limits[i])
	end
	local function add()
		for _ = 1, 200 do
			local best
			local function consider(i, j)
				local price = cost(i, now[i] + 1) - cost(i, now[i])
				if j then price = price + cost(j, now[j] + (i == j and 2 or 1)) - cost(j, now[j] + (i == j and 1 or 0)) end
				if used + price > budget + 1e-9 or not room(i, i == j and 2 or 1) or (j and not room(j, 1)) then return end
					now[i] = now[i] + 1
				if j then now[j] = now[j] + 1 end
				local gain = M.evaluate(units, now, rules).dps - value
				now[i] = now[i] - 1
				if j then now[j] = now[j] - 1 end
				if gain > 1e-6 and (not best or gain / max(price, 1) > best.rate) then best = { i = i, j = j, rate = gain / max(price, 1), price = price } end
			end
			for i = 1, #units do
				consider(i)
				for j = i, #units do consider(i, j) end
			end
			if not best then break end
			now[best.i] = now[best.i] + 1
			if best.j then now[best.j] = now[best.j] + 1 end
			used = used + best.price
			value = M.evaluate(units, now, rules).dps
		end
	end
	add()
	-- Give one minion back and spend its Spirit anew, as long as that helps.
	for _ = 1, 6 do
		local improved = false
		for i = 1, #units do
			if now[i] > 0 and (units[i].cost or 0) > 0 then
				local saved, savedValue, savedUsed = { }, value, used
				for k = 1, #units do saved[k] = now[k] end
				used = used - (cost(i, now[i]) - cost(i, now[i] - 1))
				now[i] = now[i] - 1
				value = M.evaluate(units, now, rules).dps
				add()
				if value > savedValue * 1.0001 then
					improved = true
				else
					now, value, used = saved, savedValue, savedUsed
				end
			end
		end
		if not improved then break end
	end
	return { counts = now, dps = value, spirit = used }
end

-- For comparing many what-ifs: every army if there are few of them, otherwise the quick adjustment.
function M.quick(units, counts, budget, rules, limits)
	local limited = setmetatable({ searchLimit = 1500 }, { __index = rules })
	local best = M.plan(units, budget, limited, limits, counts)
	if best then return { counts = best.counts, dps = best.result.dps, spirit = M.spirit(units, best.counts) } end
	local found = M.fill(units, counts, budget, rules, limits)
	-- The adjustment never takes a whole kind out on its own, so try that for each of them, and all.
	local function try(without)
		local from = { }
		for i, unit in ipairs(units) do from[i] = (without == 0 or without == i) and math.min(counts[i] or 0, unit.free or 0) or counts[i] or 0 end
		local other = M.fill(units, from, budget, rules, limits)
		if other.dps > found.dps then found = other end
	end
	for i = 0, #units do
		if i == 0 or (counts[i] or 0) > (units[i].free or 0) and units[i].cost > 0 then try(i) end
	end
	return found
end

-- The best army for a Spirit budget. `limits[i]` caps a unit (nil = only Spirit does). Small tasks
-- are tried out completely; larger ones are improved from several different starting armies.
-- Returns the army, how many were tried, and whether that was all of them.
function M.plan(units, budget, rules, limits, start)
	local n = #units
	local best
	local function keep(counts)
		local result = M.evaluate(units, counts, rules)
		if not best or result.dps > best.result.dps + 1e-6 then
			local copy = { }
			for i = 1, n do copy[i] = counts[i] or 0 end
			best = { counts = copy, result = result }
		end
	end
	local function most(i, left)
		local unit = units[i]
		local count = unit.cost > 0 and floor(left / unit.cost + 1e-9) + (unit.free or 0) or (unit.free or 0)
		return limits and limits[i] and min(count, limits[i]) or count
	end

	-- The army as it is, so that a plan is never worse than doing nothing.
	if start then
		local fits = M.spirit(units, start) <= budget + 1e-9
		for i = 1, n do
			if limits and limits[i] and (start[i] or 0) > limits[i] then fits = false end
		end
		if fits then keep(start) end
	end

	-- How many armies there are, counted up to the point where it becomes too many.
	local tooMany, steps = rules.searchLimit or 60000, 0
	local function count(i, left)
		if i > n then
			steps = steps + 1
			return
		end
		for k = 0, most(i, left) do
			count(i + 1, left - max(k - (units[i].free or 0), 0) * units[i].cost)
			if steps > tooMany then return end
		end
	end
	count(1, budget)
	if steps <= tooMany then
		local counts = { }
		local function walk(i, left)
			if i > n then return keep(counts) end
			for k = 0, most(i, left) do
				counts[i] = k
				walk(i + 1, left - max(k - (units[i].free or 0), 0) * units[i].cost)
			end
			counts[i] = 0
		end
		walk(1, budget)
		return best, steps, true
	end

	if rules.searchLimit then return nil end
	local tried = 0
	local function from(counts)
		tried = tried + 1
		keep(M.fill(units, counts, budget, rules, limits).counts)
	end
	if start then from(start) end
	from({ })
	local everything = { }
	for i = 1, n do everything[i] = 1 end
	from(everything)
	for i = 1, n do
		-- As many as possible of one kind, and that kind together with one of each other.
		local single = { }
		for k = 1, n do single[k] = 0 end
		single[i] = most(i, budget)
		from(single)
		for j = 1, n do
			if j ~= i then
				local pair = { }
				for k = 1, n do pair[k] = 0 end
				pair[i], pair[j] = floor(most(i, budget) / 2), 1
				for k = 1, n do
					if k ~= i and k ~= j then pair[k] = 1 end
				end
				pair[j] = floor(most(j, budget) / 3)
				from(pair)
			end
		end
	end
	return best, tried, false
end

return M
