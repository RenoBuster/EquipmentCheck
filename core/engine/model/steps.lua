-- In which order to take the passives of a finished tree.
--
-- Plain graph work, no game rules and no engine access: what a set of passives is worth comes in as
-- a function. api/guide.lua fills it with the original calculator.
--
-- nodes = { [id] = { links = { id, ... }, target = true for passives worth heading for } }
-- Only passives of the finished tree are in it, so nothing is ever taken that has to go later.
local M = { }

local huge = math.huge

-- Passives worth heading for: those marked, and every dead end (whatever lies at the end of a branch
-- is the reason for the branch).
function M.targets(nodes)
	for id, node in pairs(nodes) do
		local count = 0
		for _, other in ipairs(node.links) do
			if nodes[other] then count = count + 1 end
		end
		node.target = node.target or count <= 1
	end
end

-- Shortest ways from what is taken to everything else, along the finished tree.
local function reach(nodes, taken, starts)
	local distance, from, queue, head = { }, { }, { }, 1
	for id in pairs(taken) do
		if nodes[id] then queue[#queue + 1] = id end
		distance[id] = 0
	end
	for _, id in ipairs(starts) do
		if nodes[id] and not distance[id] then
			distance[id], queue[#queue + 1] = 1, id
		end
	end
	table.sort(queue, function(a, b) return distance[a] < distance[b] or distance[a] == distance[b] and a < b end)
	while queue[head] do
		local id = queue[head]
		head = head + 1
		for _, other in ipairs(nodes[id].links) do
			if nodes[other] and not distance[other] then
				distance[other], from[other] = distance[id] + 1, id
				queue[#queue + 1] = other
			end
		end
	end
	return distance, from
end

-- The next way to go: the list of passives up to the target with the most value per point.
--   starts   passives that touch the starting point
--   value    function(taken) -> number (a sum of percentages), or nil to go for the nearest
--   options  { candidates = how many of the nearest targets are measured }
function M.next(nodes, taken, starts, value, options)
	local distance, from = reach(nodes, taken, starts)
	local list, rest = { }, { }
	for id, node in pairs(nodes) do
		if not taken[id] and distance[id] then
			if node.target then list[#list + 1] = id end
			rest[#rest + 1] = id
		end
	end
	if #list == 0 then list = rest end
	if #list == 0 then return nil end
	table.sort(list, function(a, b) return distance[a] < distance[b] or distance[a] == distance[b] and a < b end)

	local function way(id)
		local path = { }
		while id and not taken[id] do
			table.insert(path, 1, id)
			id = from[id]
		end
		return path
	end

	local best
	if value then
		local now = value(taken)
		for index = 1, math.min(#list, options and options.candidates or 8) do
			local path = way(list[index])
			local with = { }
			for id in pairs(taken) do with[id] = true end
			for _, id in ipairs(path) do with[id] = true end
			local worth = value(with)
			if not now or not worth then break end
			local rate = (worth - now) / #path
			if not best or rate > best.rate + 1e-9 then best = { path = path, rate = rate, target = list[index] } end
		end
	end
	if not best then best = { path = way(list[1]), rate = 0, target = list[1] } end
	return best.path, best.target, best.rate
end

-- The character level at which the n-th passive point is there: one per level from 2 on, and what
-- quests give. quests = { { level = , points = }, ... }
function M.levelOfPoint(n, quests)
	for level = 1, 100 do
		local points = level - 1
		for _, quest in ipairs(quests) do
			if quest.level <= level then points = points + quest.points end
		end
		if points >= n then return level end
	end
	return 100
end

-- The level at which quests have given n points.
function M.levelOfQuestPoint(n, quests)
	local sorted, points = { }, 0
	for index, quest in ipairs(quests) do sorted[index] = quest end
	table.sort(sorted, function(a, b) return a.level < b.level end)
	for _, quest in ipairs(sorted) do
		points = points + quest.points
		if points >= n then return quest.level end
	end
	return 100
end

-- One entry per thing with the stretch of levels it is needed for. `seen` is a list of
-- { key, from, to, ... } in order; neighbours with the same key grow together, so a gem that stays
-- from one stretch to the next is a single entry.
function M.join(seen, merge)
	local out, last = { }, { }
	for _, entry in ipairs(seen) do
		local before = last[entry.key]
		if before and entry.from <= before.to + 1 then
			before.to = math.max(before.to, entry.to)
			if merge then merge(before, entry) end
		else
			out[#out + 1] = entry
			last[entry.key] = entry
		end
	end
	return out
end

M.huge = huge
return M
