using System.Collections.Generic;
using System.Windows.Forms;
using ExileCore2.Shared.Attributes;
using ExileCore2.Shared.Interfaces;
using ExileCore2.Shared.Nodes;
using Newtonsoft.Json;
using PluginShared;

namespace EquipmentCheck;

public class EquipmentCheckSettings : ISettings, IBuildChoice
{
    public const string OwnGems = "My own gems (no build file)";

    public ToggleNode Enable { get; set; } = new(false);

    [Menu("Language", "Auto follows the language of the game client. English is used for every client that is not German.")]
    public ListNode Language { get; set; } = new() { Values = [Texts.Auto, Texts.English, Texts.GermanName], Value = Texts.Auto };

    [Menu("Build folder", "BuildPlanner folder of the Windows user who runs the game. Empty = search automatically. Existing files are never changed.")]
    public TextNode BuildFolder { get; set; } = new("");

    [Menu("Build", "Optional. A .build file tells which mods you want on which slot. Without one your socketed gems decide. Remembered per character.")]
    public ListNode Build { get; set; } = new() { Values = [OwnGems], Value = OwnGems };

    [Menu("Gear")]
    public GearSettings Gear { get; set; } = new();
    [Menu("Gear check")]
    public CheckSettings Check { get; set; } = new();
    [Menu("Path of Building")]
    public PobSettings Pob { get; set; } = new();
    [Menu("Trade search")]
    public TradeSettings Trade { get; set; } = new();

    [Menu("Notes")]
    public NoteSettings Notes { get; set; } = new();

    [Menu("Look")]
    public LookSettings Look { get; set; } = new();

    [JsonIgnore]
    [Menu("Write diagnostics to log", "Logs what the plugin could read from the game. Helps with troubleshooting.")]
    public ButtonNode WriteDiagnostics { get; set; } = new();

    [IgnoreMenu]
    public Dictionary<string, string> BuildPerCharacter { get; set; } = [];

    /// <summary>Has a sale price ever been read? Then player stalls can be told apart from vendors reliably.</summary>
    [IgnoreMenu]
    public bool PricesReadable { get; set; }
}

[Submenu]
public class GearSettings
{
    [Menu("Highlight matching gear in the inventory", "Rating 1 to 6: green, yellow, blue, red, purple, rainbow. A good mod counts 1, a low roll less, a key mod like +1 to Level of all Minion Skills counts 4.")]
    public ToggleNode Inventory { get; set; } = new(true);

    [Menu("Also in the open stash tab", "Your own stash and the guild stash")]
    public ToggleNode Stash { get; set; } = new(false);

    [Menu("Highlight matching quest rewards")]
    public ToggleNode Reward { get; set; } = new(true);

    [Menu("Highlight matching items at vendors")]
    public ToggleNode Vendor { get; set; } = new(true);

    [Menu("Player stalls: only mark the item you came for", "When you travel to a seller from the trade site, nothing else in the stall is highlighted. Hovering still shows the hint for every item.")]
    public ToggleNode PlayerStalls { get; set; } = new(true);

    [Menu("Mark other vendor tabs that contain matching items")]
    public ToggleNode VendorTabs { get; set; } = new(true);

    [Menu("Rate the gear in a Corpse window", "Also in windows where you take items from a pile, such as War Provisions. Marks what is an upgrade for you and what other players might buy. The $ signs are an estimate, the Price button shows real listings.")]
    public ToggleNode Corpse { get; set; } = new(true);

    [Menu("Show the rating as a number")]
    public ToggleNode Number { get; set; } = new(true);

    [Menu("Arrow when it looks better than your worn item", "Compares matching mods only, not base stats like armour or weapon damage.")]
    public ToggleNode Compare { get; set; } = new(true);

    [Menu("Hint when hovering gear", "On the ground only for identified items that fit your build")]
    public ToggleNode Hover { get; set; } = new(true);

    [Menu("Ignore rolls below % of the build's goal", "Example: the build wants +35 life. At 30 a +7 life roll does not count.")]
    public RangeNode<int> MinPercent { get; set; } = new(30, 0, 100);

    [Menu("Frame thickness")]
    public RangeNode<int> FrameThickness { get; set; } = new(3, 1, 8);
}

[Submenu]
public class CheckSettings
{
    [Menu("Show the gear check", "Compares everything you wear with what your build could use at your level and tells you where to start. While on, it is worked out in the background, so it is ready when you open the inventory.")]
    public ToggleNode IsOpen { get; set; } = new(false);

