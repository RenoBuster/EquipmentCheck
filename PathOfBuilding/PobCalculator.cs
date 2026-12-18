using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using PluginShared;

namespace EquipmentCheck;

/// <summary>Change in percent when an item replaces the worn one. Calculated by Path of Building.</summary>
/// <param name="Unwearable">Afterwards the attributes are no longer enough for everything the character wears and uses</param>
/// <param name="Unread">Mods Path of Building does not know. The item may be better than the number says</param>
/// <param name="OldUnread">The same for the worn item</param>
public record PobGain(double Damage, double Survival, double Minions, bool Unwearable = false, int Unread = 0, string Error = null, int OldUnread = 0)
{
    /// <summary>With effects of uniques that depend on the fight (an enemy hits you every 2 seconds and so on). Null: there are none.</summary>
    public PobGain Estimated { get; init; }
    /// <summary>Lines of a unique that no number contains: luck, situations, rules.</summary>
    public IReadOnlyList<string> Open { get; init; } = [];
    public IReadOnlyList<string> OldOpen { get; init; } = [];
    /// <summary>Spirit and attributes that would be missing for what the character uses now.</summary>
    public int MissingSpirit { get; init; }
    public int MissingAttribute { get; init; }
    /// <summary>One of the open lines is a drawback, so the item looks better than it is.</summary>
    public bool Drawback { get; init; }

    /// <summary>For advice: with or without the estimates, whichever speaks less for the new item.</summary>
    public PobGain Careful => Estimated is { } e && e.Points < Points ? this with { Damage = e.Damage, Survival = e.Survival, Minions = e.Minions } : this;

    /// <summary>
    /// The same formula as everywhere in the plugin: damage in full, survival half, survival of minions a quarter. Minions that live
    /// twice as long are nice but no reason to give up damage, so more than 60 % does not count.
    /// </summary>
    public double Points => Damage + 0.5 * Survival + 0.25 * Math.Min(Minions, 60);
}

/// <summary>The character as Path of Building rebuilt it.</summary>
/// <param name="Comparison">Value in the game and value in the rebuilt character before the difference was evened out</param>
public record PobModel(string ItemClass, string Skill, List<string> Skills, string Stat, double Damage, double Survival, List<(string Name, double Game, double Pob)> Comparison, List<string> Notes, string Xml)
{
    /// <summary>"spectre" or "beast": there is a gem for it, but which monster it summons has not been seen. Its damage is missing then.</summary>
    public string UnknownSummons { get; init; }

    /// <summary>How well the rebuilt character matches, measured by life and energy shield. Attributes do not count: which ones the player chose in the tree is not readable.</summary>
    public double MatchQuality => Comparison.Where(a => a.Name is "life" or "es" && Math.Max(a.Game, a.Pob) > 100).Select(a => Math.Min(a.Game, a.Pob) / Math.Max(a.Game, a.Pob)).DefaultIfEmpty(1).Average();
}

/// <summary>A unique the character could wear, with average rolls.</summary>
/// <param name="SlotIds">Slots of the game, or <see cref="PobText.OtherHand"/></param>
/// <param name="Boss">The only boss or place it drops from, null if it drops anywhere. Those are often expensive.</param>
/// <param name="Type">Path of Building's type, such as "Bow" or "Two Hand Mace"</param>
/// <param name="TwoHanded">A weapon that takes both hands</param>
public record UniqueItem(string Name, string Base, int Level, string Text, List<string> SlotIds, string Boss = null, string Type = null, bool TwoHanded = false);

/// <summary>
/// Keeps the rebuilt character up to date and measures items against it. Everything runs in the background: asking costs nothing,
/// and as long as an answer is missing you get null.
/// </summary>
public sealed class PobCalculator : IDisposable
{
    public enum CoreState { Off, Missing, Starting, Calculating, Ready, Error }

    private record Job(string SlotId, string Text, string Old);

