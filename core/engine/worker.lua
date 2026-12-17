-- PoB2 Web: engine worker
--
-- Runs the unmodified Path of Building calculation engine headless and exposes it
-- as a JSON-lines RPC service on stdin/stdout. One worker holds exactly one build.
--
-- Must be started with the working directory set to <repo>/src:
--   cd src && luajit ../web/engine/worker.lua
--
-- Protocol (one JSON document per line):
--   -> {"id": 1, "method": "build.summary", "params": {...}}
--   <- {"id": 1, "result": {...}}            on success
--   <- {"id": 1, "error": {"message": ".."}} on failure
-- Everything the engine prints goes to stderr so stdout stays a clean channel.

local protocolOut = io.stdout
protocolOut:setvbuf("full")

local function toStderr(...)
	local n = select("#", ...)
	local parts = { }
	for i = 1, n do
		parts[i] = tostring((select(i, ...)))
	end
	io.stderr:write(table.concat(parts, "\t"), "\n")
end
print = toStderr

-- Main.lua treats arg[1] as a build link to download; a worker never wants that.
arg = { }

local enginePath = os.getenv("POB_ENGINE_PATH") or "../web/engine"
package.path = enginePath .. "/?.lua;" .. package.path

local bootStart = os.clock()
dofile("HeadlessWrapper.lua")

-- The headless stubs return a constant clock and no zlib; the engine uses both.
local host = require("host")
host.install()

if not build or launch.promptMsg then
	io.stderr:write("engine failed to start: " .. tostring(launch.promptMsg) .. "\n")
	os.exit(1)
end

-- Preview variants run the same engine with corrected game data; the live site sets no variant.
local overlay = require("overlay").install(os.getenv("POB_VARIANT"))

-- Unique items that the game has and this release of the engine does not have yet. Only the list to choose from.
local gameData = require("game_data").install()

local json = require("dkjson")
local api = require("api.init")
api.bootSeconds = os.clock() - bootStart

local function reply(payload)
	local text, err = json.encode(payload)
	if not text then
		text = json.encode({ id = payload.id, error = { message = "encode failed: " .. tostring(err) } })
	end
	protocolOut:write(text, "\n")
	protocolOut:flush()
end

reply({ event = "ready", bootSeconds = api.bootSeconds, version = launch.versionNumber, variant = overlay.name and { name = overlay.name, title = overlay.title, about = overlay.about } or nil })

for line in io.lines() do
	if line ~= "" then
		local request, _, decodeErr = json.decode(line)
		if type(request) ~= "table" then
			reply({ error = { message = "invalid request: " .. tostring(decodeErr) } })
		elseif request.method == "sys.exit" then
			reply({ id = request.id, result = true })
			break
		else
			local started = os.clock()
			local ok, result = xpcall(function()
				return api.dispatch(request.method, request.params or { })
			end, function(err)
				if type(err) == "table" and err.userMessage then
					return err
				end
				return { message = tostring(err), trace = debug.traceback("", 2) }
			end)
			if ok then
				reply({ id = request.id, result = result, ms = math.floor((os.clock() - started) * 1000 + 0.5) })
			else
				local message = result.userMessage or result.message
				if not result.userMessage then
					io.stderr:write("rpc " .. tostring(request.method) .. " failed: " .. tostring(message) .. "\n" .. tostring(result.trace) .. "\n")
				end
				reply({ id = request.id, error = { message = message, user = result.userMessage ~= nil, code = result.code } })
				-- A failed call may have left a prompt behind; never let it leak into the next call.
				launch.promptMsg = nil
			end
		end
	end
end