    [Menu("Suggest unique items", "Measures every unique you could wear on your character, in the background, and names those that beat your item. A bar in the gear check shows how far it is. Needs Path of Building.")]
    public ToggleNode Uniques { get; set; } = new(true);

    [Menu("Uniques never to suggest", "Names separated by commas. Some help nearly everybody but cost a fortune. Remove a name if you can afford it.")]
    public TextNode UniquesToSkip { get; set; } = new("Mageblood, Headhunter");

    [Menu("Suggest boss drops", "Uniques that drop from one boss only, such as Xesht or the Arbiter of Ash. They are often expensive. A crown marks them.")]
    public ToggleNode BossDrops { get; set; } = new(true);

    [Menu("Button above your weapon slot")]
    public ToggleNode Button { get; set; } = new(true);

    [Menu("Hotkey: gear check on/off")]
    public HotkeyNodeV2 Hotkey { get; set; } = new(Keys.None);
}

[Submenu]
public class PobSettings
{
    public const string Automatic = "Automatic (most damage)";

    [Menu("Measure with Path of Building", "Rebuilds your character in the calculation core of Path of Building and measures items against what you wear. Runs as its own process (luahost) with low priority and about 500 MB of memory. Needs an English game client.")]
    public ToggleNode Show { get; set; } = new(true);

    [Menu("Skill to measure", "The list fills as soon as your character has been calculated.")]
    public ListNode Skill { get; set; } = new() { Values = [Automatic], Value = Automatic };

    [Menu("Check items you copy", "Ctrl+C in the game or the copy button on the trade site. Anything that is not an item is ignored.")]
    public ToggleNode CheckCopied { get; set; } = new(true);

    [JsonIgnore]
    [Menu("Save my character for Path of Building", "Writes character.xml to config\\EquipmentCheck\\export")]
    public ButtonNode Save { get; set; } = new();
}

[Submenu]
public class TradeSettings
{
    [Menu("Trade buttons at your equipment slots", "Opens a ready-made search on the official trade site in your browser. Left click: clear upgrade. Right click: wider search. Log in there, the site limits searches for guests.")]
    public ToggleNode Show { get; set; } = new(true);

    [Menu("Hotkey: buttons on/off")]
    public HotkeyNodeV2 Hotkey { get; set; } = new(Keys.None);

    [Menu("Listing type")]
    public ListNode SaleType { get; set; } = new() { Values = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(TradeSearch.SaleTypes, x => x.Display)), Value = TradeSearch.SaleTypes[0].Display };

    [Menu("Must be better than your item by %")]
    public RangeNode<int> MorePercent { get; set; } = new(15, 0, 100);

    [Menu("Close my resistance gaps", "Reads your resistances. Elements that are missing count more, capped ones do not count. Green buttons mark the slots where the gaps are easiest to close.")]
    public ToggleNode Gaps { get; set; } = new(true);

    [Menu("Budget per item in Exalted Orbs", "Left click only shows items up to this price. 0 = a usual amount for your level: 10 at level 65, 20 at 75, 40 at 85. The big upgrades in the gear check use five times as much.")]
    public RangeNode<int> Budget { get; set; } = new(0, 0, 2000);

    [Menu("Price limit of the wider search", "For right click. 0 = any price")]
    public RangeNode<int> MaxPrice { get; set; } = new(0, 0, 1000);

    [Menu("League", "Empty = read from the game")]
    public TextNode League { get; set; } = new("");

    [Menu("Simple search for guests", "Only if you are not logged in on the trade site. Asks for a few good mods instead of rating all of them.")]
    public ToggleNode WithoutLogin { get; set; } = new(false);
}

[Submenu(CollapsedByDefault = true)]
public class NoteSettings
{
    [Menu("Note width")]
    public RangeNode<int> Width { get; set; } = new(380, 200, 800);

    [Menu("Opacity")]
    public RangeNode<float> Opacity { get; set; } = new(0.94f, 0.3f, 1);
}

[Submenu(CollapsedByDefault = true)]
public class LookSettings
{
    [Menu("Use Windows fonts Calibri and Palatino", "Takes effect after a restart. If loading ever fails, the font of the tool is used.")]
    public ToggleNode OwnFont { get; set; } = new(true);

    [Menu("Text size")]
    public RangeNode<int> Size { get; set; } = new(18, 13, 28);
}