    private static readonly TimeSpan IdleTime = TimeSpan.FromMinutes(10);
    private readonly PobCore _core;
    private readonly Action<string> _message;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly SemaphoreSlim _wake = new(0);
    private readonly object _lock = new();
    private readonly Dictionary<Job, PobGain> _results = [];
    private readonly LinkedList<Job> _urgent = new();
    private readonly JobQueue _waiting = new(), _later = new();
    private readonly HashSet<Job> _inProgress = [];
    private string _lastFingerprint;
    private (JObject Data, string Fingerprint, string Gems) _wanted, _loaded;
    private (string Gems, JToken Choice) _mainSkill;
    private readonly Queue<DateTime> _crashes = new();
    private Task _work;
    private volatile PobModel _model;
    private volatile List<UniqueItem> _uniques;
    private volatile bool _uniquesWanted;

    /// <param name="workFolder">Where the core may put the copy it runs from</param>
    public PobCalculator(string folder, Action<string> message, string workFolder = null)
    {
        _core = new PobCore(folder, workFolder);
        _message = message;
        State = _core.Available ? CoreState.Off : CoreState.Missing;
    }

    public CoreState State { get; private set; }
    public string Error { get; private set; } = "";
    /// <summary>Null until the first rebuild is done.</summary>
    public PobModel Model => _model;
    public bool Ready => _model != null && State != CoreState.Error;
    /// <summary>The answers belong to the current character and not to the one before the last change.</summary>
    public bool UpToDate { get { lock (_lock) return Ready && _wanted.Fingerprint != null && _wanted.Fingerprint == _lastFingerprint; } }
    /// <summary>Changes with every rebuild. Whoever shows results knows from it when they are outdated.</summary>
    public int Version { get; private set; }

    /// <summary>All uniques this character could wear. Null until the list is there; asking for it once is enough.</summary>
    public IReadOnlyList<UniqueItem> Uniques()
    {
        if (_uniques is { } known) return known;
        if (!_uniquesWanted)
        {
            _uniquesWanted = true;
            _wake.Release();
        }

        return null;
    }

    /// <summary>The current character. Same fingerprint means: nothing important has changed.</summary>
    /// <param name="gems">Fingerprint of the gems only: as long as it stays the same, the strongest skill need not be searched again</param>
    public void Character(JObject data, string fingerprint, string gems)
    {
        if (State == CoreState.Missing) return;
        lock (_lock)
        {
            if (_wanted.Fingerprint == fingerprint) return;
            _wanted = (data, fingerprint, gems);
            _urgent.Clear();
            _waiting.Clear();
            _later.Clear();
        }

        _work ??= Task.Run(Work);
        _wake.Release();
    }

    /// <summary>What changes when this item replaces the old one? Null: still calculating.</summary>
    /// <param name="slotId">Slot in the game, e.g. "Ring2"</param>
    /// <param name="urgent">Calculate before everything else, e.g. the item under the mouse</param>
    /// <param name="later">Calculate only when nothing else is waiting</param>
    public PobGain Fetch(string slotId, string text, string old, bool urgent = false, bool later = false)
    {
        if (string.IsNullOrEmpty(text)) return null;
        if (!PobText.SlotNames.TryGetValue(slotId, out var pob)) pob = slotId == PobText.OtherHand ? PobText.OtherHandPob : null;
        if (pob == null) return null;
        var job = new Job(pob, text, old);
        lock (_lock)
        {
            if (_results.TryGetValue(job, out var finished)) return finished;
            if (_wanted.Data == null || _inProgress.Contains(job)) return null;
            if (urgent)
            {
                if (_urgent.First?.Value == job) return null;
                _urgent.Remove(job);
                _urgent.AddFirst(job);
                // However many items the mouse passed over: only the last ones still matter
                while (_urgent.Count > 12) _urgent.RemoveLast();
            }
            else if (!(later ? _later : _waiting).Add(job)) return null;
        }

        _wake.Release();
        return null;
    }

