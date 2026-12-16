using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using static PluginShared.Texts;

namespace PluginShared;

/// <summary>
/// The form that turns a Path of Building link into a build file: paste, look at what is in it, create. Nothing is downloaded
/// and nothing is written before the player presses the button for it.
/// </summary>
public class BuildImport(BuildLibrary library, Action<string> log, Action<string, Exception> error)
{
    private string _input = "", _name = "", _source;
    private string _problem = "", _result = "";
    private Task<PobBuild> _loading;
    private CancellationTokenSource _cancel;
    private PobBuild _build;
    private int _choice;

    /// <summary>The window that contains the form shows it instead of its usual content.</summary>
    public bool IsOpen;

    /// <param name="character">The new build is chosen for this character. Null: nobody is in the game</param>
    public void Draw(float width, string character)
    {
        Finish();
        if (_build != null)
        {
            DrawBuild(width, character);
            return;
        }

        NoteBox.Note(L("Copy a link or code from Path of Building, then press Paste.", "Link oder Code von Path of Building kopieren, dann auf Einfügen klicken."), width, NoteBox.Grey);
        ImGui.SetNextItemWidth(Math.Max(80, width - 170));
        ImGui.InputTextWithHint("##pob", "https://pobb.in/...", ref _input, 400_000);
        ImGui.SameLine();
        var busy = _loading != null;
        if (Style.Button(L("Paste", "Einfügen") + "##pob", !busy, new Vector2(76, 0)) && !busy && ImGui.GetClipboardTextS() is { Length: > 0 } copied)
        {
            _input = copied.Trim();
            Load();
        }

        ImGui.SameLine();
        if (Style.Button((busy ? L("Stop", "Stopp") : L("Load", "Laden")) + "##pobload", false, new Vector2(76, 0)))
        {
            if (busy) _cancel?.Cancel();
            else Load();
        }

        if (busy) NoteBox.Text(L("Loading ...", "Wird geladen ..."), NoteBox.Gold);
        if (_problem.Length > 0) NoteBox.Note(_problem, width, NoteBox.Red);
        if (_result.Length > 0) NoteBox.Note(_result, width, NoteBox.Green);
        NoteBox.Note(L("Links from ", "Links von ") + PobLink.SiteNames, width, NoteBox.Grey);
    }

    private void Load()
    {
        (_problem, _result) = ("", "");
        var text = _input;
        // Only the link goes into the file, a code would be as long as the build itself
        _source = PobLink.DownloadAddress(text) == null ? null : text.Trim();
        if (_source != null && !_source.StartsWith("http", StringComparison.OrdinalIgnoreCase)) _source = "https://" + _source;
        _cancel = new CancellationTokenSource();
        var token = _cancel.Token;
        _loading = Task.Run(async () => PobBuild.Parse(await PobLink.Fetch(text, token).ConfigureAwait(false)), token);
    }

    private void Finish()
    {
        if (_loading is not { IsCompleted: true } task) return;
        _loading = null;
        if (task.IsCompletedSuccessfully)
        {
            _build = task.Result;
            _choice = Math.Max(0, _build.Choices.FindIndex(c => c.IsActive));
            _name = BuildLibrary.FileName(_build.SuggestedName);
            return;
        }

        if (task.IsCanceled || task.Exception?.InnerException is OperationCanceledException) return;
        var reason = task.Exception?.InnerException ?? task.Exception;
        _problem = reason is ImportException ? reason.Message : L("This build could not be read.", "Dieser Build konnte nicht gelesen werden.");
        if (reason is not ImportException) error("Import build", reason);
    }

    private void DrawBuild(float width, string character)
    {
        Style.Heading(_build.AscendancyName, factor: 1.1f);
        NoteBox.Note($"Level {_build.Level}{(_build.MainSkill.Length > 0 ? ", " + _build.MainSkill : "")}", width, NoteBox.Grey);
        if (_build.Choices.Count > 1)
        {
            NoteBox.Text(L("What do you want?", "Was möchtest du?"), NoteBox.White);
            ImGui.PushStyleColor(ImGuiCol.FrameBg, Style.Track);
            ImGui.PushStyleColor(ImGuiCol.CheckMark, Style.Gold);
            for (var i = 0; i < _build.Choices.Count; i++)
                if (ImGui.RadioButton($"{_build.Choices[i].Title}##pobchoice{i}", _choice == i)) _choice = i;
            ImGui.PopStyleColor(2);
        }

        NoteBox.Text(L("Name", "Name"), NoteBox.Grey);
        ImGui.SetNextItemWidth(width);
        ImGui.InputText("##pobname", ref _name, 80);
        if (Style.Button(L("Create build file", "Build-Datei anlegen") + "##pobcreate", true)) Create(character);
        ImGui.SameLine();
        if (Style.Button(L("Discard", "Verwerfen") + "##pobdiscard")) _build = null;
        if (_problem.Length > 0) NoteBox.Note(_problem, width, NoteBox.Red);
    }

    private void Create(string character)
    {
        try
        {
            _problem = "";
            var name = library.Create(_name, n => _build.ToBuildFile(_build.Choices[_choice], n, _source));
            library.Choose(name, character);
            log($"Build created from Path of Building: {name}{(_build.Remarks.Count > 0 ? " (" + string.Join(", ", _build.Remarks) + ")" : "")}");
            _result = L($"\"{name}\" is ready, here and in the game's Build Planner.", $"„{name}“ ist fertig, hier und im Build-Planer des Spiels.") + string.Concat(_build.Remarks.Select(r => "\n" + r + "."));
            (_build, _input, IsOpen) = (null, "", _build.Remarks.Count > 0);
        }
        catch (Exception ex)
        {
            _problem = ex is ImportException ? ex.Message : L("The file could not be written: ", "Die Datei konnte nicht geschrieben werden: ") + ex.Message;
            if (ex is not ImportException) error("Create build", ex);
        }
    }
}
