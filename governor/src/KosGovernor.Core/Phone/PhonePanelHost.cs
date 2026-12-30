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
/// The phone's panel of KosStart.exe (docs/phone-api.md), over a <see cref="StartChannel"/>. Only while the panel is on in the toolbox and
/// KOS Start is the Start menu.
/// </summary>
internal sealed class PhonePanelHost : StartChannel
{
    /// <summary>The tag of the message that carries the pipe's name to KosStart.exe (shell\start\PhoneData.h).</summary>
    internal const nuint PipeTag = 0x4B4F5350; // "KOSP"
    internal const string PipePrefix = "KOS-phone-";
    /// <summary>More than KosStart.exe can owe: a transfer's window and answers, and the phone's paced lines while a write waits (5 s).</summary>
    internal const int MaxWaiting = 512;

    readonly IPanelPhones _phones;
    readonly Func<bool> _gamemode;
    readonly AutoResetEvent _now = new(false);
    readonly System.Collections.Concurrent.ConcurrentQueue<(PanelLine Line, Action? Then)> _done = new();
    volatile bool _open, _here;

    public PhonePanelHost(IPanelPhones phones, Func<bool> gamemode) : this(phones, gamemode, null, null) { }

    internal PhonePanelHost(IPanelPhones phones, Func<bool> gamemode, Func<string, bool>? offer, Func<int, bool>? isStart) : base("Phone panel", PipePrefix, PipeTag, offer, isStart)
    {
        (_phones, _gamemode) = (phones, gamemode);
        Start();
    }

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

    /// <summary>Only "file-data" and "clip" may be longer than <see cref="StartChannel.MaxAskLine"/>.</summary>
    protected override int MaxLine => PhoneLinkState.MaxDataLine;

    protected override void Connected()
    {
        while (_done.TryDequeue(out _)) { } // for a KosStart.exe that is gone
        _here = true;
    }

    protected override void Closed()
    {
        _here = false;
        _phones.StopMoves();
    }

    protected override void Talk(Action<string> send, WaitHandle ended)
    {
        void Write(PanelLine line) => send(PhoneJson.Write(line));
        var icons = new HashSet<string>(StringComparer.Ordinal);
        PhoneLinkState? shown = null;
        long? due = 0; // when the phone's picture is to be sent; null: nothing changed
        string? last = null;
        while (true)
        {
            var phone = _phones.Current(out var name);
            if (phone != shown) { if (shown is not null) { _phones.StopMoves(); _open = false; } due = 0; icons.Clear(); shown = phone; last = null; Write(new PanelLine { T = "none" }); }
            while (_done.TryDequeue(out var done)) { Write(done.Line); done.Then?.Invoke(); }
            var look = due <= Environment.TickCount64;
            if (look) due = null;
            if (look && phone?.View(name, _gamemode()) is { } view)
            {
                foreach (var small in view.Photos!)
                    if (!icons.Contains(small) && phone.Photo(small) is { } picture) { icons.Add(small); Write(new PanelLine { T = "photo", Id = small, Image = picture }); }
                foreach (var icon in view.Notes!.Select(n => n.Icon).Distinct())
                    if (icon.Length > 0 && !icons.Contains(icon) && phone.Icon(icon) is { } image) { icons.Add(icon); Write(new PanelLine { T = "icon", Id = icon, Image = image }); }
                var json = PhoneJson.Write(view);
                if (json != last) { last = json; send(json); }
            }
            var why = WaitHandle.WaitAny([Stopped, ended, _now, Changed], due is { } at ? (int)Math.Clamp(at - Environment.TickCount64, 0, GatherMs) : Timeout.Infinite);
            if (why < 2) return; // the pipe goes: KosStart.exe forgets the phone
            if (why == 3) due ??= Environment.TickCount64 + GatherMs; // a burst of notifications is one picture; a transfer's part doesn't wait for it
        }
    }

    protected override void Hear(PhoneServer.LineReader lines)
    {
        var pace = new Allowance(20, 5);
        try
        {
            while (lines.Next() is { } line)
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
                    if (!free || pace.Take(Environment.TickCount64) == 0) Refused(); // never a flood of them
                    if (ask?.T is "file" or "photo" or "clip") Done(ask.T, false, ask.Move); // KOS Start waits for these
                }
            }
        }
        finally { _open = false; }
    }
}
