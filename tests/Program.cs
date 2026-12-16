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

await Group("rating", () =>
{
    Test("markup is removed", GearLogic.Clean("+14% to [Resistances|Fire Resistance]") == "+14% to Fire Resistance");
    Test("resistances are added up", Resistances.On(["+14% to [Resistances|Fire Resistance]", "+10% to all Elemental Resistances", "Minions have +20% to all Elemental Resistances"]) is var r && r["fire"] == 24 && r["cold"] == 10);
    Rating Rate(ItemData i) => GearLogic.Rate(noWishes, i, 27, _ => null, 0, GearWeights.Empty, profile);
    var strong = Rate(Item("Amulet", "Azure Amulet", "+1 to Level of all Minion Skills", "+20 to Spirit"));
    var weak = Rate(Item("Amulet", "Azure Amulet", "+12 to maximum Mana", "10% increased Light Radius"));
    Test("minion levels beat filler mods", strong.Points > (weak?.Points ?? 0) + 3, $"{strong.Points:0.0} against {weak?.Points ?? 0:0.0}");
    var hammer = new ItemData("Two Hand Mace", "Anvil Maul", "", 67, ["103% increased Physical Damage", "Adds 26 to 33 Physical Damage", "20% increased Attack Speed"]) { DamageMin = 86, DamageMax = 117, AttackMs = 909 };
    var withRunes = hammer with { Runes = ["18% increased Physical Damage", "18% increased Physical Damage"] };
    Test("runes raise the DPS the way the trade site shows it", Math.Abs(TradeSearch.Dps(withRunes, 1, true) / TradeSearch.Dps(hammer) - 2.39 / 2.03) < 0.001);
    var states = GearCheck.Evaluate(noWishes, worn, _ => null, GearWeights.Empty, profile, options).States;
    Test("nobody lacks mods that normal items cannot have", states.First(s => s.SlotId == "Belt1").Missing.All(m => !m.Text.Contains("Minion Skills")), string.Join(", ", states.First(s => s.SlotId == "Belt1").Missing.Select(m => m.Text)));
    Test("a missing minion level on the amulet is still named", states.First(s => s.SlotId == "Amulet1").Missing.Any(m => m.Text.Contains("Minion Skills")));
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
    Directory.Delete(tool, true);

    using (var missing = new PobCalculator(Path.Join(root, "does-not-exist"), _ => { }))
    {
        missing.Character(new JObject(), "a", "a");
        Test("missing core is reported, not thrown", missing.State == PobCalculator.CoreState.Missing && missing.Fetch("Helm1", "x", null) == null);
    }

    using var core = new PobCalculator(Path.Join(root, "pob"), m => Console.WriteLine("       " + m));
    core.Character(sample, "sample", "gems");
    Test("character is rebuilt", await Until(() => core.Model != null), core.Error);
    if (core.Model == null) return;
    Test("class, skill and notes", core.Model.ItemClass == "Witch" && core.Model.Skill != null && core.Model.Notes.Count == 0, $"{core.Model.Skill}, {string.Join("; ", core.Model.Notes)}");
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
});

Console.WriteLine(failed == 0 ? "\nALL TESTS PASSED" : $"\n{failed} FAILED");
return failed;

static string FindRoot()
{
    for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
        if (File.Exists(Path.Join(folder.FullName, "EquipmentCheck.csproj"))) return folder.FullName;
    throw new DirectoryNotFoundException("Run this inside the repository");
}
