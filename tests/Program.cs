using System.Diagnostics;
using EquipmentCheck;
using Newtonsoft.Json.Linq;
using PluginShared;

// Runs without the game and without ExileCore2: everything that reads or draws is left out, everything that thinks is in.
//   dotnet run --project tests            all tests
//   dotnet run --project tests -- rating  only the group "rating"
Console.OutputEncoding = System.Text.Encoding.UTF8;
var root = FindRoot();
var only = args.FirstOrDefault();
var failed = 0;

void Test(string name, bool ok, string detail = "")
{
    if (!ok) failed++;
    Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {name}{(detail.Length > 0 ? $"  ({detail})" : "")}");
}

async Task Group(string name, Func<Task> tests)
{
    if (only != null && only != name) return;
    Console.WriteLine(name);
    await tests();
}

// ---------------------------------------------------------------- sample data

var sample = JObject.Parse(File.ReadAllText(Path.Join(root, "tests", "sample-character.json")));
ItemData Item(string itemClass, string name, params string[] mods) => new(itemClass, name, "", 20, [.. mods]);
var worn = new Dictionary<string, ItemData>
{
    ["Weapon1"] = Item("Sceptre", "Rattling Sceptre", "30% increased Spirit", "Allies in your Presence deal 25% increased Damage"),
    ["Offhand1"] = Item("Focus", "Tonal Focus", "+15 to maximum Energy Shield") with { ShieldBase = 43 },
    ["Helm1"] = Item("Helmet", "Guarded Helm", "+2 to Level of all [Minion] Skills", "+10 to maximum Life") with { ArmourBase = 47, EvasionBase = 41 },
    ["Amulet1"] = Item("Amulet", "Bloodstone Amulet", "+30 to maximum Life", "+10% to [Resistances|Cold Resistance]") with { Implicits = ["+30 to maximum Life"] },
    ["BodyArmour1"] = Item("Body Armour", "Bone Raiment", "20% increased [EnergyShield|Energy Shield]") with { ShieldBase = 71 },
    ["Ring1"] = Item("Ring", "Topaz Ring", "+25% to Lightning Resistance", "+20 to maximum Mana") with { Implicits = ["+25% to Lightning Resistance"] },
    ["Ring2"] = Item("Ring", "Ruby Ring", "+28% to Fire Resistance", "+14 to maximum Life") with { Implicits = ["+28% to Fire Resistance"] },
    ["Gloves1"] = Item("Gloves", "Sombre Gloves", "+17 to maximum Energy Shield") with { ShieldBase = 21 },
    ["Belt1"] = Item("Belt", "Linen Belt", "+10 to Strength"),
    ["Boots1"] = Item("Boots", "Braced Sabatons", "10% increased Movement Speed", "+16 to maximum Life") with { ArmourBase = 41, EvasionBase = 36 }
};
Resistances Res(int fire, int cold, int lightning, int chaos) => new(
    new Dictionary<string, int> { ["fire"] = fire, ["cold"] = cold, ["lightning"] = lightning, ["chaos"] = chaos },
    new Dictionary<string, int> { ["fire"] = 75, ["cold"] = 75, ["lightning"] = 75, ["chaos"] = 75 });
OwnedGem[] gems = [new("skillgemskeletalarsonist", 8, false), new("supportgemfireinfusion", 1, false, "skillgemskeletalarsonist"), new("skillgemragingspirits", 7, false), new("skillgemflamewall", 3, true)];
var build = BuildFile.FromGems("Sample", gems);
var profile = BuildProfile.From(build, 27);
profile.Defences = new Defences(520, 440, 50, 40);
var options = new TradeOptions { League = "Standard", Level = 27, Str = 49, Dex = 14, Int = 78, Budget = TradeSearch.TypicalBudget(27), Resistance = Res(33, 68, 33, 0), FreeSpirit = 40 };
List<SlotWish> noWishes = [];

// ---------------------------------------------------------------- tests

await Group("build", () =>
{
    Test("socketed gems become a build", build.Skills.Count == 2 && build.Skills[0].Supports.Count == 1, $"{build.Skills.Count} skills");
    Test("gems in the inventory are left out", build.Skills.All(s => s.Key != "skillgemflamewall"));
    Test("recognised as a minion build", profile.Minion > 0.9 && profile.Attack < 0.1, profile.Describe());
    Test("gem data loaded", GemTiers.Count > 300 && TradeMods.All.Count > 20, $"{GemTiers.Count} gems, {TradeMods.All.Count} classes");
    return Task.CompletedTask;
});

