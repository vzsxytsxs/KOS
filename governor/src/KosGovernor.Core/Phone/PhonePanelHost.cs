using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>What the panel's channel needs of the phone server (a fake one in the tests).</summary>
internal interface IPanelPhones
{
    /// <summary>The phone the panel shows now (the last one connected), or null.</summary>
    PhoneLinkState? Current(out string name);
    /// <summary>Hands a request to that phone; false when it isn't one it may get.</summary>
    bool Ask(PanelAsk ask);
    /// <summary>Nobody here takes or gives a transfer's parts any more: every phone's ends, and the phone hears it.</summary>
    void StopMoves();
}

/// <summary>
/// The channel between KOS Engine and KosStart.exe for the phone's panel (docs/phone-api.md). Only while the panel is on in the toolbox and
/// KOS Start is the Start menu. A named pipe with a random name, made first-instance-only, that only the signed-in user, SYSTEM and
/// Administrators may open; its name is handed to KosStart.exe's window, and each end checks which program the other is (here: the
/// KosStart.exe beside the engine). Nothing of it is written to disk or to the log. One thread, asleep until something changes.
/// </summary>
internal sealed class PhonePanelHost : IDisposable
{
    /// <summary>The tag of the message that carries the pipe's name to KosStart.exe (shell\start\PhoneData.h).</summary>
    internal const nuint PipeTag = 0x4B4F5350; // "KOSP"
    internal const string PipePrefix = "KOS-phone-";
    /// <summary>A request's line; only "file-data" and "clip" may be as long as <see cref="PhoneLinkState.MaxDataLine"/>.</summary>
    const int MaxAskLine = 4096, OfferMs = 2000, GatherMs = 200;
    /// <summary>More than KosStart.exe can owe: a transfer's window and answers, and the phone's paced lines while a write waits (5 s).</summary>
    internal const int MaxWaiting = 512;

    readonly IPanelPhones _phones;
    readonly Func<bool> _gamemode;
    readonly Func<string, bool> _offer;
    readonly Func<int, bool> _isStart;
    readonly AutoResetEvent _changed = new(false), _now = new(false);
    readonly ManualResetEvent _stop = new(false);
    readonly System.Collections.Concurrent.ConcurrentQueue<(PanelLine Line, Action? Then)> _done = new();
    volatile bool _open, _here;
    readonly Thread _thread;

    public PhonePanelHost(IPanelPhones phones, Func<bool> gamemode) : this(phones, gamemode, Offer, IsStart) { }

    /// <param name="offer">Hands the pipe's name to KosStart.exe; false when it isn't there.</param>
    /// <param name="isStart">Whether that process is KosStart.exe.</param>
    internal PhonePanelHost(IPanelPhones phones, Func<bool> gamemode, Func<string, bool> offer, Func<int, bool> isStart)
    {
        (_phones, _gamemode, _offer, _isStart) = (phones, gamemode, offer, isStart);
        _thread = new Thread(Loop) { IsBackground = true, Name = "KOS phone panel" };
        _thread.Start();
    }

    /// <summary>The phone, or gamemode, changed.</summary>
    public void Poke() => _changed.Set();

    /// <summary>What a request came to: the panel says so.</summary>
    public void Done(string what, bool ok, int? move) => Tell(new PanelLine { T = "done", What = what, Ok = ok, Move = move }, null);

    /// <summary>The text the phone shared is on this PC's clipboard now (KosStart.exe says so, after copying it).</summary>
    public Action? Copied { get; set; }

    /// <summary>A line of its own for KOS Start, in order and without waiting; <paramref name="then"/> once KOS Start took it.</summary>
    public void Tell(PanelLine line, Action? then)
    {
        if (!_here || _done.Count >= MaxWaiting) return; // nobody to tell, or a phone that floods
        _done.Enqueue((line, then));
        _now.Set();
    }

    /// <summary>The panel is on screen now.</summary>
    public bool Open => _open;

