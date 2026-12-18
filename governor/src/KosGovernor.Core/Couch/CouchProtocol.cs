using System.Globalization;

namespace KosGovernor.Core;

public enum CouchVerbKind { Ready, Shown, Left, Open, Play, Back, CloseGame, ForceClose, Volume, Mute, Output, Gamemode, Profile, Power, GameBarClose, Captures, CaptureOpen,
    Display, DisplayKeep, DisplayBack, Hdr, Frames }

/// <summary>
/// One line from the couch app (KosCouch.exe), checked: only this closed list, each value in its range. The app runs without
/// administrator rights and the engine with them, so nothing it sends is taken as it comes; a line that doesn't fit is dropped whole.
/// </summary>
public readonly record struct CouchVerb(CouchVerbKind Kind, string Text = "", int Value = 0)
{
    public const int MaxLine = 512, MaxId = 300;
    public static readonly string[] PowerActions = ["sleep", "restart", "shutdown", "lock"];

    public static CouchVerb? Parse(string line)
    {
        if (line.Length is 0 or > MaxLine) return null;
        var parts = line.Split('\t');
        if (parts.Length > 2) return null;
        var arg = parts.Length == 2 ? parts[1] : null;
        return parts[0] switch
        {
            "ready" when arg is null => new(CouchVerbKind.Ready),
            "shown" when arg is null => new(CouchVerbKind.Shown),
            "left" when arg is null => new(CouchVerbKind.Left),
            "open" when arg is null => new(CouchVerbKind.Open),
            "back" when arg is null => new(CouchVerbKind.Back),
            "close-game" when arg is null => new(CouchVerbKind.CloseGame),
            "force-close" when arg is null => new(CouchVerbKind.ForceClose),
            "gamebar-close" when arg is null => new(CouchVerbKind.GameBarClose),
            "captures" when arg is null => new(CouchVerbKind.Captures),
            "capture" when Id(arg) => new(CouchVerbKind.CaptureOpen, arg!), // a file name of the list it was sent (CouchCaptures.Named)
            "play" when Id(arg) => new(CouchVerbKind.Play, arg!),
            "output" when Id(arg) => new(CouchVerbKind.Output, arg!),
            "power" when arg is not null && Array.IndexOf(PowerActions, arg) >= 0 => new(CouchVerbKind.Power, arg),
            "volume" when Number(arg, 100, out var v) => new(CouchVerbKind.Volume, "", v),
            "mute" when Number(arg, 1, out var v) => new(CouchVerbKind.Mute, "", v),
            "gamemode" when Number(arg, 1, out var v) => new(CouchVerbKind.Gamemode, "", v),
            "profile" when Number(arg, 999, out var v) => new(CouchVerbKind.Profile, "", v),
            "display" when Number(arg, 2, out var v) => new(CouchVerbKind.Display, "", v), // where the picture is shown: a DisplayWhere
            "display-keep" when arg is null => new(CouchVerbKind.DisplayKeep),
            "display-back" when arg is null => new(CouchVerbKind.DisplayBack),
            "hdr" when Number(arg, 1, out var v) => new(CouchVerbKind.Hdr, "", v),
            "frames" when Frames(arg) is not null => new(CouchVerbKind.Frames, arg!), // how its moves were drawn: for the log only
            _ => null,
        };
    }

    /// <summary>
    /// While the couch isn't open only these are acted on: the app saying it started, its Start menu shortcut asking to open, and how
    /// its moves were drawn (a line in the log, sent as it leaves the front). Anything else (a game to play or close, the volume, the
    /// power) is for a couch the user has in front of them. This keeps a stray line from doing something behind a game; it keeps no
    /// program out, since any program of the signed-in user can ask to open first.
    /// </summary>
    public bool AllowedWhen(bool couchOpen) => couchOpen || Kind is CouchVerbKind.Ready or CouchVerbKind.Open or CouchVerbKind.Frames;

    /// <summary>
    /// The app's count of how its moves were drawn, "frames,milliseconds they spanned,milliseconds spent drawing": three numbers of
    /// digits only, at most eight each. Null for anything else.
    /// </summary>
    public static (int Frames, int Ms, int DrawMs)? Frames(string? text)
    {
        if (text is null || text.Split(',') is not { Length: 3 } parts) return null;
        var values = new int[3];
        for (var i = 0; i < 3; i++)
            if (parts[i] is not { Length: <= 8 } || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out values[i])) return null;
        return (values[0], values[1], values[2]);
    }

    /// <summary>The log's line for that count: the frames a second while something moved (what the screen's refresh rate should
    /// be) and how long a frame took to draw. Null when nothing moved long enough to say.</summary>
    public static string? FramesLine(string text) => Frames(text) is not { Frames: > 0, Ms: > 0 } f ? null
        : string.Create(CultureInfo.InvariantCulture, $"Couch mode: {f.Frames} frames while something moved, {f.Frames * 1000.0 / f.Ms:0} a second, {(double)f.DrawMs / f.Frames:0.0} ms to draw each.");

    static bool Id(string? text) => text is { Length: > 0 and <= MaxId } && !text.Any(char.IsControl);

    /// <summary>Digits only (no sign, no spaces), at most four of them, from 0 to <paramref name="max"/>.</summary>
    static bool Number(string? text, int max, out int value)
    {
        value = 0;
        return text is { Length: > 0 and <= 4 } && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= max;
    }
}