await Group("guides", () =>
{
    // What public build files look like: the official example of the game, guides written for people, copies of finished gear
    var official = BuildFile.Parse("""
        { "name": "Example", "passives": ["melee17", { "id": "strength17", "additional_text": "<m>{<red>{Strength}}" }], "skills": ["Metadata/Items/Gems/SkillGemEarthquake",
          { "id": "Metadata/Items/Gems/SkillGemBoneshatter", "level_interval": 12, "support_skills": ["Metadata/Items/Gems/SupportGemFastForward", { "id": "Metadata/Items/Gems/SupportGemTireless", "level_interval": [20, 40] }] }],
          "inventory_slots": [{ "inventory_id": "Helm1" }] }
        """);
    Test("entries may be just an id", official.Passives.Count == 2 && official.Passives[0].Id == "melee17" && official.Skills.Count == 2 && official.Skills[1].Supports.Count == 2 && official.Skills[1].Supports[0].Key == "supportgemfastforward");
    Test("a level may be a single number", official.Skills[1].From == 12 && official.Skills[1].To == 100 && official.Skills[1].Supports[1].To == 40 && official.Skills[0].IsActive(1));
    Test("broken parts do not break the file", BuildFile.Parse("""{ "passives": [5, null, "a"], "skills": null, "inventory_slots": [{ "inventory_id": "Helm1", "level_interval": "x" }] }""") is { Passives.Count: 1, Skills.Count: 0, Slots.Count: 1 });

    SlotWish Read(string text, string slot = "Ring1") => GearLogic.Read(new SlotEntry { InventoryId = slot, Note = text });
    bool Wants(SlotWish s, string mod) => s.Wishes.Any(w => GearLogic.Fits(w, GearLogic.Words(mod)));
    var vague = Read("<silver>{Any Ring}\n\n<grey>{Stat Priority\n-------------------\n1. Flat damage to attacks\n2. Increased Health\n3. Increased Resistances}");
    Test("'Increased Health' means life, 'Increased Resistances' any resistance", Wants(vague, "+50 to maximum Life") && Wants(vague, "+20% to Cold Resistance"));
    Test("'Flat damage to attacks' means every element", Wants(vague, "Adds 3 to 7 Fire damage to Attacks") && Wants(vague, "Adds 3 to 7 Physical Damage to Attacks") && !Wants(vague, "#% increased Spell Damage"));
    var chat = Read("+ levels, life + res, 30% MS", "Boots1");
    Test("chat style", Wants(chat, "+2 to Level of all Spell Skills") && Wants(chat, "+50 to maximum Life") && Wants(chat, "+20% to Fire Resistance") && Wants(chat, "20% increased Movement Speed"), string.Join(", ", chat.Wishes.Select(w => w.Text)));
    Test("explanations are not wishes", Read("Buy the level 28 bow in town and add 2 sockets", "Weapon1").Wishes.Count == 0 && Read("10% - lvl 1\n15% - lvl 16", "Boots1").Wishes.Count == 0);
    Test("minion crit is not your own crit", !Wants(Read("Minions have increased Critical Hit Chance."), "20% increased Critical Hit Chance"));

    // A poor guide must never hide what the character needs
    GearCheck Check(params (string Slot, string Text)[] notes) => GearCheck.Evaluate(notes.Select(n => Read(n.Text, n.Slot)).ToList(), worn, _ => null, GearWeights.Empty, profile, options);
    var none = Check();
    var poor = Check([.. GearCheck.SlotNames.Select(s => (s, "1. #% increased Rarity of Items found\n2. +# to Stun Threshold\n3. Adds # to # Physical Damage to Attacks"))]);
    double Ideal(GearCheck c, string slot) => c.States.First(s => s.SlotId == slot).Ideal;
    Test("useless wishes do not change the advice", none.Quick.Select(s => s.SlotId).Order().SequenceEqual(poor.Quick.Select(s => s.SlotId).Order()), string.Join(", ", poor.Quick.Select(s => s.SlotId)));
    Test("resistances stay wanted even if the guide forgets them", poor.States.First(s => s.SlotId == "Gloves1").Mods.Any(m => m.Text.Contains("Fire Resistance")) && Math.Abs(Ideal(poor, "Gloves1") / Ideal(none, "Gloves1") - 1) < 0.35);

    var foreign = BuildFile.Parse("""{ "skills": ["Metadata/Items/Gems/SkillGemEarthquake", "Metadata/Items/Gems/SkillGemBoneshatter"] }""");
    Test("a guide for another build: the socketed gems count", BuildProfile.For(foreign, build, 27).Minion > 0.9);
    Test("a guide without skills: the socketed gems count", BuildProfile.For(BuildFile.Parse("{}"), build, 27).Minion > 0.9);
    Test("a fitting guide decides itself", BuildProfile.For(BuildFile.Parse("""{ "skills": ["Metadata/Items/Gems/SkillGemSkeletalArsonist", "Metadata/Items/Gems/SkillGemEarthquake"] }"""), build, 27).Attack > 0.5);

    // The guide names another weapon type than the one that is worn: both are considered
    var staff = new Dictionary<string, ItemData>(worn) { ["Weapon1"] = Item("Staff", "Ashen Staff", "20% increased Cast Speed") };
    var both = GearCheck.Evaluate([Read("Attuned Wand\n1. +# to Level of all Spell Skills", "Weapon1")], staff, n => n == "Attuned Wand" ? "Wand" : null, GearWeights.Empty,
        BuildProfile.From(BuildFile.Parse("""{ "skills": ["Metadata/Items/Gems/SkillGemSpark"] }"""), 27), options).States.First(s => s.SlotId == "Weapon1");
    Test("worn and wanted weapon type are both rated", both.ItemClass == "Wand" && both.WornType is { ItemClass: "Staff", Full.Mods.Count: > 1 }, $"{both.ItemClass}, {both.WornType?.ItemClass}");
    return Task.CompletedTask;
});

