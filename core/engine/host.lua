-- Host functions the headless stubs leave empty: a real clock and zlib.
local host = { }

local ffi = require("ffi")

local zlib
local function loadZlib()
	if zlib ~= nil then
		return zlib
	end
	local ok, lib = pcall(ffi.load, "z")
	if not ok then
		ok, lib = pcall(ffi.load, "libz.so.1")
	end
	if not ok then
		zlib = false
		return false
	end
	ffi.cdef[[
		unsigned long compressBound(unsigned long sourceLen);
		int compress2(uint8_t *dest, unsigned long *destLen, const uint8_t *source, unsigned long sourceLen, int level);
		int uncompress(uint8_t *dest, unsigned long *destLen, const uint8_t *source, unsigned long sourceLen);
	]]
	zlib = lib
	return lib
end

-- zlib-wrapped deflate, the format PoB build codes and data tables use.
function host.deflate(data)
	local lib = loadZlib()
	if not lib or not data then
		return ""
	end
	local bound = lib.compressBound(#data)
	local buf = ffi.new("uint8_t[?]", bound)
	local len = ffi.new("unsigned long[1]", bound)
	if lib.compress2(buf, len, data, #data, 9) ~= 0 then
		return ""
	end
	return ffi.string(buf, len[0])
end

function host.inflate(data)
	local lib = loadZlib()
	if not lib or not data or #data == 0 then
		return ""
	end
	local size = math.max(#data * 8, 65536)
	for _ = 1, 12 do
		local buf = ffi.new("uint8_t[?]", size)
		local len = ffi.new("unsigned long[1]", size)
		local rc = lib.uncompress(buf, len, data, #data)
		if rc == 0 then
			return ffi.string(buf, len[0])
		elseif rc ~= -5 then -- anything but Z_BUF_ERROR is a real failure
			return ""
		end
		size = size * 4
	end
	return ""
end

function host.install()
	local clockStart = os.clock()
	function GetTime()
		return math.floor((os.clock() - clockStart) * 1000)
	end
	if loadZlib() then
		function Deflate(data)
			return host.deflate(data)
		end
		function Inflate(data)
			return host.inflate(data)
		end
	end
end

return host
