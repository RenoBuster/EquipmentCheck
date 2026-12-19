using System;
using System.Diagnostics;
using System.Linq;
using ExileCore2;
using PluginShared;
using static PluginShared.Texts;

namespace EquipmentCheck;

/// <summary>
/// Compares worn gear with what the character could wear: in the inventory, at vendors, in player stalls and on the trade site.
/// The numbers come from the calculation core of Path of Building, which runs as its own process.
/// Display only: reads game values, opens links in the browser, never clicks or presses anything.
/// </summary>
public partial class EquipmentCheckCore : BaseSettingsPlugin<EquipmentCheckSettings>
{
    private readonly Stopwatch _readClock = new();
    private long _readDuration;
    private SafeRunner _safe;
    private FontLoader _font;
    private BuildLibrary _builds;
    private BuildImport _import;
    private GearReader _reader;
    private EquippedCharacter _character;
    private BuildFile _ownBuild;
    private string _ownGems;

    /// <summary>The chosen build file, otherwise the gems the character has socketed. Null until one of them is there.</summary>
    private BuildFile _build => _builds.Build ?? _ownBuild;
    private int Level => _character?.Level ?? 1;
    private bool _onButton, _wasOnButton; // the mouse is on one of our buttons, in this frame and in the last one

    public override bool Initialise()
    {
        Name = "Equipment Check";
        NoteBox.Prefix = "equipmentcheck";
        _safe = new SafeRunner(m => LogError(m));
        _font = new FontLoader(ConfigDirectory);
        _reader = new GearReader(GameController, _safe.Report, m => LogMessage(m));
        _builds = new BuildLibrary(Settings, m => LogMessage(m), _safe.Report, EquipmentCheckSettings.OwnGems);
        _builds.Changed += () => _readClock.Reset();
        _import = new BuildImport(_builds, m => LogMessage(m), _safe.Report);
        foreach (var key in new[] { Settings.Check.Hotkey, Settings.Trade.Hotkey })
        {
            Input.RegisterKey(key.Value);
            key.OnValueChanged += () => Input.RegisterKey(key.Value);
        }

        Settings.BuildFolder.OnValueChanged += () => _builds.Refresh();
        Settings.Pob.Save.OnPressed += () => Safely("Save character", SavePob);
        Settings.WriteDiagnostics.OnPressed += () => LogMessage(_reader.Diagnose(_build, _character) + DiagnosticsDisplay() + "\n" + DiagnosticsWindows() + "\n" + DiagnosticsPob());
        return true;
    }

    public override void Tick()
    {
        if (Settings.Check.Hotkey.PressedOnce()) Settings.Check.IsOpen.Value = !Settings.Check.IsOpen.Value;
        if (Settings.Trade.Hotkey.PressedOnce()) Settings.Trade.Show.Value = !Settings.Trade.Show.Value;
        Safely("Build files", _builds.Update);
        if (!GameController.InGame)
        {
            _character = null;
            return;
        }

        Safely("Collect measurements", CollectMeasurements);
        Safely("Gear check in the background", PrepareCheck);

        // If reading takes longer, it happens less often
        if (_readClock.IsRunning && _readClock.ElapsedMilliseconds < Math.Clamp(_readDuration * 40, 1000, 10000)) return;
        _readClock.Restart();
        Safely("Language", () =>
        {
            _reader.DetectLanguage();
            Texts.German = Texts.ChooseGerman(Settings.Language.Value, _reader.ClientLanguage);
        });
        Safely("Read character", UpdateCharacter);
        Safely("Path of Building", UpdatePob);
        _readDuration = _readClock.ElapsedMilliseconds;
    }