await Group("rating", () =>
{
    Test("markup is removed", GearLogic.Clean("+14% to [Resistances|Fire Resistance]") == "+14% to Fire Resistance");
    Test("resistances are added up", Resistances.On(["+14% to [Resistances|Fire Resistance]", "+10% to all Elemental Resistances", "Minions have +20% to all Elemental Resistances"]) is var r && r["fire"] == 24 && r["cold"] == 10);
    Rating Rate(ItemData i) => GearLogic.Rate(noWishes, i, 27, _ => null, 0, GearWeights.Empty, profile);
    var strong = Rate(Item("Amulet", "Azure Amulet", "+1 to Level of all Minion Skills", "+20 to Spirit"));
    var weak = Rate(Item("Amulet", "Azure Amulet", "+12 to maximum Mana", "10% increased Light Radius"));
    Test("minion levels beat filler mods", strong.Points > (weak?.Points ?? 0) + 3, $"{strong.Points:0.0} against {weak?.Points ?? 0:0.0}");
    var robe = new ItemData("Body Armour", "Silk Robe", "", 1, []) { Identified = false };
    Test("ground: nothing about unidentified items", Rate(robe) is var unknown && !GearLogic.HintOnGround(unknown?.Item ?? robe, unknown, null) && !GearLogic.HintOnGround(strong.Item with { Identified = false }, strong, 20));
    Test("ground: identified and matching", GearLogic.HintOnGround(strong.Item, strong, null));
    var useless = Item("Amulet", "Azure Amulet", "10% increased Light Radius");
    Test("ground: without a matching mod only if it measures better", Rate(useless) is var none && none is not { Tier: > 0 } && !GearLogic.HintOnGround(useless, none, null) && !GearLogic.HintOnGround(useless, none, -4) && GearLogic.HintOnGround(useless, none, 3));
    var hammer = new ItemData("Two Hand Mace", "Anvil Maul", "", 67, ["103% increased Physical Damage", "Adds 26 to 33 Physical Damage", "20% increased Attack Speed"]) { DamageMin = 86, DamageMax = 117, AttackMs = 909 };
    var withRunes = hammer with { Runes = ["18% increased Physical Damage", "18% increased Physical Damage"] };
    Test("runes raise the DPS the way the trade site shows it", Math.Abs(TradeSearch.Dps(withRunes, 1, true) / TradeSearch.Dps(hammer) - 2.39 / 2.03) < 0.001);
    var states = GearCheck.Evaluate(noWishes, worn, _ => null, GearWeights.Empty, profile, options).States;
    Test("nobody lacks mods that normal items cannot have", states.First(s => s.SlotId == "Belt1").Missing.All(m => !m.Text.Contains("Minion Skills")), string.Join(", ", states.First(s => s.SlotId == "Belt1").Missing.Select(m => m.Text)));
    Test("a missing minion level on the amulet is still named", states.First(s => s.SlotId == "Amulet1").Missing.Any(m => m.Text.Contains("Minion Skills")));

    // Which uniques are worth a word: measured gains against an ordinary and a very good rare
    GearCheck WithGains(double simple, double full, ItemData helmet = null, PobGain against = null)
    {
        var check = GearCheck.Evaluate(noWishes, helmet == null ? worn : new Dictionary<string, ItemData>(worn) { ["Helm1"] = helmet }, _ => null, GearWeights.Empty, profile, options);
        check.Measure((slot, text, _) => check.States.First(s => s.SlotId == slot) is var s && text == PobText.From(s.Full) ? (against ?? new PobGain(0, 0, 0)) with { Damage = full } : new PobGain(simple, 0, 0), new HashSet<string>());
        return check;
    }

    List<string> Suggested(GearCheck check, params (string Name, PobGain Gain)[] uniques)
    {
        check.SuggestUniques(slot => slot == "Helm1" ? uniques.Select(u => new UniqueGain(new UniqueItem(u.Name, "X", 1, "", ["Helm1"]), "Helm1", false, u.Gain)).OrderByDescending(u => u.Points).ToList() : [], new HashSet<string>());
        return check.States.First(s => s.SlotId == "Helm1").Uniques.Select(u => u.Item.Name).ToList();
    }

    Test("uniques: the best ones first, weak ones not at all", Suggested(WithGains(4, 10), ("weak", new(3, 0, 0)), ("good", new(12, 0, 0)), ("best", new(20, -10, 0))).SequenceEqual(["best", "good"]));
    Test("uniques: not if an ordinary item does the same", Suggested(WithGains(12, 13), ("same", new(12, 0, 0))).Count == 0);
    Test("uniques: not if a good item does far more", Suggested(WithGains(4, 40), ("small", new(12, 0, 0))).Count == 0);
    Test("uniques: not if something breaks", Suggested(WithGains(0, 0), ("spirit", new PobGain(30, 0, 0) { MissingSpirit = 20 }), ("attributes", new PobGain(30, 0, 0, true) { MissingAttribute = 40 }), ("fragile", new(60, -50, 0)), ("harmless", new(-40, 300, 0)), ("hidden drawback", new PobGain(40, 0, 0) { Drawback = true }), ("minions only", new(0, 0, 300))).Count == 0);
    Test("uniques: estimates never help a suggestion, but may stop it", Suggested(WithGains(0, 0), ("maybe", new PobGain(2, 0, 0) { Estimated = new(50, 0, 0) }), ("doubt", new PobGain(50, 0, 0) { Estimated = new(2, 0, 0) })).Count == 0);
    var crown = new ItemData("Helmet", "Guarded Helm", "Test Crown", 1, ["+10 to maximum Life"]);
    bool Replaced(GearCheck check) => check.Quick.Concat(check.Big).Any(s => s.SlotId == "Helm1");
    Test("uniques: damage comes before minions that live twice as long", Suggested(WithGains(0, 0), ("tough minions", new(9, 0, 147)), ("damage", new(33, 0, 26))).SequenceEqual(["damage", "tough minions"]));
    Test("a worn unique stays while something speaks for it", !Replaced(WithGains(2, 40, crown)) && !Replaced(WithGains(20, 40, crown, new PobGain(0, 0, 0, OldUnread: 1))) && !Replaced(WithGains(20, 40, crown, new PobGain(0, 0, 0) { MissingSpirit = 30 })));
    Test("a worn unique goes if even an ordinary item is better", Replaced(WithGains(20, 40, crown)));
    Test("nothing is suggested instead of a unique with effects no number contains", Suggested(WithGains(0, 0, crown, new PobGain(0, 0, 0, OldUnread: 1)), ("strong", new(90, 0, 0))).Count == 0 && Suggested(WithGains(0, 0, crown), ("strong", new(90, 0, 0))).Count == 1);
    Test("a worn unique is never suggested", Suggested(WithGains(0, 0, crown), ("Test Crown", new(90, 0, 0))).Count == 0);
    Test("rune table", TradeMods.FromRune("Greater Iron Rune", "Two Hand Mace").Single() == "18% increased Physical Damage" && !TradeMods.FromRune("Greater Iron Rune", "Wand").Any());
    return Task.CompletedTask;
});