    void Loop()
    {
        while (!_stop.WaitOne(0))
        {
            try { Serve(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException or AggregateException)
            {
                Log.Warn($"Phone panel: the channel to KOS Start closed ({ex.GetType().Name}).");
            }
            _stop.WaitOne(OfferMs);
        }
    }

    void Serve()
    {
        var id = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        using var user = System.Security.Principal.WindowsIdentity.GetCurrent(); // the engine runs as the logged-in user (its task's interactive token)
        using var pipe = PhoneTerminalProcess.Pipe(PipePrefix + id, PipeDirection.InOut, user.User!);
        using var cancel = new CancellationTokenSource();
        var connect = pipe.WaitForConnectionAsync(cancel.Token);
        while (!connect.IsCompleted)
        {
            _offer(id); // KosStart.exe may start later, or again
            if (WaitHandle.WaitAny([((IAsyncResult)connect).AsyncWaitHandle, _stop], OfferMs) == 1)
            {
                cancel.Cancel();
                return;
            }
        }
        connect.GetAwaiter().GetResult();
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var pid) || !_isStart(pid))
        {
            Log.Warn($"Phone panel: another program (pid {pid}) opened the channel; refused.");
            return;
        }
        while (_done.TryDequeue(out _)) { } // for a KosStart.exe that is gone
        _here = true;
        try { Talk(pipe); }
        finally
        {
            _here = false;
            _phones.StopMoves();
        }
    }

    void Talk(NamedPipeServerStream pipe)
    {
        var ended = new ManualResetEvent(false);
        new Thread(() => { try { Read(pipe); } finally { _open = false; ended.Set(); } }) { IsBackground = true, Name = "KOS phone panel asks" }.Start();
        var icons = new HashSet<string>(StringComparer.Ordinal);
        PhoneLinkState? shown = null;
        long? due = 0; // when the phone's picture is to be sent; null: nothing changed
        string? last = null;
        while (true)
        {
            var phone = _phones.Current(out var name);
            if (phone != shown)
            {
                if (shown is not null) { _phones.StopMoves(); _open = false; } // KOS Start puts that phone's panel away, and doesn't say so when it closes
                due = 0;
                icons.Clear(); shown = phone; last = null;
                Write(pipe, new PanelLine { T = "none" });
            }
            while (_done.TryDequeue(out var done)) { Write(pipe, done.Line); done.Then?.Invoke(); }
            var look = due <= Environment.TickCount64;
            if (look) due = null;
            if (look && phone?.View(name, _gamemode()) is { } view)
            {
                foreach (var small in view.Photos!)
                    if (!icons.Contains(small) && phone.Photo(small) is { } picture) { icons.Add(small); Write(pipe, new PanelLine { T = "photo", Id = small, Image = picture }); }
                foreach (var icon in view.Notes!.Select(n => n.Icon).Distinct())
                    if (icon.Length > 0 && !icons.Contains(icon) && phone.Icon(icon) is { } image) { icons.Add(icon); Write(pipe, new PanelLine { T = "icon", Id = icon, Image = image }); }
                var json = PhoneJson.Write(view);
                if (json != last) { last = json; Write(pipe, json); }
            }
            var why = WaitHandle.WaitAny([_stop, ended, _now, _changed], due is { } at ? (int)Math.Clamp(at - Environment.TickCount64, 0, GatherMs) : Timeout.Infinite);
            if (why < 2) return; // the pipe goes: KosStart.exe forgets the phone
            if (why == 3) due ??= Environment.TickCount64 + GatherMs; // a burst of notifications is one picture; a transfer's part doesn't wait for it
        }
    }

    static void Write(NamedPipeServerStream pipe, PanelLine line) => Write(pipe, PhoneJson.Write(line));

    static void Write(NamedPipeServerStream pipe, string json)
    {
        using var late = new CancellationTokenSource(TimeSpan.FromSeconds(5)); // a KosStart.exe that hangs: closed, offered again
        try { pipe.WriteAsync(Encoding.UTF8.GetBytes(json + "\n"), late.Token).AsTask().GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { throw new IOException("KosStart.exe doesn't read."); }
    }

    /// <summary>What KosStart.exe asks: each line at most <see cref="MaxAskLine"/> bytes, paced, and checked against the closed list.</summary>
    void Read(NamedPipeServerStream pipe)
    {
        var pace = new Allowance(20, 5);
        try
        {
            var reader = new PhoneServer.LineReader(pipe, PhoneLinkState.MaxDataLine);
            while (reader.Next() is { } line)
            {
                var ask = PhoneJson.ParseAsk(line);
                if (ask?.T == "file-data") { _phones.Ask(ask); continue; } // at the transfer's own pace, checked there; one stopped meanwhile is dropped
                // Several files dropped at once come as fast as the phone takes them, one at a time: its own answers are their pace. The other
                // three must not be lost, and cost nothing.
                var free = ask?.T is "file" or "stop" or "open" or "copied";
                if (!free && pace.Take(Environment.TickCount64) != 0) // faster than a hand: dropped
                {
                    if (ask?.T is "photo" or "clip") Done(ask.T, false, ask.Move);
                    continue;
                }
                if (line.Length > MaxAskLine && ask?.T != "clip") ask = null;
                if (ask is { T: "open", On: { } on }) { _open = on; continue; }
                if (ask is { T: "copied", On: { } copied }) { if (copied) Copied?.Invoke(); continue; }
                if (ask is null || !_phones.Ask(ask))
                {
                    if (!free || pace.Take(Environment.TickCount64) == 0) Log.Warn("Phone panel: a request from KOS Start was refused."); // never a flood of them
                    if (ask?.T is "file" or "photo" or "clip") Done(ask.T, false, ask.Move); // KOS Start waits for these
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException) { } // the pipe closed (a read under way ends as cancelled)
    }

    /// <summary>Hands the name to the KosStart.exe beside the engine (its message-only window, KosStart.Claim).</summary>
    static bool Offer(string id)
    {
        if (!StartHost.Wanted()) return false;
        for (var w = IntPtr.Zero; (w = FindWindowEx(new IntPtr(-3), w, "KosStart.Claim", null)) != IntPtr.Zero;) // HWND_MESSAGE
        {
            if (GetWindowThreadProcessId(w, out var pid) == 0 || !IsStart(pid)) continue;
            var text = Marshal.StringToHGlobalUni(id);
            try
            {
                var data = new CopyData { Tag = PipeTag, Size = id.Length * 2, Data = text };
                return SendMessageTimeout(w, 0x004A, IntPtr.Zero, ref data, 0x2, 500, out _) != IntPtr.Zero; // WM_COPYDATA, SMTO_ABORTIFHUNG
            }
            finally { Marshal.FreeHGlobal(text); }
        }
        return false;
    }

    static bool IsStart(int pid) => string.Equals(ProcessControl.ImagePath(pid), StartHost.ExePath, StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        _stop.Set();
        _thread.Join(3000);
    }

    [StructLayout(LayoutKind.Sequential)] struct CopyData { public nuint Tag; public int Size; public IntPtr Data; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, ref CopyData data, uint flags, uint ms, out IntPtr result);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int pid);
}
