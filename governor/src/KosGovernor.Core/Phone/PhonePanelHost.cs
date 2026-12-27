namespace KosGovernor.Core;

/// <summary>What the panel's channel needs of the phone server (a fake one in the tests).</summary>
internal interface IPanelPhones
{
    /// <summary>The phone the panel shows now (the last one connected), or null.</summary>
    PhoneLinkState? Current(out string name);
    /// <summary>Hands a request to that phone; false when it isn't one it may get.</summary>
    bool Ask(PanelAsk ask);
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

    readonly IPanelPhones _phones;
    readonly Func<bool> _gamemode;
    readonly System.Collections.Concurrent.ConcurrentQueue<PanelLine> _done = new();
    readonly HashSet<string> _icons = new(StringComparer.Ordinal); // sent to this KosStart.exe already
    PhoneLinkState? _shown;
    string? _last;

    public PhonePanelHost(IPanelPhones phones, Func<bool> gamemode) : this(phones, gamemode, null, null) { }

    internal PhonePanelHost(IPanelPhones phones, Func<bool> gamemode, Func<string, bool>? offer, Func<int, bool>? isStart) : base("Phone panel", PipePrefix, PipeTag, offer, isStart)
    {
        (_phones, _gamemode) = (phones, gamemode);
        Start();
    }

    /// <summary>What a request came to: the panel says so.</summary>
    public void Done(string what, bool ok)
    {
        _done.Enqueue(new PanelLine { T = "done", What = what, Ok = ok });
        Poke();
    }

    protected override void Connected()
    {
        _icons.Clear();
        (_shown, _last) = (null, null);
    }

    protected override void Send(Action<string> write)
    {
        var phone = _phones.Current(out var name);
        if (phone != _shown) { _icons.Clear(); (_shown, _last) = (phone, null); write(PhoneJson.Write(new PanelLine { T = "none" })); }
        if (phone?.View(name, _gamemode()) is { } view)
        {
            foreach (var icon in view.Notes!.Select(n => n.Icon).Distinct())
                if (icon.Length > 0 && !_icons.Contains(icon) && phone.Icon(icon) is { } image) { _icons.Add(icon); write(PhoneJson.Write(new PanelLine { T = "icon", Id = icon, Image = image })); }
            var json = PhoneJson.Write(view);
            if (json != _last) { _last = json; write(json); }
        }
        while (_done.TryDequeue(out var done)) write(PhoneJson.Write(done));
    }

    protected override bool Ask(string line) => PhoneJson.ParseAsk(line) is { } ask && _phones.Ask(ask);
}