await Group("trade", () =>
{
    var link = TradeSearch.ForSlot("Amulet", noWishes, _ => null, GearWeights.Empty, profile, worn["Amulet1"], options, false);
    var query = JObject.Parse(link.Json);
    Test("link leads to the official site", link.Url.StartsWith("https://www.pathofexile.com/trade2/search/poe2/Standard/"));
    Test("the link contains the whole query", JToken.DeepEquals(JObject.Parse(TradeSearch.Unpack(link.Url[(link.Url.LastIndexOf('/') + 1)..])), query));
    Test("budget is in the search", link.Price == options.Budget && link.Json.Contains($"\"price\":{{\"max\":{options.Budget}"), $"{link.Price} exalted");
    Test("only a clear win counts", link.Minimum >= link.Worn + 14, $"worn {link.Worn:0}, minimum {link.Minimum:0}");
    Test("only wearable items", (int)query.SelectToken("$..req_filters.filters.lvl.max") == 27);
    var wide = TradeSearch.ForSlot("Amulet", noWishes, _ => null, GearWeights.Empty, profile, worn["Amulet1"], options, true);
    Test("wide search: any price, lower hurdle", wide.Price == 0 && wide.Minimum < link.Minimum);
    var covered = TradeSearch.ForSlot("Ring", noWishes, _ => null, GearWeights.Empty, profile, null, options with { Resistance = Res(80, 80, 80, 80) }, false);
    Test("covered resistances are not searched", !covered.Json.Contains("_resistance\"") || !covered.Json.Contains("pseudo_total_fire"));
    // An energy shield character in a weak robe: the measured robe brings its gain through the base, the search must ask for that
    var shieldProfile = BuildProfile.From(build, 80);
    shieldProfile.Defences = new Defences(1700, 6000, 100, 100);
    var weakRobe = new ItemData("Body Armour", "Tattered Robe", "", 1, ["+100 to maximum Energy Shield", "50% increased Energy Shield"]);
    var goodRobe = new ItemData("Body Armour", "Vile Robe", "", 0, ["80% increased Energy Shield", "+40 to maximum Energy Shield"]) { ShieldBase = 180 };
    var plain = TradeSearch.ForSlot("Body Armour", noWishes, _ => null, GearWeights.Empty, shieldProfile, weakRobe, options with { Level = 80 }, false);
    var measured = TradeSearch.ForSlot("Body Armour", noWishes, _ => null, GearWeights.Empty, shieldProfile, weakRobe, options with { Level = 80 }, false, goodRobe);
    int? ShieldMin(TradeLink l) => (int?)JObject.Parse(l?.Json ?? "{}").SelectToken("$..equipment_filters.filters.es.min");
    var goodShield = (int)Defences.Total(goodRobe).Shield;
    Test("the search asks for the shield of the measured item, not only of your own", ShieldMin(measured) is { } m && m >= goodShield * 0.85 && m > (ShieldMin(plain) ?? 0) && measured.Required.Count(r => r.StartsWith("Energy Shield")) == 1,
        $"{ShieldMin(plain)} without, {ShieldMin(measured)} with the measured robe of {goodShield}");
    Test("budget grows with the level", TradeSearch.TypicalBudget(20) < TradeSearch.TypicalBudget(70) && TradeSearch.TypicalBudget(70) < TradeSearch.TypicalBudget(95));
    return Task.CompletedTask;
});

await Group("stall", () =>
{
    List<PlayerStall.Signs> Stall(int count, params (int, PlayerStall.Signs)[] marked)
    {
        var list = Enumerable.Range(0, count).Select(_ => new PlayerStall.Signs()).ToList();
        foreach (var (i, s) in marked) list[i] = s;
        return list;
    }

    Test("the marked item is the one", PlayerStall.Targets(Stall(25, (7, new() { Mark = true }))).SequenceEqual([7]));
    Test("no mark, no highlight", PlayerStall.Targets(Stall(25)).Count == 0);
    Test("if everything is marked, the copied item decides", PlayerStall.Targets(Enumerable.Range(0, 20).Select(i => new PlayerStall.Signs { Mark = true, Copied = i == 3 }).ToList()).SequenceEqual([3]));
    Test("prices", PlayerStall.IsPrice("~b/o 2 chaos") && PlayerStall.IsPrice("~price 5 exalted") && !PlayerStall.IsPrice("my ring") && !PlayerStall.IsPrice(null));
    return Task.CompletedTask;
});

