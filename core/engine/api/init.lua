-- PoB2 Web: RPC dispatch and shared helpers.
--
-- Rule of the house: handlers never re-implement game rules. They call into the
-- original PoB objects (spec, skillsTab, itemsTab, configTab, calcsTab) and only
-- translate the results into plain JSON-friendly tables.

local api = { handlers = { } }
-- Sub-modules require this module while it is still loading.
package.loaded["api.init"] = api

local json = require("dkjson")

-- Marks a table so dkjson writes {} / [] even when it is empty.
function api.object(t)
	return setmetatable(t or { }, { __jsontype = "object" })
end
function api.array(t)
	return setmetatable(t or { }, { __jsontype = "array" })
end

-- Raise an error that is meant for the person using the app, not for the log.
function api.fail(message, code)
	error({ userMessage = message, code = code }, 0)
end

-- A note as the person wrote it; nothing at all when it is empty.
function api.noteText(text)
	text = tostring(text or ""):gsub("\r\n?", "\n"):gsub("^%s+", ""):gsub("%s+$", "")
	return text ~= "" and text:sub(1, 1500) or nil
end

function api.strip(text)
	if type(text) ~= "string" then
		return text
	end
	return (text:gsub("%^x%x%x%x%x%x%x", ""):gsub("%^%d", ""))
end

-- Popups are the desktop app's way of asking or telling something. Headless there is
-- nobody to click them, so they are collected and closed.
function api.drainPopups()
	local titles = { }
	while main.popups[1] do
		local popup = main.popups[1]
		titles[#titles + 1] = api.strip(popup.title or "")
		main:ClosePopup()
	end
	return titles
end

function api.checkPrompt()
	if launch.promptMsg then
		local message = api.strip(launch.promptMsg)
		launch.promptMsg = nil
		-- The desktop app appends its version and keyboard hints to every error prompt.
		message = message:gsub("\nv[%d%.]+%s*\nPress Enter.*$", ""):gsub("\nPress Enter.*$", ""):gsub("^Error:%s*", ""):gsub("%s+$", "")
		api.fail(message, "engine")
	end
end

-- Run one engine frame. The frame is where PoB rebuilds its calculation output.
function api.frame()
	runCallback("OnFrame")
	api.checkPrompt()
end

function api.recalc()
	build.buildFlag = true
	api.frame()
	-- Automatic level scaling changes the level inside the frame that computed the
	-- output, so a second frame is needed for the output to match the new level.
	if build.buildFlag then
		api.frame()
	end
end

function api.requireBuild()
	if not build or not build.spec or not build.calcsTab or not build.calcsTab.mainOutput then
		api.fail("No build is loaded.", "no_build")
	end
	return build
end

function api.register(name, fn)
	api.handlers[name] = fn
end

function api.dispatch(method, params)
	local handler = api.handlers[method]
	if not handler then
		api.fail("Unknown method: " .. tostring(method), "unknown_method")
	end
	return handler(params)
end

api.json = json

for _, name in ipairs({ "build", "minions", "interactions", "combos", "army", "plugin" }) do
	local ok, err = pcall(require, "api." .. name)
	if not ok then
		if not tostring(err):match("module 'api%." .. name .. "' not found") then
			error(err, 0)
		end
	end
end

return api
