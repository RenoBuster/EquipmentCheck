using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ExileCore2.Shared.Nodes;
using static PluginShared.Texts;

namespace PluginShared;

/// <summary>The settings that decide which build file is loaded. Both plugins offer them.</summary>
public interface IBuildChoice
{
    TextNode BuildFolder { get; }
    ListNode Build { get; }
    Dictionary<string, string> BuildPerCharacter { get; }
}

/// <summary>
/// Finds and loads the game's .build files and remembers the chosen one per character.
/// The folder is only read.
/// </summary>
/// <param name="none">Entry for "no build file". Null: the newest file is chosen automatically</param>
public class BuildLibrary(IBuildChoice settings, Action<string> log, Action<string, Exception> error, string none = null)
{
    private readonly record struct BuildEntry(string Name, string FilePath, DateTime Time);

    private readonly Stopwatch _clock = new();
    private List<BuildEntry> _files = [];
    private BuildEntry _loaded;
    private string _folder = "";
    private string _lastCharacter;

    /// <summary>The loaded build. Null: none chosen or not readable.</summary>
    public BuildFile Build { get; private set; }
    /// <summary>What is wrong, in words for the player. Empty: everything fine.</summary>
    public string Message { get; private set; } = "";
    public IEnumerable<string> Names => _files.Select(f => f.Name);
    public string LoadedName => _loaded.Name;

    /// <summary>Raised after another build was loaded.</summary>
    public event Action Changed;

    /// <summary>Look again at the next opportunity, e.g. after the choice changed.</summary>
    public void Refresh() => _clock.Reset();

    /// <summary>Call every tick. Checks the folder every three seconds.</summary>
    public void Update()
    {
        if (_clock.IsRunning && _clock.ElapsedMilliseconds < 3000) return;
        _clock.Restart();
        CheckFiles();
    }

    /// <summary>Every character keeps its own build.</summary>
    public void UseCharacter(string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        if (name != _lastCharacter && settings.BuildPerCharacter.TryGetValue(name, out var remembered) && (remembered == none || _files.Any(x => x.Name == remembered)))
        {
            settings.Build.Value = remembered;
            CheckFiles();
        }
        else if (!string.IsNullOrEmpty(settings.Build.Value))
        {
            settings.BuildPerCharacter[name] = settings.Build.Value;
        }

        _lastCharacter = name;
    }

    public void Choose(string name, string character)
    {
        settings.Build.Value = name;
        if (!string.IsNullOrEmpty(character)) settings.BuildPerCharacter[character] = name;
        Refresh();
    }

    private void CheckFiles()
    {
        _folder = FindFolder();
        var exists = _folder.Length > 0 && Directory.Exists(_folder);
        _files = !exists ? [] : new DirectoryInfo(_folder).EnumerateFiles("*.build")
            .Select(x => new BuildEntry(Path.GetFileNameWithoutExtension(x.Name), x.FullName, x.LastWriteTimeUtc))
            .OrderByDescending(x => x.Time).ToList();
        settings.Build.SetListValues([.. none == null ? Array.Empty<string>() : [none], .. Names]);
        if (string.IsNullOrEmpty(settings.Build.Value)) settings.Build.Value = none ?? _files.FirstOrDefault().Name ?? "";

        if (none != null && settings.Build.Value == none)
        {
            Message = "";
            if (Build == null) return;
            (Build, _loaded) = (null, default);
            Changed?.Invoke();
            return;
        }

        if (!exists)
        {
            Message = _folder.Length == 0
                ? L("No BuildPlanner folder found. Please enter it in the settings.", "Kein BuildPlanner-Ordner gefunden. Bitte in den Einstellungen eintragen.")
                : L("Folder not found: ", "Ordner nicht gefunden: ") + _folder;
            return;
        }

        if (_files.Count == 0)
        {
            Message = L("No .build files in ", "Keine .build-Dateien in ") + _folder;
            return;
        }

        var file = _files.FirstOrDefault(x => x.Name == settings.Build.Value);
        if (file.FilePath == null)
        {
            Message = L($"Build \"{settings.Build.Value}\" no longer exists. Please choose another one.", $"Build \"{settings.Build.Value}\" gibt es nicht mehr. Bitte einen anderen wählen.");
            return;
        }

        if (file == _loaded && Build != null)
        {
            Message = "";
            return;
        }

        try
        {
            Build = BuildFile.Load(file.FilePath);
            _loaded = file;
            Message = "";
            log($"Build loaded: {file.Name} ({Build.Passives.Count} passives, {Build.Skills.Count} skills)");
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            // The game may be writing right now: keep the old state and try again in 3 seconds
            Message = L("Build could not be read: ", "Build konnte nicht gelesen werden: ") + ex.Message;
            error("Load build", ex);
        }
    }

    private string FindFolder()
    {
        var own = settings.BuildFolder.Value?.Trim().Trim('"');
        if (!string.IsNullOrEmpty(own)) return own;

        // Game and overlay may run under different Windows users: take the folder with the newest build
        var users = Directory.GetParent(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))?.FullName;
        if (users == null) return "";
        return Directory.EnumerateDirectories(users)
            .Select(x => Path.Join(x, "Documents", "My Games", "Path of Exile 2", "BuildPlanner"))
            .Where(Directory.Exists)
            .Select(x => (FilePath: x, Time: NewestBuild(x)))
            .OrderByDescending(x => x.Time).Select(x => x.FilePath).FirstOrDefault() ?? "";
    }

    private static DateTime NewestBuild(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles("*.build").Select(f => f.LastWriteTimeUtc).DefaultIfEmpty().Max();
        }
        catch (UnauthorizedAccessException)
        {
            return DateTime.MinValue;
        }
    }
}