await Group("text", () =>
{
    Test("item in Path of Building notation", PobText.From(worn["Ring1"]) == "Rarity: RARE\nItem\nTopaz Ring\nItem Level: 80\nQuality: 0\nImplicits: 1\n+25% to Lightning Resistance\n+20 to maximum Mana");
    var copied = PobText.Recognise("Item Class: Rings\r\nRarity: Rare\r\nGrim Loop\r\nSapphire Ring\r\n--------\r\nItem Level: 75\r\n--------\r\n+28% to Cold Resistance (implicit)\r\n--------\r\n+40 to maximum Life\r\n");
    Test("runes are added to a unique", PobText.WithRunes("Rarity: UNIQUE\nA\nB\nImplicits: 1\nx\ny", ["+5 to [Strength|Strength]"]) == "Rarity: UNIQUE\nA\nB\nImplicits: 2\n{enchant}{rune}+5 to Strength\nx\ny");
    Test("what counts per filled socket", PobText.From(Item("Body Armour", "Grand Regalia", "+14 to [Spirit|Spirit] per Socket filled", "+5 to Strength") with { SocketsFilled = 3 }).EndsWith("+42 to Spirit\n+5 to Strength")
        && PobText.WithRunes("Implicits: 0\n{variant:3}{range:0.5}+(10-14) to Spirit per Socket filled", null) == "Implicits: 0\n{variant:3}{range:0.5}+(20-28) to Spirit");
    Test("copied item recognised", copied is { ItemClass: "Ring", Name: "Grim Loop, Sapphire Ring" });
    Test("other texts are ignored", PobText.Recognise("Hello") == null && PobText.Recognise(null) == null && PobText.Recognise("Item Class: Waystones\nRarity: Rare\nX") == null);
    Test("copied item found again in a stall", PlayerStall.IsSame(copied, Item("Ring", "Sapphire Ring", "+28% to [Resistances|Cold Resistance]", "+40 to maximum Life")));
    return Task.CompletedTask;
});

