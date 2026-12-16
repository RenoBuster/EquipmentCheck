-- Interactions the damage number does not show.
--
-- The calculation rates one skill at a time. Much of what makes a build work sits between
-- skills: one creates something, another uses it. The game data says so in plain words (skill
-- descriptions and stat lines), even where the calculation has no rule for it. This module only
-- retrieves that text and measures with the engine; it holds no game rules of its own.
--
--   skills.interactions  which other gems the game text links to a skill, with the sentences
--   config.scan          what each condition the build reacts to would change, measured
local api = require("api.init")

-- ---------------------------------------------------------------- words

-- English word forms only, so that "Chaining", "Chained" and "Chains" meet. Not game knowledge.
local IRREGULAR = { frozen = "freez", froze = "freez", broken = "break", broke = "break" }

local function stem(word)
	local w = word:lower():gsub("'s$", "")
	if IRREGULAR[w] then
		return IRREGULAR[w]
	end
	local cut = false
	if #w > 5 and w:sub(-3) == "ing" then
		w, cut = w:sub(1, -4), true
	elseif #w > 4 and w:sub(-2) == "ed" then
		w, cut = w:sub(1, -3), true
	elseif #w > 4 and w:sub(-2) == "es" then
		w = w:sub(1, -3)
	elseif #w > 3 and w:sub(-1) == "s" and w:sub(-2) ~= "ss" then
		w = w:sub(1, -2)
	end
	if cut and #w > 3 then
		local last = w:sub(-1)
		if last == w:sub(-2, -2) and last ~= "l" and last ~= "s" then
			w = w:sub(1, -2) -- "stunn(ed)" -> "stun"
		end
	end
	if #w > 4 and w:sub(-1) == "e" then
		w = w:sub(1, -2)
	end
	return w
end

