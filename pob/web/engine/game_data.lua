-- Unique items the game has and the released Path of Building does not have yet, or not as they are now.
--
-- The engine's own files stay untouched, and so do its calculations: this only adds to the list that people
-- search and the assistant is allowed to choose from (main.uniqueDB). An item that is in a build already keeps
-- the text it has there. The list is game_uniques.lua, made and checked by scripts/unique-data.py.
--
-- Every entry looks before it acts. Once the original has a unique, or no longer has the line that was out of
-- date, ours is left out and named in `known`, so that nothing has to be taken back in a hurry.
local M = { new = { }, changed = { }, known = { }, failed = { } }

local function plain(line) return (line:gsub("{[^}]*}", "")) end

local function linesOf(raw)
	local lines = { }
	for line in raw:gmatch("[^\r\n]+") do lines[#lines + 1] = line end
	return lines
end

-- An item that has changed over time lists its versions, the last one being "Current", and marks its lines with
-- the numbers they belong to. The older versions stay as they are. Returns the word for it and the last number.
local function versionsOf(lines)
	for _, kind in ipairs({ "version", "variant" }) do
		local count, last = 0, nil
		for _, line in ipairs(lines) do
			local name = line:match("^" .. kind:gsub("^v", "V") .. ": (.+)")
			if name then count, last = count + 1, name end
		end
		if last and last:match("^Current") then return kind, count end
	end
end

-- Is the line in the current version? Second, the same line for the other versions only, or nothing.
local function split(line, kind, count)
	if not kind then return true end
	local numbers = line:match("{" .. kind .. ":([%d,]+)}")
	local others = { }
	if not numbers then
		for number = 1, count - 1 do others[number] = number end
		return true, "{" .. kind .. ":" .. table.concat(others, ",") .. "}" .. line
	end
	local current = false
	for number in numbers:gmatch("%d+") do
		if tonumber(number) == count then current = true else others[#others + 1] = number end
	end
	return current, #others > 0 and line:gsub("{" .. kind .. ":[%d,]+}", "{" .. kind .. ":" .. table.concat(others, ",") .. "}", 1) or nil
end

-- The text of the original with our change, or nothing and the reason.
local function edit(raw, change)
	local lines = linesOf(raw)
	local kind, count = versionsOf(lines)
	local present = { }
	for _, line in ipairs(lines) do
		if split(line, kind, count) then present[plain(line)] = true end
	end
	for _, line in ipairs(change.cut or { }) do
		if not present[line] then return nil, "it no longer has \"" .. line .. "\"" end
	end
	for _, line in ipairs(change.add or { }) do
		if present[plain(line)] then return nil, "it has \"" .. plain(line) .. "\" by now" end
	end
	if change.base then
		if lines[2] ~= change.was then return nil, "its base is no longer " .. change.was end
		lines[2] = change.base
	end
	-- An original without implicits has no line that says how many there are. It belongs below the head of the item.
	if change.implicits then
		local head, counted = 2, false
		for index, line in ipairs(lines) do
			counted = counted or line:match("^Implicits: %d") ~= nil
			if index == head + 1 and (line:match("^%u%l+: ") or line:match("^Requires ") or line:match("^LevelReq")) then head = index end
		end
		if not counted then table.insert(lines, head + 1, "Implicits: 0") end
	end
	local cut = { }
	for _, line in ipairs(change.cut or { }) do cut[line] = true end
	local out, placed, skip = { }, false, 0
	local function place()
		if not placed then
			for _, line in ipairs(change.add or { }) do out[#out + 1] = (kind and "{" .. kind .. ":" .. count .. "}" or "") .. line end
		end
		placed = true
	end
	for index, line in ipairs(lines) do
		local implicits = tonumber(line:match("^Implicits: (%d+)"))
		local current, others = split(line, kind, count)
		if skip > 0 then
			skip = skip - 1
		elseif index > 2 and change.level and line:match("^Requires Level %d+$") then
			-- The new one stands below the base already.
		elseif implicits and change.implicits then
			skip = implicits
			out[#out + 1] = "Implicits: " .. #change.implicits
			for _, implicit in ipairs(change.implicits) do out[#out + 1] = implicit end
		elseif current and cut[plain(line)] then
			place()
			out[#out + 1] = others
		else
			out[#out + 1] = line
		end
		if index == 2 and change.level and change.level > 0 then out[#out + 1] = "Requires Level " .. change.level end
	end
	place()
	return table.concat(out, "\n")
end

local function put(raw)
	local item = new("Item"):Item(raw, "UNIQUE", true)
	if not item.base then return nil end
	itemLib.addRuneforgingBaseVariants(item)
	main.uniqueDB.list[item.name] = item
	return item
end

function M.install()
	local list = require("game_uniques")
	M.version = list.version
	local originals = { }
	for _, kind in pairs(data.uniques) do
		for _, raw in pairs(kind) do
			if type(raw) == "string" then originals[linesOf(raw)[1] or ""] = raw end
		end
	end
	for _, raw in ipairs(list.new) do
		local title = linesOf(raw)[1]
		if originals[title] then
			M.known[#M.known + 1] = title
		else
			local item = put(raw)
			if item then M.new[item.name] = true else M.failed[#M.failed + 1] = title end
		end
	end
	for title, change in pairs(list.changed) do
		local raw = originals[title]
		local edited, reason = nil, "it is gone"
		if raw then edited, reason = edit(raw, change) end
		if edited then
			local before = new("Item"):Item(raw, "UNIQUE", true)
			main.uniqueDB.list[before.name] = nil
			local item = put(edited)
			if item then
				M.changed[item.name] = true
			else
				main.uniqueDB.list[before.name] = before
				M.failed[#M.failed + 1] = title
			end
		else
			M.known[#M.known + 1] = title .. ": " .. reason
		end
	end
	table.sort(M.known)
	return M
end

-- What the original has, for scripts/unique-data.py.
function M.originals()
	local out = { }
	for _, kind in pairs(data.uniques) do
		for _, raw in pairs(kind) do
			if type(raw) == "string" then
				local item = new("Item"):Item(raw, "UNIQUE", true)
				if item.base then out[#out + 1] = item end
			end
		end
	end
	return out
end

return M