/// <summary>The lines the engine sends the couch app besides the games (<see cref="CouchGames.Line"/>): one fact a line, tab-separated,
/// every text through <see cref="CouchGames.Field"/>.</summary>
public static class CouchLines
{
    public const int MaxProfiles = 32, MaxOutputs = 16;

    /// <summary>The game open now and since when (unix seconds); null: none.</summary>
    public static string Running(CouchGame? game, long sinceUnix) => game is null ? "running" : string.Join('\t',
        "running", CouchGames.Field(game.Id, CouchVerb.MaxId), CouchGames.Field(game.Name, 260), CouchGames.Field(game.Launcher, 40), CouchGames.Field(game.Profile, 80),
        Math.Max(0, sinceUnix).ToString(CultureInfo.InvariantCulture));

    public static string Gamemode(bool on) => on ? "gamemode\t1" : "gamemode\t0";

    public static string Profiles(int active, IReadOnlyList<string> names)
    {
        var shown = names.Take(MaxProfiles).Select(n => CouchGames.Field(n, 80)).ToList();
        return string.Join('\t', ["profiles", Math.Clamp(active, 0, Math.Max(0, shown.Count - 1)).ToString(CultureInfo.InvariantCulture), .. shown]);
    }

    public static string Audio(int volume, bool muted) => $"audio\t{Math.Clamp(volume, 0, 100).ToString(CultureInfo.InvariantCulture)}\t{(muted ? 1 : 0)}";

    /// <summary>The sound outputs (id, name) and which is the default one. An output without an id or a name is left out: the app pairs them.</summary>
    public static string Outputs(IReadOnlyList<(string Id, string Name, bool Default)> outputs)
    {
        var fields = new List<string>();
        var active = 0;
        foreach (var o in outputs)
        {
            string id = CouchGames.Field(o.Id, 80), name = CouchGames.Field(o.Name, 120);
            if (id.Length == 0 || name.Length == 0 || fields.Count / 2 == MaxOutputs) continue;
            if (o.Default) active = fields.Count / 2;
            fields.Add(id);
            fields.Add(name);
        }
        return string.Join('\t', ["outputs", active.ToString(CultureInfo.InvariantCulture), .. fields]);
    }

    /// <summary>-1 unknown or wired, else 0 (empty) to 3 (full).</summary>
    public static string Battery(int level) => $"battery\t{(level is >= 0 and <= 3 ? level : -1).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>A controller that says its battery as a percentage: no level, then the percentage (0 to 100).</summary>
    public static string BatteryPercent(int percent) => $"battery\t-1\t{Math.Clamp(percent, 0, 100).ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Whose icons the app shows: the controller in use is a PlayStation one, or any other (Xbox's icons).</summary>
    public static string Controller(bool playStation) => playStation ? "controller\tps" : "controller\txbox";
}
