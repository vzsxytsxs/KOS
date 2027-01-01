using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KosGovernor.Core;

/// <summary>
/// A private channel between KOS Engine and KosStart.exe (the phone's panel, the notices). A named pipe with a random name, made
/// first-instance-only, that only the signed-in user, SYSTEM and Administrators may open; its name is handed to KosStart.exe's window, and
/// each end checks which program the other is (here: the KosStart.exe beside the engine). Nothing of it is written to disk or to the log.
/// One thread, asleep until something changes.
/// </summary>
internal abstract class StartChannel : IDisposable
{
    protected const int MaxAskLine = 4096, GatherMs = 200;

    readonly string _name, _prefix;
    readonly Func<string, bool> _offer;
    readonly Func<int, bool> _isStart;
    readonly AutoResetEvent _changed = new(false);
    readonly ManualResetEvent _stop = new(false);
    readonly Thread _thread;

    /// <param name="offer">Hands the pipe's name to KosStart.exe; false when it isn't there (null: the real one, with this tag).</param>
    /// <param name="isStart">Whether that process is KosStart.exe (null: the one beside the engine).</param>
    protected StartChannel(string name, string prefix, nuint tag, Func<string, bool>? offer, Func<int, bool>? isStart)
    {
        (_name, _prefix) = (name, prefix);
        _offer = offer ?? (id => Offer(id, tag));
        _isStart = isStart ?? IsStart;
        _thread = new Thread(Loop) { IsBackground = true, Name = "KOS " + name.ToLowerInvariant() };
    }

    /// <summary>Last in the derived constructor: the thread uses its fields.</summary>
    protected void Start() => _thread.Start();

    /// <summary>What it shows changed.</summary>
    public void Poke() => _changed.Set();

    /// <summary>How long until the name is offered again to a KosStart.exe that isn't there.</summary>
    protected virtual int OfferMs => 2000;

    /// <summary>The longest line KosStart.exe may send.</summary>
    protected virtual int MaxLine => MaxAskLine;
    protected WaitHandle Stopped => _stop;
    protected WaitHandle Changed => _changed;

    /// <summary>A new connection: what was sent to the last one counts for nothing.</summary>
    protected abstract void Connected();
    /// <summary>Writes what changed since the last call (at least once per connection, then after each <see cref="Poke"/>).</summary>
    protected virtual void Send(Action<string> write) { }
    protected virtual void Closed() { }
    /// <summary>A request of KosStart.exe; false when it isn't one it may make.</summary>
    protected virtual bool Ask(string line) => false;

    void Loop()
    {
        while (!_stop.WaitOne(0))
        {
            try { Serve(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException or AggregateException)
            {
                Log.Warn($"{_name}: the channel to KOS Start closed ({ex.GetType().Name}).");
            }
            _stop.WaitOne(OfferMs);
        }
    }

    void Serve()
    {
        var id = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        using var user = System.Security.Principal.WindowsIdentity.GetCurrent(); // the engine runs as the logged-in user (its task's interactive token)
        using var pipe = PhoneTerminalProcess.Pipe(_prefix + id, PipeDirection.InOut, user.User!);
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
            Log.Warn($"{_name}: another program (pid {pid}) opened the channel; refused.");
            return;
        }
        Connected();
        try
        {
            var ended = new ManualResetEvent(false);
            new Thread(() => { try { Read(pipe); } finally { ended.Set(); } }) { IsBackground = true, Name = "KOS " + _name.ToLowerInvariant() + " asks" }.Start();
            Talk(json => Write(pipe, json), ended);
        }
        finally { Closed(); }
    }

    /// <summary>Until KosStart.exe leaves (<paramref name="ended"/>) or the channel stops: the pipe goes then, and KosStart.exe forgets it all.</summary>
    protected virtual void Talk(Action<string> write, WaitHandle ended)
    {
        while (true)
        {
            Send(write);
            if (WaitHandle.WaitAny([_stop, ended, _changed]) != 2) return;
            if (_stop.WaitOne(GatherMs)) return; // a burst is one picture
        }
    }

    static void Write(NamedPipeServerStream pipe, string json)
    {
        using var late = new CancellationTokenSource(TimeSpan.FromSeconds(5)); // a KosStart.exe that hangs: closed, offered again
        try { pipe.WriteAsync(Encoding.UTF8.GetBytes(json + "\n"), late.Token).AsTask().GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { throw new IOException("KosStart.exe doesn't read."); }
    }

    void Read(NamedPipeServerStream pipe)
    {
        try { Hear(new PhoneServer.LineReader(pipe, MaxLine)); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException) { } // the pipe closed (a read under way ends as cancelled)
    }

    /// <summary>What KosStart.exe asks: each line at most <see cref="MaxLine"/> bytes, paced, and checked against the closed list.</summary>
    protected virtual void Hear(PhoneServer.LineReader lines)
    {
        var pace = new Allowance(20, 5);
        while (lines.Next() is { } line)
        {
            if (pace.Take(Environment.TickCount64) != 0) continue; // faster than a hand: dropped
            if (!Ask(line)) Refused();
        }
    }
    protected void Refused() => Log.Warn($"{_name}: a request from KOS Start was refused.");

    /// <summary>Hands the name to the KosStart.exe beside the engine (its message-only window, KosStart.Claim).</summary>
    static bool Offer(string id, nuint tag)
    {
        if (!StartHost.Wanted()) return false;
        for (var w = IntPtr.Zero; (w = FindWindowEx(new IntPtr(-3), w, "KosStart.Claim", null)) != IntPtr.Zero;) // HWND_MESSAGE
        {
            if (GetWindowThreadProcessId(w, out var pid) == 0 || !IsStart(pid)) continue;
            var text = Marshal.StringToHGlobalUni(id);
            try
            {
                var data = new CopyData { Tag = tag, Size = id.Length * 2, Data = text };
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