local function splitSentences(text)
	local out = { }
	text = api.strip(text or ""):gsub("[\r\n]+", ". ")
	-- A full stop ends a sentence only when followed by a space or the end, so "1.5" stays whole.
	text = text:gsub("([%.%!%?])%s+", "%1\n")
	for sentence in text:gmatch("[^\n]+") do
		sentence = sentence:match("^%s*(.-)%s*$")
		if #sentence > 2 then
			out[#out + 1] = sentence
		end
	end
	return out
end

-- The game writes its own terms with a capital letter. A run of capitalised words is a term.
-- Returns the runs of one sentence: each a list of { word = "Chaining", first = true|false }.
local function capitalRuns(sentence)
	local runs, run = { }, nil
	local position = 0
	for token in sentence:gmatch("%S+") do
		position = position + 1
		local core = token:match("^[%(%[\"']*(.-)[%)%]\"'%.,;:%!%?]*$") or ""
		local closes = token:match("[,;:%)%.%!%?]$") ~= nil
		if core:match("^%u[%a'%-]*$") and #core > 1 then
			run = run or { }
			run[#run + 1] = { word = core, first = position == 1 }
		else
			if run then runs[#runs + 1] = run end
			run = nil
		end
		if closes and run then
			runs[#runs + 1] = run
			run = nil
		end
	end
	if run then runs[#runs + 1] = run end
	return runs
end

-- Whether a sentence speaks of making a thing or of using it up, judged by the nearest such
-- verb before the term (else the nearest after it). English only; the sentence itself is always
-- returned so the reader can check.
local MAKES = { gain = true, grant = true, generat = true, creat = true, leav = true, appl = true, appli = true, apply = true, inflict = true, build = true, summon = true, spawn = true, produc = true }
local USES = { consum = true, spend = true, expend = true, remov = true, detonat = true, requir = true, against = true, per = true, ["while"] = true, whil = true, ["if"] = true, when = true, each = true }

local function roleOf(sentence, display)
	local s, e = sentence:find(display, 1, true)
	if not s then
		return nil
	end
	local function scan(text, backwards)
		local words = { }
		for word in text:gmatch("%a+") do words[#words + 1] = stem(word) end
		local from, to, step = 1, math.min(#words, 6), 1
		if backwards then from, to, step = #words, math.max(1, #words - 8), -1 end
		for i = from, to, step do
			if words[i] == "cannot" or words[i] == "not" or words[i] == "no" then return nil end -- "cannot inflict Shock" makes nothing
			if MAKES[words[i]] then return "makes" end
			if USES[words[i]] then return "uses" end
		end
	end
	return scan(sentence:sub(1, s - 1), true) or scan(sentence:sub(e + 1), false)
end

-- ---------------------------------------------------------------- the texts of all gems

local corpus

local function statLines(effect)
	local lines, statIds = { }, { }
	local level = effect.levels and (effect.levels[20] and 20 or 1) or 1
	local instance = { level = level, quality = 0 }
	for _, statSet in ipairs(effect.statSets or { }) do
		for _, id in ipairs(statSet.stats or { }) do statIds[#statIds + 1] = id end
		for _, pair in ipairs(statSet.constantStats or { }) do statIds[#statIds + 1] = pair[1] end
		local ok, stats = pcall(calcLib.buildSkillInstanceStats, instance, effect, statSet)
		if ok and build.data.describeStats then
			local fine, descriptions, lineMap = pcall(build.data.describeStats, stats, statSet.statDescriptionScope)
			if fine and descriptions then
				for _, line in ipairs(descriptions) do
					local stat = lineMap and lineMap[line]
					local counted = stat ~= nil and ((statSet.statMap and statSet.statMap[stat] ~= nil) or (effect.statMap and effect.statMap[stat] ~= nil))
					lines[#lines + 1] = { text = api.strip(line), counted = counted and true or false }
				end
			end
		end
	end
	return lines, statIds
end

local function buildCorpus()
	local docs, seen = { }, { }
	local ids = { }
	for gemId in pairs(build.data.gems) do ids[#ids + 1] = gemId end
	table.sort(ids)
	for _, gemId in ipairs(ids) do
		local gemData = build.data.gems[gemId]
		local effect = gemData.grantedEffect
		if effect and not effect.hideFromSideBar and not effect.legacy and gemData.name and not seen[gemData.name] then
			seen[gemData.name] = true
			local lines, statIds = statLines(effect)
			local sentences = splitSentences(effect.description)
			local fromStats = { }
			for _, line in ipairs(lines) do
				for _, sentence in ipairs(splitSentences(line.text)) do
					sentences[#sentences + 1] = sentence
					fromStats[#sentences] = true
				end
			end
			docs[#docs + 1] = {
				gemId = gemId, name = gemData.name, kind = effect.support and "support" or "active", tags = gemData.tagString, tier = gemData.Tier,
				effect = effect, description = api.strip(effect.description or ""), lines = lines, statIds = statIds, sentences = sentences, fromStats = fromStats,
			}
		end
	end
	table.sort(docs, function(a, b) return a.name < b.name end)

	-- Words that are capitalised in the middle of a sentence somewhere. A sentence's first word
	-- only counts as a term if it is one of these.
	local midCaps = { }
	for _, doc in ipairs(docs) do
		doc.runs = { }
		for index, sentence in ipairs(doc.sentences) do
			local runs = capitalRuns(sentence)
			doc.runs[index] = runs
			for _, run in ipairs(runs) do
				for _, entry in ipairs(run) do
					if not entry.first then midCaps[stem(entry.word)] = true end
				end
			end
		end
	end

	local documentCount = { }
	for _, doc in ipairs(docs) do
		doc.terms = { } -- term -> { sentence, display, words, whole, fromStats }
		local function add(stems, words, from, to, sentence, whole, fromStats)
			local key = table.concat(stems, " ", from, to)
			local record = doc.terms[key]
			if not record then
				record = { sentence = sentence, display = table.concat(words, " ", from, to), words = to - from + 1, fromStats = fromStats }
				doc.terms[key] = record
				documentCount[key] = (documentCount[key] or 0) + 1
			end
			-- "Ground" inside "Oil Ground" is not the bare term "Ground".
			if whole then record.whole = true end
		end
		for index, sentence in ipairs(doc.sentences) do
			local fromStats = doc.fromStats[index] or false
			for _, run in ipairs(doc.runs[index]) do
				local stems, words = { }, { }
				for position, entry in ipairs(run) do
					local s = stem(entry.word)
					-- The first word of a sentence is capitalised anyway; in a stat line it is never a term of its own.
					local skip = position == 1 and entry.first and (not midCaps[s] or (fromStats and #run == 1))
					if not skip then
						stems[#stems + 1] = s
						words[#words + 1] = entry.word
					end
				end
				for i = 1, #stems do
					add(stems, words, i, i, sentence, #stems == 1, fromStats)
					if i < #stems then add(stems, words, i, i + 1, sentence, #stems == 2, fromStats) end
				end
				if #stems > 2 then add(stems, words, 1, #stems, sentence, true, fromStats) end
			end
		end
		doc.runs = nil
	end
	-- A gem's tags ("Detonator", "Mark", "Slam") are terms too: a text that speaks of "Detonator
	-- skills" refers to every gem carrying that tag.
	local tagCount = { }
	for _, doc in ipairs(docs) do
		doc.tagTerms = { }
		for tag in (doc.tags or ""):gmatch("[^,]+") do
			tag = tag:match("^%s*(.-)%s*$")
			local stems = { }
			for word in tag:gmatch("%a+") do stems[#stems + 1] = stem(word) end
			local key = table.concat(stems, " ")
			if key ~= "" and not doc.tagTerms[key] then
				doc.tagTerms[key] = tag
				tagCount[key] = (tagCount[key] or 0) + 1
			end
		end
	end
	return { docs = docs, documentCount = documentCount, tagCount = tagCount, total = #docs }
end

local function getCorpus()
	api.requireBuild()
	if not corpus then
		corpus = buildCorpus()
	end
	return corpus
end

-- Stat lines of a gem the calculation has no rule for: drawbacks and conditions hide there.
function api.uncountedLines(name)
	local c = getCorpus()
	if not c.byName then
		c.byName = { }
		for _, doc in ipairs(c.docs) do c.byName[doc.name] = doc end
	end
	local lines = { }
	for _, line in ipairs(c.byName[name] and c.byName[name].lines or { }) do
		if not line.counted then lines[#lines + 1] = line.text end
	end
	return lines
end

local function findDoc(c, params)
	local wanted = tostring(params.name or params.skill or ""):lower():match("^%s*(.-)%s*$")
	if wanted == "" then
		api.fail("Name the skill gem to look at.", "bad_gem")
	end
	local partial = { }
	for _, doc in ipairs(c.docs) do
		local name = doc.name:lower()
		if name == wanted or doc.gemId == params.gemId then
			return doc
		end
		if name:find(wanted, 1, true) then partial[#partial + 1] = doc end
	end
	if #partial == 1 then
		return partial[1]
	end
	local names = { }
	for i = 1, math.min(#partial, 8) do names[i] = partial[i].name end
	api.fail(#partial == 0 and ("There is no gem called \"" .. wanted .. "\".") or ("Several gems match: " .. table.concat(names, ", ") .. "."), "bad_gem")
end

-- The sentence of a gem's text that contains `phrase` as whole words, if any.
local function sentenceWith(doc, phrase)
	for _, sentence in ipairs(doc.sentences) do
		local from = 1
		while true do
			local s, e = sentence:find(phrase, from, true)
			if not s then break end
			local before, after = sentence:sub(s - 1, s - 1), sentence:sub(e + 1, e + 1)
			if not before:match("%a") and not after:match("%a") then
				return sentence
			end
			from = e + 1
		end
	end
end

local function statAbout(doc, otherName)
	if not otherName:find(" ", 1, true) then
		return nil -- single words are too ambiguous inside stat ids
	end
	local snake = "_" .. otherName:lower():gsub("[^%a]+", "_") .. "_"
	for _, id in ipairs(doc.statIds) do
		if ("_" .. id .. "_"):find(snake, 1, true) then
			return id
		end
	end
end

local function weaponNote(a, b)
	local mine, theirs = a.effect.weaponTypes, b.effect.weaponTypes
	if not mine or not theirs or not next(mine) or not next(theirs) then
		return nil
	end
	local names = { }
	for weapon in pairs(theirs) do
		if mine[weapon] then return nil end
		names[#names + 1] = weapon
	end
	table.sort(names)
	return "needs another weapon: " .. table.concat(names, ", ")
end

-- Config options whose label uses the same game term, so the assistant knows it can be measured.
local configTerms
local function configFor(term)
	if not configTerms then
		configTerms = { }
		for _, varData in ipairs(LoadModule("Modules/ConfigOptions")) do
			if varData.var and type(varData.label) == "string" and not tostring(varData.var):match("^quest") then
				local label = api.strip(varData.label):gsub(":$", "")
				for _, run in ipairs(capitalRuns(label)) do
					local stems = { }
					for _, entry in ipairs(run) do stems[#stems + 1] = stem(entry.word) end
					for i = 1, #stems do
						for j = i, #stems do
							local key = table.concat(stems, " ", i, j)
							configTerms[key] = configTerms[key] or { }
							local list = configTerms[key]
							if #list < 6 then list[#list + 1] = { var = varData.var, label = label } end
						end
					end
				end
			end
		end
	end
	local found = configTerms[term]
	if found and #found <= 4 then
		return found
	end
end

api.register("skills.interactions", function(params)
	local c = getCorpus()
	local subject = findDoc(c, params)
	local limit = math.min(tonumber(params.limit) or 10, 30)
	local rareLimit = math.max(12, math.floor(c.total * 0.06))
	local log = math.log

	local partners = { }
	for _, other in ipairs(c.docs) do
		if other ~= subject and other.name ~= subject.name then
			local entry = { name = other.name, kind = other.kind, tags = other.tags, tier = other.tier, score = 0, shared = { } }
			-- Does one name the other?
			local here = sentenceWith(subject, other.name)
			if here then
				entry.namedByThisSkill = here
				entry.score = entry.score + 6
			end
			local there = sentenceWith(other, subject.name)
			if there then
				entry.namesThisSkill = there
				entry.score = entry.score + 6
			end
			local statHere, statThere = statAbout(subject, other.name), statAbout(other, subject.name)
			if statHere or statThere then
				entry.dataStat = statHere or statThere
				entry.score = entry.score + 5
			end
			-- Shared game terms, the rarer the more telling.
			local shared = { }
			for term, mine in pairs(subject.terms) do
				local theirs = other.terms[term]
				local count = c.documentCount[term] or 1
				if theirs and count <= rareLimit then
					local eligible
					if mine.words > 1 then
						eligible = mine.whole or theirs.whole
					else
						eligible = mine.whole and theirs.whole and (count <= 12 or not (mine.fromStats and theirs.fromStats))
					end
					if eligible then
						shared[#shared + 1] = { term = term, display = mine.display, words = mine.words, weight = log(c.total / count), count = count, here = mine.sentence, there = theirs.sentence,
							roleHere = roleOf(mine.sentence, mine.display), roleThere = roleOf(theirs.sentence, theirs.display), bothStats = mine.fromStats and theirs.fromStats }
					end
				end
				-- The other gem carries a tag this text speaks of (and this gem does not carry it itself).
				local tag = other.tagTerms[term]
				local tagged = c.tagCount[term] or 0
				if tag and not theirs and mine.whole and not mine.fromStats and not subject.tagTerms[term] and tagged <= rareLimit then
					shared[#shared + 1] = { term = term, display = mine.display, words = mine.words, weight = log(c.total / math.max(tagged, 1)) * 1.5, count = tagged, here = mine.sentence, there = "(this gem is tagged " .. tag .. ")", tagLink = true }
				end
			end
			for term, theirs in pairs(other.terms) do
				local tag = subject.tagTerms[term]
				local tagged = c.tagCount[term] or 0
				if tag and not subject.terms[term] and theirs.whole and not theirs.fromStats and not other.tagTerms[term] and tagged <= rareLimit then
					shared[#shared + 1] = { term = term, display = theirs.display, words = theirs.words, weight = log(c.total / math.max(tagged, 1)) * 1.5, count = tagged, here = "(this skill is tagged " .. tag .. ")", there = theirs.sentence, tagLink = true }
				end
			end
			table.sort(shared, function(a, b)
				if a.words ~= b.words then return a.words > b.words end
				return a.weight > b.weight
			end)
			-- A phrase already covers the shorter phrases inside it.
			local covered, kept = { }, { }
			for _, item in ipairs(shared) do
				if not covered[item.term] then
					kept[#kept + 1] = item
					local parts = { }
					for word in item.term:gmatch("%S+") do parts[#parts + 1] = word end
					for i = 1, #parts do
						for j = i, #parts do covered[table.concat(parts, " ", i, j)] = true end
					end
				end
			end
			local telling = false
			for _, item in ipairs(kept) do
				if item.tagLink then
					item.link = "refers to gems with this tag"
					telling = true
				elseif item.roleHere and item.roleThere and not item.bothStats then
					if item.roleHere ~= item.roleThere then
						item.weight = item.weight * 2
						item.link = item.roleHere == "makes" and "this skill makes it, the other uses it" or "the other makes it, this skill uses it"
						telling = true
					else
						item.weight = item.weight * 0.5
						item.link = "both " .. (item.roleHere == "makes" and "make" or "use") .. " it"
					end
				else
					if item.words == 1 then item.weight = item.weight * 0.5 end
					item.link = "same term"
					if (item.words > 1 and item.count <= 12) or item.count <= 6 then telling = true end
				end
			end
			table.sort(kept, function(a, b) return a.weight > b.weight end)
			for i = 1, math.min(#kept, 3) do
				local item = kept[i]
				entry.score = entry.score + item.weight
				entry.shared[i] = { term = item.display, inGems = item.count, link = item.link, here = item.here, there = item.there, config = configFor(item.term) and api.array(configFor(item.term)) or nil }
			end
			entry.shared = api.array(entry.shared)
			entry.weapon = weaponNote(subject, other)
			if here or there or statHere or statThere or telling then
				partners[#partners + 1] = entry
			end
		end
	end
	table.sort(partners, function(a, b)
		if a.score ~= b.score then return a.score > b.score end
		return a.name < b.name
	end)
	local skills, supports = { }, { }
	for _, entry in ipairs(partners) do
		local into = entry.kind == "support" and supports or skills
		if #into < limit then
			entry.score = math.floor(entry.score * 10 + 0.5) / 10
			into[#into + 1] = entry
		end
	end

	local notCounted = { }
	for _, line in ipairs(subject.lines) do
		if not line.counted and #notCounted < 14 then
			notCounted[#notCounted + 1] = line.text
		end
	end
	return {
		skill = { name = subject.name, kind = subject.kind, tags = subject.tags, description = subject.description },
		notCounted = api.array(notCounted),
		skills = api.array(skills),
		supports = api.array(supports),
		searched = c.total,
	}
end)

-- ---------------------------------------------------------------- conditions

-- Every on/off condition the build reacts to (the options the Config tab shows for it), switched
-- once and measured. Nothing is kept. What is on is measured as "without it".
api.register("config.scan", function(params)
	api.requireBuild()
	local tab = build.configTab
	local input = tab.input
	local limit = math.min(tonumber(params.limit) or 25, 60)
	local calcFunc, baseOutput = api.calculator()
	local rows, numeric, evaluated = { }, { }, 0
	local deadline = os.clock() + 40
	local function num(value)
		return type(value) == "number" and value == value and math.abs(value) ~= math.huge and value or 0
	end
	local baseDPS = math.max(num(baseOutput.CombinedDPS), num(baseOutput.TotalDPS))
	local section
	local ok, err = pcall(function()
		for _, varData in ipairs(LoadModule("Modules/ConfigOptions")) do
			if varData.section then
				section = varData.section
			elseif varData.var and varData.apply and not tostring(varData.var):match("^quest") then
				local control = tab.varControls[varData.var]
				local shown = control and control:IsShown()
				if shown and varData.type == "check" and os.clock() < deadline then
					local before = input[varData.var]
					local isOn = before and true or false
					input[varData.var] = (not isOn) and true or nil
					tab:BuildModList()
					local fine, output = pcall(calcFunc)
					input[varData.var] = before
					evaluated = evaluated + 1
					if fine then
						local changes = api.compareOutputs(baseOutput, output)
						if #changes > 0 then
							local dps = math.max(num(output.CombinedDPS), num(output.TotalDPS))
							local tip = varData.tooltip
							if type(tip) == "function" then
								local good, text = pcall(tip, tab.modList, build)
								tip = good and text or nil
							end
							rows[#rows + 1] = {
								var = varData.var, label = api.strip(varData.label or varData.var):gsub(":$", ""), section = section,
								currently = isOn, measured = isOn and "switched off" or "switched on",
								dpsBefore = baseDPS, dpsAfter = dps, dpsPercent = baseDPS > 0 and (dps / baseDPS * 100 - 100) or nil,
								tooltip = type(tip) == "string" and api.strip(tip) or nil,
								changes = changes,
							}
						end
					end
				elseif shown and (varData.type == "count" or varData.type == "integer" or varData.type == "countAllowZero" or varData.type == "list") and not input[varData.var] then
					numeric[#numeric + 1] = { var = varData.var, label = api.strip(varData.label or varData.var):gsub(":$", ""), type = varData.type }
				end
			end
		end
	end)
	tab:BuildModList()
	api.recalc()
	if not ok then
		error(err, 0)
	end
	table.sort(rows, function(a, b)
		local x, y = math.abs(a.dpsPercent or 0), math.abs(b.dpsPercent or 0)
		if x ~= y then return x > y end
		return #a.changes > #b.changes
	end)
	local total = #rows
	for i = #rows, limit + 1, -1 do rows[i] = nil end
	for i = #numeric, 31, -1 do numeric[i] = nil end
	return { evaluated = evaluated, withEffect = total, conditions = api.array(rows), numericOptions = api.array(numeric) }
end)
