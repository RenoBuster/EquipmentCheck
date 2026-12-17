using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PluginShared;

namespace EquipmentCheck;

/// <summary>
/// Starts the calculation core of Path of Building as its own process and talks to it: one JSON line there, one back.
/// It runs next to the game with low priority and has nothing to do with the game itself. If it crashes, the tool only notices the missing answer.
/// </summary>
/// <param name="folder">The core, see <see cref="Find"/></param>
/// <param name="workFolder">Where to put the copy it runs from, see <see cref="RunCopy"/>. Null: run it in place</param>
public sealed class PobCore(string folder, string workFolder = null) : IDisposable
{
    private readonly Dictionary<int, TaskCompletionSource<JToken>> _pending = [];
    private readonly Queue<string> _lastMessages = new();
    private Process _process;
    private TaskCompletionSource<bool> _ready;
    private int _number;

    public bool Available => IsCore(folder);
    public bool Running => _process is { HasExited: false };
    public string LastMessages { get { lock (_lastMessages) return string.Join(" | ", _lastMessages); } }
    private static bool IsCore(string folder) => File.Exists(Path.Join(folder, "host", "luahost.exe")) && File.Exists(Path.Join(folder, "src", "HeadlessWrapper.lua"));

    /// <summary>
    /// Where the core is. ExileCore2 compiles to Plugins/Temp/(name) and reports that folder, the core stays with the source in Plugins/Source/(name).
    /// A copy in the config folder takes precedence, so it can be swapped without touching the repository.
    /// </summary>
    public static string Find(string configFolder, string pluginFolder)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(pluginFolder ?? ""));
        string[] candidates = [Path.Join(configFolder, "pob"), Path.Join(pluginFolder, "pob"), Path.GetFullPath(Path.Join(pluginFolder, "..", "..", "Source", name, "pob"))];
        return candidates.FirstOrDefault(IsCore) ?? candidates[^1];
    }

    /// <summary>
    /// Copies the programs of the core (2 MB) and returns the copy. Windows locks a program while it runs, and the core runs whenever somebody plays.
    /// Started in place, an update of the plugin that brings a new one would fail, even a forced one. The scripts are not locked and stay where they are.
    /// </summary>
    public static string RunCopy(string folder, string workFolder)
    {
        if (string.IsNullOrEmpty(workFolder)) return folder;
        try
        {
            var files = new[] { "host", "runtime" }.Select(x => Path.Join(folder, x)).Where(Directory.Exists).SelectMany(x => Directory.EnumerateFiles(x, "*", SearchOption.AllDirectories))
                .Select(x => Path.GetRelativePath(folder, x)).Order(StringComparer.Ordinal).ToList();
            using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var file in files)
            {
                sum.AppendData(Encoding.UTF8.GetBytes(file));
                sum.AppendData(File.ReadAllBytes(Path.Join(folder, file)));
            }

            // Each version has its own folder, so a copy that is still running is never overwritten
            var copy = Path.Join(workFolder, Convert.ToHexString(sum.GetHashAndReset())[..12]);
            foreach (var file in files)
            {
                var (from, to) = (new FileInfo(Path.Join(folder, file)), new FileInfo(Path.Join(copy, file)));
                if (to.Exists && to.Length == from.Length) continue;
                Directory.CreateDirectory(to.DirectoryName!);
                from.CopyTo(to.FullName, true);
            }

            foreach (var old in Directory.EnumerateDirectories(workFolder).Where(x => Path.GetFileName(x) != Path.GetFileName(copy)))
                try { Directory.Delete(old, true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* still in use, next time */ }

            return copy;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return folder; // better in place than not at all
        }
    }

    public async Task Start(CancellationToken cancel)
    {
        if (Running) return;
        Stop();
        var run = RunCopy(folder, workFolder);
        var start = new ProcessStartInfo(Path.Join(run, "host", "luahost.exe"))
        {
            WorkingDirectory = Path.Join(folder, "src"), UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false)
        };
        start.ArgumentList.Add(Path.Join(run, "runtime"));
        start.ArgumentList.Add("../web/engine/worker.lua");
        start.Environment["LUA_PATH"] = "../web/engine/model/?.lua;../web/engine/?.lua;;";
        start.Environment["POB_ENGINE_PATH"] = "../web/engine";
        start.Environment["POB_VARIANT"] = "";
        var ready = _ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => Receive(process, e.Data);
        process.ErrorDataReceived += (_, e) => Remember(e.Data);
        process.Exited += (_, _) => Lost(process, "process ended");
        process.Start();
        _process = process;
        try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch (Exception) { /* then it runs with normal priority */ }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(60), cancel).ConfigureAwait(false);
    }

    public async Task<JToken> Call(string method, JObject arguments, TimeSpan timeout, CancellationToken cancel)
    {
        var answer = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        int number;
        lock (_pending) _pending[number = ++_number] = answer;
        try
        {
            if (!Running) throw new IOException("calculation core is not running");
            await _process.StandardInput.WriteLineAsync(new JObject { ["id"] = number, ["method"] = method, ["params"] = arguments }.ToString(Formatting.None).AsMemory(), cancel).ConfigureAwait(false);
            await _process.StandardInput.FlushAsync(cancel).ConfigureAwait(false);
            return await answer.Task.WaitAsync(timeout, cancel).ConfigureAwait(false);
        }
        finally
        {
            lock (_pending) _pending.Remove(number);
        }
    }

    private void Receive(Process start, string line)
    {
        if (string.IsNullOrEmpty(line) || start != _process) return;
        JObject o;
        try { o = JObject.Parse(line); }
        catch (JsonException) { return; }

        if ((string)o["event"] == "ready")
        {
            _ready?.TrySetResult(true);
            return;
        }

        TaskCompletionSource<JToken> waiting;
        lock (_pending) if ((int?)o["id"] is not { } id || !_pending.TryGetValue(id, out waiting)) return;
        if (o["error"] is { } error) waiting.TrySetException(new InvalidOperationException((string)error["message"] ?? "unknown error"));
        else waiting.TrySetResult(o["result"]);
    }

    private void Remember(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        lock (_lastMessages)
        {
            _lastMessages.Enqueue(line.Length > 200 ? line[..200] : line);
            while (_lastMessages.Count > 5) _lastMessages.Dequeue();
        }
    }

    private void Lost(Process start, string reason)
    {
        if (start != _process) return;
        _ready?.TrySetException(new IOException(reason));
        lock (_pending)
            foreach (var waiting in _pending.Values) waiting.TrySetException(new IOException(reason));
    }

    public void Stop()
    {
        if (Interlocked.Exchange(ref _process, null) is not { } p) return;
        try
        {
            // When its input closes, the core ends by itself. Only while it is calculating does that take too long
            p.StandardInput.Close();
            if (!p.WaitForExit(300)) p.Kill();
        }
        catch (Exception) { /* already ended */ }

        p.Dispose();
        lock (_pending)
            foreach (var waiting in _pending.Values) waiting.TrySetException(new IOException("stopped"));
    }

    public void Dispose() => Stop();
}
