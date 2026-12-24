using System.Globalization;

namespace KosGovernor.Core;

public enum CouchVerbKind { Ready, Shown, Left, Open, Play, Back, CloseGame, ForceClose, Volume, Mute, Output, Gamemode, Profile, Power, GameBarClose, Captures, CaptureOpen,
    Display, DisplayKeep, DisplayBack, Hdr, Frames, Tv, TvScreens, TvSetup, Sheet, GameSet, GameCaptures, Light, PadTest, Field }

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
            "tv" when Number(arg, 1, out var v) => new(CouchVerbKind.Tv, "", v), // TV mode on (1) or off (0)
            "tv-screens" when arg is null => new(CouchVerbKind.TvScreens), // TV mode's setup opened: the screens to choose from
            "tv-setup" when TvSetup(arg) is not null => new(CouchVerbKind.TvSetup, arg!),
            "sheet" when Id(arg) => new(CouchVerbKind.Sheet, arg!), // a game's page opened: its sessions and its own settings
            // a setting of the game whose page was last asked for: which (a SheetSetting, 0 to 4) twice, plus 1 for a step up
            "game-set" when Number(arg, 9, out var v) => new(CouchVerbKind.GameSet, "", v),
            // that game's captures: of the session at that place of the list it was sent, or of any (CouchSheet.AllSessions)
            "game-captures" when Number(arg, CouchSheet.AllSessions, out var v) && (v < CouchSheet.MaxSessions || v == CouchSheet.AllSessions) => new(CouchVerbKind.GameCaptures, "", v),
            // the light bar option: a LightMode (0 to 4) times 8, plus the colour's place in CouchLight.Colors (0 to 7)
            "light" when Number(arg, 39, out var v) => new(CouchVerbKind.Light, "", v),
            "padtest" when Number(arg, 1, out var v) => new(CouchVerbKind.PadTest, "", v), // the controller test opened (1) or was left (0)
            "field" when Number(arg, 1, out var v) => new(CouchVerbKind.Field, "", v), // the text field (the games' search) is open (1) or not (0)
            _ => null,
        };
    }

    /// <summary>
    /// TV mode's choice, "screen,output,hdr": the screen's place in the list the app was sent (tv-screens), the output's place in the
    /// outputs it was sent (<see cref="NoOutput"/>: leave the sound as it is), HDR 0 off, 1 on, 2 as it is. Null for anything else.
    /// The places are checked against those lists by the engine.
    /// </summary>
    public static (int Screen, int Output, int Hdr)? TvSetup(string? text)
    {
        if (text is null || text.Split(',') is not { Length: 3 } parts) return null;
        if (!Number(parts[0], CouchLines.MaxScreens - 1, out var s) || !Number(parts[1], NoOutput, out var o) || !Number(parts[2], 2, out var h)) return null;
        return o >= CouchLines.MaxOutputs && o != NoOutput ? null : (s, o, h);
    }

    public const int NoOutput = 99;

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
    public const int MaxProfiles = 32, MaxOutputs = 16, MaxScreens = 8;

    /// <summary>TV mode: on (kept or waiting), a TV chosen, and opening in TV mode.</summary>
    public static string Tv(bool on, bool configured, bool atStart) => $"tv\t{(on ? 1 : 0)}\t{(configured ? 1 : 0)}\t{(atStart ? 1 : 0)}";

    /// <summary>TV mode's setup: the screens' names (at most <see cref="MaxScreens"/>) and what is chosen now: the screen's place (-1
    /// none), the output's place in the outputs line (-1 leave it), HDR (0 off, 1 on, 2 as it is).</summary>
    public static string TvScreens(IReadOnlyList<string> names, int screen, int output, int hdr) => string.Join('\t',
        ["tv-screens", Place(screen, Math.Min(names.Count, MaxScreens)), Place(output, MaxOutputs), (hdr is 0 or 1 ? hdr : 2).ToString(CultureInfo.InvariantCulture),
         .. names.Take(MaxScreens).Select(n => CouchGames.Field(n, 120))]);

    static string Place(int at, int count) => (at >= 0 && at < count ? at : -1).ToString(CultureInfo.InvariantCulture);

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

    /// <summary>What a phone typed, for the app's open field (<see cref="CouchTyping.Valid"/>: no tab nor line break in it).</summary>
    public static string Typed(string text, bool enter) => $"typed\t{(enter ? "1" : "0")}\t{text}";
    /// <summary>The light bar option: its mode (0 to 4) and its colour's place (0 to 7).</summary>
    public static string Light(CouchLight light) => $"light\t{((int)light.Mode).ToString(CultureInfo.InvariantCulture)}\t{light.Color.ToString(CultureInfo.InvariantCulture)}";
}