    public override void Render()
    {
        Style.Size = Settings.Look.Size;
        Safely("Font", () => _font.Frame(Settings.Look.OwnFont));
        if (!GameController.InGame) return;
        Safely("Game tooltip", () => Style.GameTooltip = Hud.KeepFree(GameController, Hud.IsOpen(GameController.IngameState.IngameUi.InventoryPanel) && _reader.ItemUnderMouse() != null, m => LogMessage(m)));
        (_wasOnButton, _onButton) = (_onButton, false);
        if (_build != null && _character != null)
        {
            var ui = GameController.IngameState.IngameUi;
            if (Settings.Gear.Inventory) Safely("Gear", () => DrawGear(ui));
            if (Settings.Gear.Vendor) Safely("Vendor", () => DrawVendor(ui));
            if (Settings.Gear.Reward) Safely("Rewards", () => DrawRewards(ui));
            if (Settings.Gear.Corpse) Safely("Corpse", () => DrawCorpse(ui));
            Safely("Gear check", () => DrawCheck(ui));
            if (Settings.Trade.Show) Safely("Trade", () => DrawTrade(ui));
            if (Settings.Gear.Hover) Safely("Hover hint", () =>
            {
                if (Hud.IsOpen(ui.TreePanel)) return;
                if (_reader.ItemUnderMouse() is { } item) DrawGearHint(item);
                else DrawCorpseHint();
            });
        }

        Safely("Copied items", () =>
        {
            CheckCopies();
            if (_copied.Count > 0 && PobEnabled && !DrawCopies(_copied, _calculator.Ready)) _copied.Clear();
        });
    }

    public override void DrawSettings()
    {
        if (ImGui.CollapsingHeader(L("Import a Path of Building link", "Path-of-Building-Link importieren") + "###pobimport"))
            Safely("Import build", () => _import.Draw(Math.Min(560, ImGui.GetContentRegionAvail().X - 8), _character?.Name));
        base.DrawSettings();
    }

    private void UpdateCharacter()
    {
        _character = _reader.Read();
        if (_character == null) return;
        _builds.UseCharacter(_character.Name);
        if (_builds.Build is { } chosen) _reader.NameBuild(chosen);

        // Without a build file, or if it does not fit, the socketed gems decide what the character relies on. Keep the object while nothing changes: ratings are cached per build
        if (_character.Gems == null) return;
        var gems = string.Join(",", _character.Gems.Where(g => !g.InInventory).Select(g => g.Parent + ">" + g.Key).Order());
        if (gems == _ownGems && _ownBuild != null) return;
        (_ownGems, _ownBuild) = (gems, BuildFile.FromGems(L("Your gems", "Deine Gems"), _character.Gems));
        _reader.NameBuild(_ownBuild);
        _gearState = default;
    }

    private void Safely(string area, Action action) => _safe.Run(area, action);
    private void DrawNoteBox(string id, Action content) => Hud.DrawNoteBox(GameController, id, Settings.Notes.Opacity, content, _onButton || _wasOnButton);

    private string DiagnosticsDisplay() =>
        $"Language: {(Texts.German ? "German" : "English")} (client: {_reader.ClientLanguage ?? "unknown"}), character read in {_readDuration} ms\n" +
        $"Vendor: {(_shopRead < 0 ? "not opened yet" : $"{_shopRead} items, {_shopTabsRead} tabs")}\n" +
        $"Reward window: {(_rewardsRead < 0 ? "not opened yet" : _rewardsRead + " items")}\n" +
        $"Corpse window: {(_corpseRead < 0 ? "not opened yet" : _corpseRead + " items")}\n" +
        $"Resistances: {_character?.Resistance?.Display ?? "unreadable"}\n" +
        $"Defences: {(_character?.Defences is { } d ? $"{d.Life:0} life, {d.Shield:0} energy shield, {d.Armour:0} armour, {d.Evasion:0} evasion, free Spirit {_character.FreeSpirit?.ToString() ?? "?"}" : "unreadable")}\n" +
        $"Gear check: {(_check == null ? "not opened yet" : $"{_check.Total * 100:0}%, {_checkDuration:0} ms")}, font: {(Style.OwnFont ? "Calibri" : "font of the tool")}\n" +
        $"Mod weights: {(_weights.Measured ? $"measured ({_weights.Build}, {_weights.State})" + (_weights.Live ? $", {_weights.Sections[0].Mods.Count} mods" : "") : $"derived from the skills ({_profile.Describe()})")}\n" +
        $"Build: {_builds.LoadedName ?? "own gems"} {_builds.Message}";
}
