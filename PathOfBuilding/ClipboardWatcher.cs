using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;
using PluginShared;

namespace EquipmentCheck;

/// <summary>
/// Notices when a piece of gear was copied (Ctrl+C in the game or the copy button of the trade site).
/// Only looks at the first characters: anything that does not start with "Item Class:" is not even read. Never writes to it.
/// </summary>
public sealed class ClipboardWatcher : IDisposable
{
    private const uint UnicodeText = 13;
    private const string Prefix = "Item Class:";
    private const int MaxChars = 8000;
    private readonly ConcurrentQueue<string> _new = new();
    private readonly Timer _timer;
    private uint _lastSequence = GetClipboardSequenceNumber(); // what was in there before the start is nobody's business
    private int _busy;

    public ClipboardWatcher() => _timer = new Timer(_ => Poll(), null, 500, 300);

    public bool TryTake(out string text) => _new.TryDequeue(out text);

    private void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var state = GetClipboardSequenceNumber();
            if (state == _lastSequence) return;
            if (!IsClipboardFormatAvailable(UnicodeText))
            {
                _lastSequence = state;
                return;
            }

            if (!OpenClipboard(IntPtr.Zero)) return; // busy right now, try again in a moment
            try
            {
                _lastSequence = state;
                if (Read() is { } text) _new.Enqueue(text);
            }
            finally { CloseClipboard(); }
        }
        catch (Exception) { /* then at the next copy */ }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    private static unsafe string Read()
    {
        var handle = GetClipboardData(UnicodeText);
        if (handle == IntPtr.Zero) return null;
        var length = (int)Math.Min((ulong)GlobalSize(handle) / 2, MaxChars);
        var pointer = (char*)GlobalLock(handle);
        if (pointer == null) return null;
        try
        {
            var content = new ReadOnlySpan<char>(pointer, length);
            if (!content.StartsWith(Prefix)) return null;
            var end = content.IndexOf('\0');
            return new string(end >= 0 ? content[..end] : content);
        }
        finally { GlobalUnlock(handle); }
    }

    public void Dispose() => _timer.Dispose();

    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr window);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr handle);
}