await Group("core", async () =>
{
    async Task<bool> Until(Func<bool> done, int seconds = 90)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.Elapsed.TotalSeconds > seconds) return false;
            await Task.Delay(20);
        }

        return true;
    }

    // ExileCore2 reports Plugins/Temp/(name), the core is in Plugins/Source/(name)
    var tool = Directory.CreateTempSubdirectory("equipmentcheck").FullName;
    string Core(params string[] parts)
    {
        var folder = Path.Join([tool, .. parts]);
        foreach (var file in new[] { "host/luahost.exe", "src/HeadlessWrapper.lua" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Join(folder, file))!);
            File.WriteAllText(Path.Join(folder, file), "");
        }

        return Path.GetFullPath(folder);
    }

    var (config, compiled) = (Path.Join(tool, "config", "EquipmentCheck"), Path.Join(tool, "Plugins", "Temp", "EquipmentCheck-main"));
    Directory.CreateDirectory(compiled);
    var source = Core("Plugins", "Source", "EquipmentCheck-main", "pob");
    Test("core is found next to the source", PobCore.Find(config, compiled) == source, PobCore.Find(config, compiled));
    var own = Core("config", "EquipmentCheck", "pob");
    Test("a core in the config folder takes precedence", PobCore.Find(config, compiled) == own);

    var work = Path.Join(config, "core");
    var first = PobCore.RunCopy(source, work);
    Test("the core runs from a copy", first.StartsWith(work) && File.Exists(Path.Join(first, "host", "luahost.exe")) && PobCore.RunCopy(source, work) == first);
    File.Delete(Path.Join(first, "host", "luahost.exe"));
    Test("an incomplete copy is repaired", PobCore.RunCopy(source, work) == first && File.Exists(Path.Join(first, "host", "luahost.exe")));
    File.WriteAllText(Path.Join(source, "host", "luahost.exe"), "new version");
    var second = PobCore.RunCopy(source, work);
    Test("a new core gets a new copy, the old one is removed", second != first && Directory.GetDirectories(work).Single() == second);
    Test("without a work folder it runs in place", PobCore.RunCopy(source, null) == source);
    Directory.Delete(tool, true);

    using (var missing = new PobCalculator(Path.Join(root, "does-not-exist"), _ => { }))
    {
        missing.Character(new JObject(), "a", "a");
        Test("missing core is reported, not thrown", missing.State == PobCalculator.CoreState.Missing && missing.Fetch("Helm1", "x", null) == null);
    }

    var copies = Directory.CreateTempSubdirectory("equipmentcheck").FullName;
    using var core = new PobCalculator(Path.Join(root, "pob"), m => Console.WriteLine("       " + m), copies);
    core.Character(sample, "sample", "gems");
    Test("character is rebuilt", await Until(() => core.Model != null), core.Error);
    if (core.Model == null) return;
    Test("class, skill and notes", core.Model.ItemClass == "Witch" && core.Model.Skill != null && core.Model.Notes.Count == 0, $"{core.Model.Skill}, {string.Join("; ", core.Model.Notes)}");
    Test("updates can replace the programs while the core runs", core.Ready && Directory.EnumerateFiles(Path.Join(root, "pob", "host")).Concat(Directory.EnumerateFiles(Path.Join(root, "pob", "runtime"))).All(file =>
    {
        try { using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return true; }
        catch (IOException) { return false; }
    }));
    Test("life and energy shield match the game", core.Model.MatchQuality > 0.9, $"{core.Model.MatchQuality:0.00}");

    PobGain gain = null;
    var (amulet, better) = (PobText.From(worn["Amulet1"]), PobText.From(Item("Amulet", "Bloodstone Amulet", "+1 to Level of all Minion Skills", "+40 to maximum Life")));
    await Until(() => (gain = core.Fetch("Amulet1", amulet, amulet, true)) != null);
    Test("the same item changes nothing", gain is { Error: null } && Math.Abs(gain.Points) < 0.01);
    await Until(() => (gain = core.Fetch("Amulet1", better, amulet, true)) != null);
    Test("a minion level helps a minion build", gain is { Error: null, Damage: > 3 }, PobText.Short(gain));
    await Until(() => (gain = core.Fetch("Amulet1", "Rarity: RARE\nX\nNo Such Base\n+1 to x", amulet, true)) != null);
    Test("unknown base is an error, not a crash", gain.Error != null, gain.Error);

    var check = GearCheck.Evaluate(noWishes, worn, _ => null, GearWeights.Empty, profile, options);
    Test("gear check rates every slot", check.States.Count == 10, $"{check.States.Count}");
    Test("all slots measured", await Until(() => check.Measure((slot, fresh, old) => core.Fetch(slot, fresh, old), new HashSet<string>())));
    Console.WriteLine("       quick wins: " + string.Join(", ", check.Quick.Select(s => $"{s.SlotId} +{s.PointsSimple:0}")) + " | biggest gains: " + string.Join(", ", check.Big.Select(s => $"{s.SlotId} +{s.PointsFull:0}")));
    Test("quick wins are wins", check.Quick.Count > 0 && check.Quick.All(s => s.PointsSimple >= 3));
    Test("the helmet with +2 is not a quick win", check.Quick.All(s => s.SlotId != "Helm1"));

    // The guide is for a Sorceress, the character is a Witch. Both start at the same point, but passives differ, and the weapon sets of the guide cut the tree apart
    var misled2 = (JObject)sample.DeepClone();
    misled2["class"] = "Witch";
    misled2["ascendancy"] = "Sorceress3";
    misled2["weaponSets"] = new JObject(sample["passives"]!.Select((p, i) => new JProperty((string)p, i % 2 + 1)));
    using (var other = new PobCalculator(Path.Join(root, "pob"), m => Console.WriteLine("       " + m)))
    {
        other.Character(misled2, "misled", "gems");
        await Until(() => other.Model != null);
        Test("class and weapon sets of a foreign guide change nothing", other.Model is { ItemClass: "Witch", Notes.Count: 0 } m && Math.Abs(m.Damage - core.Model.Damage) < 1, $"{other.Model?.ItemClass}, {other.Model?.Damage:0} against {core.Model.Damage:0}");
    }

    // Uniques: their effects count even if Path of Building leaves them out
    Test("list of uniques", await Until(() => core.Uniques() != null) && core.Uniques().Count > 100 && core.Uniques().All(u => u.Level <= 27 && u.SlotIds.Count > 0), $"{core.Uniques()?.Count}");
    Test("a weapon can go with the sceptre in the other hand", core.Uniques().Any(u => u.SlotIds.Contains(PobText.OtherHand)));
    Test("drops of one boss are named, others not", core.Uniques().Any(u => u.Boss is { Length: > 0 }) && core.Uniques().Count(u => u.Boss != null) < core.Uniques().Count / 5,
        string.Join(", ", core.Uniques().Where(u => u.Boss != null).Take(3).Select(u => $"{u.Name} ({u.Boss})")));
    async Task<PobGain> Gain(string slot, string text, string old)
    {
        PobGain g = null;
        await Until(() => (g = core.Fetch(slot, text, old, true)) != null);
        return g;
    }

    // Read by Path of Building, but only used with values from its Config tab: on a build with Cold damage this line is a third of it
    var chills = (JObject)sample.DeepClone();
    chills["gems"] = new JArray(new JObject { ["id"] = "Metadata/Items/Gems/SkillGemIceShot", ["level"] = 9, ["quality"] = 0, ["supports"] = new JArray() });
    chills["items"] = new JArray(new JObject { ["slot"] = "Weapon 1", ["text"] = "Rarity: RARE\nItem\nShortbow\nItem Level: 80\nQuality: 0\nImplicits: 0\nAdds 4000 to 6000 Cold Damage" });
    using (var archer = new PobCalculator(Path.Join(root, "pob"), m => Console.WriteLine("       " + m)))
    {
        archer.Character(chills, "archer", "gems3");
        await Until(() => archer.Model != null);
        string Quiver(string line) => "Rarity: UNIQUE\nTest\nBroadhead Quiver\nItem Level: 80\nQuality: 0\nImplicits: 0\n+5 to maximum Life" + line;
        PobGain chill = null;
        await Until(() => (chill = archer.Fetch("Offhand1", Quiver("\nEnemies Chilled by your Hits increase damage taken by Chill Magnitude"), Quiver(""), true)) != null);
        Test("enemies chilled by your hits take more damage", chill is { Error: null, Damage: > 25 and < 51 }, $"{archer.Model?.Skill}, {PobText.Short(chill)}");
    }

    string Amulet(string line) => "Rarity: UNIQUE\nTest\nAzure Amulet\nItem Level: 80\nQuality: 0\nImplicits: 0\n" + line;
    var none = await Gain("Amulet1", Amulet("+1 to Strength"), amulet);
    var lives = await Gain("Amulet1", Amulet("50% chance to Avoid Death from Hits"), amulet);
    Test("an effect Path of Building does not know counts, within reason", lives is { Error: null, Open.Count: 0, Estimated: { } e } && e.Survival > none.Survival + 30 && e.Survival < none.Survival + 110, $"{none.Survival:0.0} without, {lives.Estimated?.Survival:0.0} with it");
    Test("a chance not to die is luck: it counts with the fight, not for sure", Math.Abs(lives.Survival - none.Survival) < 1 && lives.Careful.Survival < none.Survival + 1, $"{lives.Survival:0.0} for sure");
    var luck = await Gain("Amulet1", Amulet("This line exists nowhere"), amulet);
    Test("what has no number is named", luck.Open.SequenceEqual(["This line exists nowhere"]) && luck.Unread == 1, string.Join("; ", luck.Open));
    var backwards = await Gain("Amulet1", amulet, Amulet("This line exists nowhere"));
    Test("the same for the worn item", backwards.OldOpen.Count == 1 && backwards.OldUnread == 1);
    var downside = await Gain("Amulet1", Amulet("Take 100 Chaos damage per second per Endurance Charge"), amulet);
    Test("a drawback no number contains is noticed", downside is { Error: null, Drawback: true, Open.Count: 1 } && !none.Drawback && !lives.Drawback, string.Join("; ", downside.Open));
    var mace = core.Uniques().First(u => u.SlotIds.Contains(PobText.OtherHand));
    var (instead, beside) = (await Gain("Weapon1", mace.Text, PobText.From(worn["Weapon1"])), await Gain(PobText.OtherHand, mace.Text, PobText.From(worn["Weapon1"])));
    Test("the sceptre in the other hand keeps its Spirit", instead.Error == null && beside.Error == null && beside.Damage > instead.Damage, $"{mace.Name}: {PobText.Short(instead)} alone, {PobText.Short(beside)} with the sceptre");
    // The focus stays beside a mace in the main hand, and goes when the sceptre takes its place. A sceptre tried in the main hand keeps it too
    var sameSceptre = await Gain("Weapon1", PobText.From(worn["Weapon1"]) + "\n", PobText.From(worn["Weapon1"]));
    var staff = core.Uniques().First(u => u.TwoHanded && u.Type == "Staff" && u.SlotIds.Contains("Weapon1"));
    var both = await Gain("Weapon1", staff.Text, PobText.From(worn["Weapon1"]));
    Test("a weapon for both hands is known and pushes out the focus", !mace.TwoHanded && both.Error == null && both.Survival < instead.Survival - 0.5, $"{staff.Name}: {PobText.Short(both)}");
    Test("the focus counts: beside a mace it stays, for the sceptre it goes", beside.Survival < -0.5 && beside.Survival < instead.Survival - 0.5 && Math.Abs(sameSceptre.Survival) < 0.01,
        $"{instead.Survival:0.0} alone, {beside.Survival:0.0} with the sceptre, {sameSceptre.Survival:0.00} for the same sceptre");
    Test("afterwards the character is the same as before", (await Gain("Amulet1", better + "\n", amulet)).Damage is var again && Math.Abs(again - gain.Damage) < 100 && Math.Abs((await Gain("Ring1", PobText.From(worn["Ring1"]), PobText.From(worn["Ring1"]))).Points) < 0.01, $"{again:0.0}");

    // Spectres: the gem does not say which monster it is
    var raised = (JObject)sample.DeepClone();
    ((JArray)raised["gems"]).Add(new JObject { ["id"] = "Metadata/Items/Gems/SkillGemSummonSpectre", ["level"] = 8, ["quality"] = 0, ["supports"] = new JArray() });
    using (var unseen = new PobCalculator(Path.Join(root, "pob"), m => Console.WriteLine("       " + m)))
    {
        unseen.Character(raised, "unseen", "gems");
        await Until(() => unseen.Model != null);
        var without = unseen.Model?.Damage;
        Test("spectres that were not seen are reported", unseen.Model?.UnknownSummons == "spectre");
        raised = (JObject)raised.DeepClone();
        raised["monsters"] = new JObject { ["spectre"] = new JArray("Metadata/Monsters/VaalMonsters/Living/VaalGuardMortarLiving@27") };
        unseen.Character(raised, "seen", "gems2");
        await Until(() => unseen.UpToDate);
        Test("spectres count once their monster is known", unseen.Model is { UnknownSummons: null } m && m.Damage > without * 1.1, $"{without:0} damage, then {unseen.Model?.Damage:0}");
    }

    // Release 0.28 of Path of Building lost the attack speed of Raging Spirits, core/engine/minion_damage.lua brings it back. 0.28.0 stopped at skills like Spiralling Conspiracy
    var only = (JObject)sample.DeepClone();
    ((JArray)only["gems"]).RemoveAt(0); // leaves Raging Spirits and the Flame Wall they come from
    using (var single = new PobCalculator(Path.Join(root, "pob"), m => Console.WriteLine("       " + m)))
    {
        single.Character(only, "spirits", "gems");
        await Until(() => single.Model != null || single.State == PobCalculator.CoreState.Error);
        Test("Raging Spirits attack at their full speed", single.Model?.Damage is > 400 and < 600, $"{single.Model?.Damage:0} damage, a quarter less without their speed");
        only = (JObject)only.DeepClone();
        only["gems"] = new JArray(new JObject { ["id"] = "Metadata/Items/Gems/SkillGemSpiralingConspiracy", ["level"] = 8, ["quality"] = 0, ["supports"] = new JArray() });
        single.Character(only, "brought along", "gems2");
        await Until(() => single.UpToDate || single.State == PobCalculator.CoreState.Error);
        Test("a skill that brings others along does not stop the calculation", single.State != PobCalculator.CoreState.Error && single.Model is { Skill: "Spiralling Conspiracy", Damage: > 0 }, $"{single.Model?.Skill}, {single.Model?.Damage:0} {single.Error}");
    }

    var uniqueClock = Stopwatch.StartNew();
    var uniques = new PobUniques();
    Test("every unique is measured", await Until(() => { uniques.Update((slot, fresh, old) => core.Fetch(slot, fresh, old, later: true), core.Uniques(), worn, "sample", "a"); return uniques.Pending == 0; }, 300), $"{uniqueClock.Elapsed.TotalSeconds:0} s");
    check.SuggestUniques(uniques.For, new HashSet<string>());
    Console.WriteLine("       " + string.Join(" | ", check.Uniques.Select(u => $"{u.Item.Name} ({u.SlotId}{(u.OtherHand ? ", sceptre in the other hand" : "")}): {PobText.Short(u.Gain)}")));
    Test("nothing is left to show on the bar", uniques.Progress.Total == 0);
    var otherHelmet = new Dictionary<string, ItemData>(worn) { ["Helm1"] = Item("Helmet", "Guarded Helm", "+1 to maximum Life") };
    Test("another helmet only measures the helmet again", !uniques.Update((_, _, _) => null, core.Uniques(), otherHelmet, "sample", "a") && uniques.Pending == 1 && uniques.For("Helm1").Count == 0 && uniques.For("Belt1").Count > 0);
    var answers = 0;
    uniques.Update((_, _, _) => ++answers <= 5 ? new PobGain(1, 0, 0) : null, core.Uniques(), otherHelmet, "sample", "a");
    var (before, asked) = (uniques.Progress, 0);
    uniques.Update((_, _, _) => { asked++; return null; }, [.. core.Uniques()], new Dictionary<string, ItemData>(otherHelmet), "sample", "a");
    Test("what is measured stays when the character is rebuilt meanwhile", uniques.Progress == before && before.Done < before.Total && asked == before.Total - before.Done, $"{before.Done} of {before.Total}, {asked} asked again");

    var clock = Stopwatch.StartNew();
    var mods = new PobWeights();
    Test("every mod is measured on the character", await Until(() => mods.Update((slot, fresh, old) => core.Fetch(slot, fresh, old, later: true), worn, 27, "sample", "a"), 240));
    var entries = mods.Weights.Sections[0].Mods;
    Console.WriteLine($"       {entries.Count} mods in {clock.Elapsed.TotalSeconds:0} s, best: " + string.Join(", ", entries.OrderByDescending(m => m.Full.Points).Take(4).Select(m => $"{m.Text} {m.Full.Points:0.0}")));
    double Worth(string mod, string itemClass) => GearLogic.Rate(noWishes, Item(itemClass, "", mod), 27, _ => null, 0, mods.Weights, profile)?.Points ?? 0;
    Test("minion levels are worth a lot, attack damage nothing", Worth("+1 to Level of all Minion Skills", "Amulet") > 5 && Worth("Adds 3 to 7 Physical Damage to Attacks", "Ring") < 0.5);
    SlotWish[] poorGuide = [.. GearCheck.SlotNames.Select(s => GearLogic.Read(new SlotEntry { InventoryId = s, Note = "1. Adds # to # Physical Damage to Attacks\n2. #% increased Rarity of Items found\n3. #% increased Attack Speed" }))];
    var (plain, misled) = (GearCheck.Evaluate(noWishes, worn, _ => null, mods.Weights, profile, options), GearCheck.Evaluate([.. poorGuide], worn, _ => null, mods.Weights, profile, options));
    await Until(() => plain.Measure((slot, fresh, old) => core.Fetch(slot, fresh, old), new HashSet<string>()) & misled.Measure((slot, fresh, old) => core.Fetch(slot, fresh, old), new HashSet<string>()));
    double Best(GearCheck c) => c.Quick.Concat(c.Big).Sum(s => s.PointsFull);
    Test("a poor guide costs nothing", Best(misled) > Best(plain) * 0.95, $"{Best(misled):0} against {Best(plain):0} without a guide");
    Test("another character starts from scratch", !mods.Update((_, _, _) => null, worn, 27, "other", "a") && !mods.Weights.Measured);
});

Console.WriteLine(failed == 0 ? "\nALL TESTS PASSED" : $"\n{failed} FAILED");
return failed;

static string FindRoot()
{
    for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
        if (File.Exists(Path.Join(folder.FullName, "EquipmentCheck.csproj"))) return folder.FullName;
    throw new DirectoryNotFoundException("Run this inside the repository");
}
