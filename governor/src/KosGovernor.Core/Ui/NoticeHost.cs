namespace KosGovernor.Core;

/// <summary>The engine to KosStart.exe: every notice kept and whether Do Not Disturb is on (sent whole each time something changed).</summary>
public sealed class NoticesLine
{
    public string T { get; set; } = "notices";
    public bool Quiet { get; set; }
    /// <summary>Only because gamemode is on: it goes off by itself.</summary>
    public bool ByGame { get; set; }
    public NoticeLine[] Items { get; set; } = [];
}

public sealed class NoticeLine
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public bool Warning { get; set; }
    /// <summary>It has something to open.</summary>
    public bool Act { get; set; }
    /// <summary>When it came, in milliseconds since 1970 (UTC).</summary>
    public long When { get; set; }
}

/// <summary>
/// The engine's notices for KOS Start's list, over a <see cref="StartChannel"/>. Asked back, from a closed list: "look" (the panel opened:
/// what no longer holds goes), "dismiss" and "open" (Id), "clear", "quiet" (On).
/// </summary>
internal sealed class NoticeHost : StartChannel
{
    /// <summary>The tag of the message that carries the pipe's name to KosStart.exe (shell\start\NoticeData.h).</summary>
    internal const nuint PipeTag = 0x4B4F534E; // "KOSN"
    internal const string PipePrefix = "KOS-notices-";

    readonly NoticeList _list;
    readonly Func<Quiet> _quiet;
    readonly Action<bool> _setQuiet;
    readonly bool _real;
    string? _last;
    volatile bool _connected;

    public NoticeHost(NoticeList list, Func<Quiet> quiet) : this(list, quiet, Quiet.SetManual, null, null) { }

    internal NoticeHost(NoticeList list, Func<Quiet> quiet, Action<bool> setQuiet, Func<string, bool>? offer, Func<int, bool>? isStart)
        : base("Notices", PipePrefix, PipeTag, offer, isStart)
    {
        (_list, _quiet, _setQuiet, _real) = (list, quiet, setQuiet, offer is null);
        Start();
    }

    /// <summary>With another Start menu chosen, this one is looked for twice a minute only.</summary>
    protected override int OfferMs => _real && !StartHost.Wanted() ? 30000 : 2000;

    /// <summary>KOS Start is there to show the list.</summary>
    public bool Listed => _connected;

    protected override void Connected() => (_last, _connected) = (null, true);
    protected override void Closed() => _connected = false;

    protected override void Send(Action<string> write)
    {
        var quiet = _quiet();
        var json = PhoneJson.Write(new NoticesLine
        {
            Quiet = quiet.On, ByGame = quiet.ByGame,
            Items = _list.Items.Select(i => new NoticeLine
            {
                Id = i.Id, Title = i.Notice.Title.Length > NoticeList.MaxTitle ? i.Notice.Title[..NoticeList.MaxTitle] : i.Notice.Title, Text = i.Notice.Text,
                Warning = i.Notice.Warning, Act = i.Notice.Click is not null, When = i.At.ToUnixTimeMilliseconds(),
            }).ToArray(),
        });
        if (json == _last) return;
        _last = json;
        write(json);
    }

    protected override bool Ask(string line)
    {
        if (PhoneJson.ParseAsk(line) is not { } ask) return false;
        var id = int.TryParse(ask.Id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
        switch (ask.T)
        {
            case "look": _list.Prune(); break;
            case "clear": _list.Clear(); break;
            case "dismiss" when id > 0: _list.Take(id); break;
            case "open" when id > 0:
                try { _list.Take(id)?.Click?.Invoke(); }
                catch (Exception ex) { Log.Warn($"A listed notice couldn't be opened ({ex.GetType().Name})."); }
                break;
            case "quiet" when ask.On is { } on:
                try { _setQuiet(on); }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { Log.Warn($"Do Not Disturb couldn't be saved ({ex.GetType().Name})."); }
                break;
            default: return false;
        }
        Poke();
        return true;
    }
}