    private async Task Work()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            try
            {
                if (!await _wake.WaitAsync(IdleTime, _shutdown.Token).ConfigureAwait(false))
                {
                    // Nothing to do for a long time: free the memory. It restarts with the next job
                    if (_core.Running)
                    {
                        _core.Stop();
                        _loaded = default;
                    }

                    continue;
                }

                while (await DoNextJob().ConfigureAwait(false)) { }
            }
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                if (_shutdown.IsCancellationRequested) return;
                await Crashed(ex).ConfigureAwait(false);
            }
        }
    }

    private async Task<bool> DoNextJob()
    {
        (JObject Data, string Fingerprint, string Gems) wish;
        List<Job> now = [];
        lock (_lock)
        {
            wish = _wanted;
            if (wish.Data == null) return false;
            if (wish.Fingerprint == _loaded.Fingerprint && _core.Running)
            {
                if (_urgent.First is { } first)
                {
                    now.Add(first.Value);
                    _urgent.RemoveFirst();
                }
                // Small bites, so an item under the mouse does not wait long
                else now = _waiting.TryTake(3) is { Count: > 0 } next ? next : _later.TryTake(3);

                if (now.Count == 0 && !(_uniquesWanted && _uniques == null))
                {
                    State = CoreState.Ready;
                    return false;
                }

                _inProgress.UnionWith(now);
            }
            else if (_model != null && _loaded.Fingerprint == null && wish.Fingerprint == _lastFingerprint && _urgent.Count == 0 && _waiting.Empty && _later.Empty && !(_uniquesWanted && _uniques == null)) return false; // asleep, nobody asks
        }

        if (now.Count == 0)
        {
            if (wish.Fingerprint == _loaded.Fingerprint && _core.Running) await ListUniques().ConfigureAwait(false);
            else await Load(wish).ConfigureAwait(false);
            return true;
        }

        State = CoreState.Calculating;
        var list = new JArray(now.Select((a, i) => new JObject { ["key"] = i, ["slot"] = a.SlotId, ["text"] = a.Text, ["old"] = a.Old }));
        JToken answer;
        try
        {
            answer = await _core.Call("plugin.check", new JObject { ["list"] = list }, TimeSpan.FromSeconds(60), _shutdown.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            lock (_lock) _inProgress.Clear();
            throw;
        }

        lock (_lock)
        {
            _inProgress.Clear();
            if (_wanted.Fingerprint != wish.Fingerprint) return true; // outdated in the meantime
            foreach (var r in answer["rows"] ?? new JArray())
                _results[now[(int)r["key"]]] = Gain(r);
            // Without an answer do not ask again endlessly
            foreach (var a in now) _results.TryAdd(a, new PobGain(0, 0, 0, Error: "no answer"));
            if (_results.Count > 3000) _results.Clear();
        }

        return true;
    }

    private static PobGain Gain(JToken r)
    {
        if ((string)r["error"] is { } error) return new PobGain(0, 0, 0, Error: error);
        List<string> Lines(string name) => (r[name] as JArray ?? []).Select(z => (string)z).ToList();
        return new PobGain(Number(r["damage"]), Number(r["pool"]), Number(r["minions"]), (bool?)r["unusable"] ?? false, (int?)r["unread"] ?? 0, null, (int?)r["oldUnread"] ?? 0)
        {
            Estimated = r["guess"] is JObject g ? new PobGain(Number(g["damage"]), Number(g["pool"]), Number(g["minions"])) : null,
            Open = Lines("open"), OldOpen = Lines("oldOpen"), MissingSpirit = (int)Number(r["spirit"]), MissingAttribute = (int)Number(r["short"]), Drawback = (bool?)r["drawback"] ?? false
        };
    }

    private async Task ListUniques()
    {
        JToken answer;
        try { answer = await _core.Call("plugin.uniques", new JObject(), TimeSpan.FromSeconds(60), _shutdown.Token).ConfigureAwait(false); }
        catch (InvalidOperationException ex)
        {
            // An older core in the config folder does not know the question. Everything else still works
            _message($"Path of Building cannot list unique items: {ex.Message}");
            _uniques = [];
            return;
        }

        var slotIds = PobText.SlotNames.ToDictionary(x => x.Value, x => x.Key);
        slotIds[PobText.OtherHandPob] = PobText.OtherHand;
        _uniques = (answer["list"] ?? new JArray()).Select(u => new UniqueItem((string)u["name"], (string)u["base"], (int)Number(u["level"]), (string)u["text"],
            (u["slots"] ?? new JArray()).Select(s => slotIds.GetValueOrDefault((string)s)).Where(s => s != null).ToList(), (string)u["boss"], (string)u["type"], (bool?)u["twoHand"] ?? false)).ToList();
    }

    private async Task Load((JObject Data, string Fingerprint, string Gems) wish)
    {
        State = _core.Running ? CoreState.Calculating : CoreState.Starting;
        await _core.Start(_shutdown.Token).ConfigureAwait(false);
        State = CoreState.Calculating;
        var data = (JObject)wish.Data.DeepClone();
        if (_mainSkill.Gems == wish.Gems && _mainSkill.Choice != null) data["choice"] = _mainSkill.Choice;
        var clock = Stopwatch.StartNew();
        var r = await _core.Call("plugin.load", data, TimeSpan.FromSeconds(120), _shutdown.Token).ConfigureAwait(false);
        var skills = r["skills"]?.Select(s => (string)s["name"]).Distinct().ToList() ?? _model?.Skills ?? [];
        var model = new PobModel($"{(string)r["ascendancy"] switch { null or "None" => (string)r["class"], var a => a }}", (string)r["skill"], skills, (string)r["stat"], Number(r["damage"]), Number(r["pool"]),
            (r["compare"] ?? new JArray()).Select(c => ((string)c["name"], Number(c["game"]), Number(c["pob"]))).ToList(), (r["notes"] ?? new JArray()).Select(n => (string)n).ToList(), (string)r["xml"]) { UnknownSummons = (string)r["unknownSummons"] };
        if (r["choice"] is JObject choice) _mainSkill = (wish.Gems, choice);
        var fresh = _lastFingerprint != wish.Fingerprint;
        lock (_lock)
        {
            if (fresh)
            {
                _results.Clear();
                _uniques = null; // level and weapons decide what can be worn
            }

            _loaded = wish;
            _lastFingerprint = wish.Fingerprint;
        }

        _model = model;
        Error = "";
        if (fresh)
        {
            Version++;
            _message($"Path of Building: {model.ItemClass}, {model.Skill ?? "no damaging skill found"}, {model.Damage:0} damage, match {model.MatchQuality * 100:0}%, {clock.Elapsed.TotalSeconds:0.0} s{(model.Notes.Count > 0 ? ", " + string.Join(", ", model.Notes) : "")}");
        }
    }

    private async Task Crashed(Exception ex)
    {
        _core.Stop();
        _loaded = default;
        Error = ex.Message;
        _message($"Path of Building failed: {ex.Message} [{_core.LastMessages}]");
        _crashes.Enqueue(DateTime.UtcNow);
        while (_crashes.Count > 0 && DateTime.UtcNow - _crashes.Peek() > TimeSpan.FromMinutes(5)) _crashes.Dequeue();
        State = CoreState.Error;
        if (_crashes.Count >= 3)
        {
            // Three times in a short time: only try again when something about the character changes
            lock (_lock)
            {
                _wanted = (null, _wanted.Fingerprint, null);
                _urgent.Clear();
                _waiting.Clear();
                _later.Clear();
            }

            _model = null;
            return;
        }

        await Task.Delay(2000, _shutdown.Token).ConfigureAwait(false);
        _wake.Release();
    }

    private static double Number(JToken t) => t is { Type: JTokenType.Float or JTokenType.Integer } && (double)t is var x && double.IsFinite(x) ? x : 0;

    public void Dispose()
    {
        _shutdown.Cancel();
        _core.Dispose();
    }

    /// <summary>Queue without duplicates.</summary>
    private sealed class JobQueue
    {
        private readonly Queue<Job> _queue = new();
        private readonly HashSet<Job> _contained = [];
        public bool Empty => _queue.Count == 0;
        public bool Add(Job a) { if (!_contained.Add(a)) return false; _queue.Enqueue(a); return true; }
        public void Clear() { _queue.Clear(); _contained.Clear(); }

        public List<Job> TryTake(int count)
        {
            var list = new List<Job>();
            while (list.Count < count && _queue.TryDequeue(out var a)) { _contained.Remove(a); list.Add(a); }
            return list;
        }
    }
}
