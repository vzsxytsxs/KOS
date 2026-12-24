using System.Globalization;

namespace KosGovernor.Core;

/// <summary>One of a game's own settings the couch app's game page changes: the ones the toolbox's Games page keeps for the game.</summary>
public enum SheetSetting { Fps, Gpu, Hdr, Vibrance, Light }

/// <summary>Why a setting of the game page is grey: the game's program isn't known yet (nothing can be kept for it), the FPS limit
/// is held off by anti-cheat compatibility, what this PC doesn't have (a GPU profile to give, HDR, digital vibrance), and the light
/// bar's colour while couch mode's light bar option isn't "by game".</summary>
[Flags]
public enum SheetGrey { None = 0, NoProgram = 1, FpsHeld = 2, NoGpu = 4, NoHdr = 8, NoVibrance = 16, NoLight = 32 }

/// <summary>What the game page shows of the game's own settings. Fps: 0 when it has no limit of its own. Gpu: the profile's place in
/// <see cref="Gpus"/>, -1 with none of its own. Hdr: -1 none of its own, 0 off, 1 on. Vibrance: -1 none of its own, else 0 to 100.
/// Light: the light bar colour's place in <see cref="CouchLight.Colors"/>, -1 with none of its own.</summary>
public sealed record SheetSettings(int Fps, int Gpu, int Hdr, int Vibrance, IReadOnlyList<string> Gpus, SheetGrey Grey)
{
    public int Light { get; init; } = -1;

    public int Of(SheetSetting which) => which switch
    {
        SheetSetting.Fps => Fps, SheetSetting.Gpu => Gpu, SheetSetting.Hdr => Hdr, SheetSetting.Light => Light, _ => Vibrance,
    };

    public bool IsGrey(SheetSetting which) => (Grey & (SheetGrey.NoProgram | which switch
    {
        SheetSetting.Fps => SheetGrey.FpsHeld, SheetSetting.Gpu => SheetGrey.NoGpu, SheetSetting.Hdr => SheetGrey.NoHdr, SheetSetting.Light => SheetGrey.NoLight,
        _ => SheetGrey.NoVibrance,
    })) != 0;
}

/// <summary>
/// The couch app's game page (phase 26d): the game's sessions from the gamemode history, the captures made during them, and the
/// game's own settings, read from and written to the entry the toolbox's Games page keeps (<see cref="AutoGamemodeSettings.PerGame"/>):
/// there is no second place.
/// </summary>
public static class CouchSheet
{
    public const int MaxSessions = 20, AllSessions = 99, MaxGpus = 16;
    /// <summary>The limits left and right step through; 0: none of its own. A limit typed in the toolbox between two of these is
    /// kept until a press leaves it.</summary>
    public static readonly int[] FpsSteps = [0, 30, 40, 45, 50, 60, 72, 75, 90, 100, 120, 144, 165, 180, 240, 360];

    /// <summary>One session's line: when it began (Unix seconds), its minutes, and what was measured (-1: it wasn't): the average
    /// FPS, the 1 % low, the CPU's and the GPU's highest temperature (a session from before they were kept has none).</summary>
    public static string Session(GameSessionSummary s) => string.Join('\t', "session",
        new DateTimeOffset(DateTime.SpecifyKind(s.Start, DateTimeKind.Utc)).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
        Whole(s.Minutes, 99999), Whole(s.Fps, 9999), Whole(s.Low1, 9999), Whole(s.CpuTempMax, 200), Whole(s.GpuTempMax, 200));

    static string Whole(double? value, int max) =>
        (value is { } v && v >= 0 && !double.IsNaN(v) ? (int)Math.Min(max, Math.Round(v)) : -1).ToString(CultureInfo.InvariantCulture);

    /// <summary>The settings' line: what is grey, the five values, then the GPU profiles' names.</summary>
    public static string Line(SheetSettings s) => string.Join('\t',
        ["sheet-settings", ((int)s.Grey).ToString(CultureInfo.InvariantCulture), s.Fps.ToString(CultureInfo.InvariantCulture), s.Gpu.ToString(CultureInfo.InvariantCulture),
         s.Hdr.ToString(CultureInfo.InvariantCulture), s.Vibrance.ToString(CultureInfo.InvariantCulture), s.Light.ToString(CultureInfo.InvariantCulture), .. s.Gpus.Take(MaxGpus).Select(n => CouchGames.Field(n, 60))]);

    /// <summary>The page's block of lines for a game: its newest sessions, then its settings.</summary>
    public static string Lines(string id, IReadOnlyList<GameSessionSummary> sessions, SheetSettings settings) => string.Join('\n',
        ["sheet-begin\t" + CouchGames.Field(id, CouchVerb.MaxId), .. sessions.Take(MaxSessions).Select(Session), Line(settings), "sheet-end"]);

    /// <summary>A capture was made during a session: its name says when it was saved, in local time, and that is inside the session
    /// (a minute after its end still counts: a clip saved as the game closes).</summary>
    public static bool In(CouchCapture capture, GameSessionSummary session)
    {
        var from = DateTime.SpecifyKind(session.Start, DateTimeKind.Utc).ToLocalTime();
        return capture.At >= from && capture.At <= from.AddMinutes(session.Minutes + 1);
    }

    /// <summary>Whether a capture is of the game's page: made during the session at that place of the list the app was sent, or
    /// during any of the game's sessions (<see cref="AllSessions"/>).</summary>
    public static bool Of(CouchCapture capture, IReadOnlyList<GameSessionSummary> sessions, int which) =>
        which == AllSessions ? sessions.Any(s => In(capture, s)) : which >= 0 && which < Math.Min(sessions.Count, MaxSessions) && In(capture, sessions[which]);

    /// <summary>The game's own settings as its entry has them (null: it has none).</summary>
    public static SheetSettings Read(PerGameSettings? own, IReadOnlyList<string> gpus, SheetGrey grey)
    {
        var shown = gpus.Take(MaxGpus).ToList();
        return new(own?.FpsLimit ?? 0, own?.GpuProfile is { } g ? shown.IndexOf(g) : -1, own?.Hdr is { } h ? h ? 1 : 0 : -1, own?.Vibrance ?? -1, shown, grey)
            { Light = own?.LightBar is { } colour ? Array.IndexOf(CouchLight.Colors, colour) : -1 };
    }

    /// <summary>A setting's value one step down or up, staying at the ends: the FPS limit through <see cref="FpsSteps"/>, the GPU
    /// profile through its names (before the first: none of its own), HDR from none of its own to off to on, the vibrance by
    /// fives (before 0: none of its own), the light bar through its colours (before the first: none of its own).</summary>
    public static int Step(SheetSetting which, int now, bool up, int gpus) => which switch
    {
        SheetSetting.Fps => up ? FpsSteps.Where(f => f > now).DefaultIfEmpty(now).First() : FpsSteps.Where(f => f < now).DefaultIfEmpty(now).Last(),
        SheetSetting.Gpu => Math.Clamp(now + (up ? 1 : -1), -1, Math.Min(gpus, MaxGpus) - 1),
        SheetSetting.Hdr => Math.Clamp(now + (up ? 1 : -1), -1, 1),
        SheetSetting.Light => Math.Clamp(now + (up ? 1 : -1), -1, CouchLight.Colors.Length - 1),
        _ => up ? now < 0 ? 0 : Math.Min(100, now / 5 * 5 + 5) : now <= 0 ? -1 : (now - 1) / 5 * 5,
    };

    /// <summary>One press on a setting of the page: the config gets the value a step away. False, and nothing changed, when the
    /// setting is grey (<see cref="SheetSettings.IsGrey"/>: the game's program isn't known, anti-cheat compatibility holds the FPS
    /// limit off, this PC doesn't have it) or already at that end.</summary>
    public static bool Press(GovernorConfig config, string? program, SheetSettings now, SheetSetting which, bool up)
    {
        if (program is null || now.IsGrey(which)) return false;
        var next = Step(which, now.Of(which), up, now.Gpus.Count);
        if (next == now.Of(which)) return false;
        Set(config, program, which, next, now.Gpus);
        return true;
    }

    /// <summary>Keeps one setting in the game's entry, as the toolbox's Games page does: the entry is made when the game has none
    /// and removed when nothing is left in it, and everything else in it stays.</summary>
    public static void Set(GovernorConfig config, string program, SheetSetting which, int value, IReadOnlyList<string> gpus)
    {
        var auto = config.AutoGamemode;
        var own = auto.SettingsFor(program);
        if (own is null) (auto.PerGame ??= new()).Add(own = new PerGameSettings { Name = GameList.Key(program) });
        switch (which)
        {
            case SheetSetting.Fps: own.FpsLimit = value > 0 ? value : null; break;
            case SheetSetting.Gpu: own.GpuProfile = value >= 0 && value < gpus.Count ? gpus[value] : null; break;
            case SheetSetting.Hdr: own.Hdr = value < 0 ? null : value == 1; break;
            case SheetSetting.Light: own.LightBar = value >= 0 && value < CouchLight.Colors.Length ? CouchLight.Colors[value] : null; break;
            default: own.Vibrance = value < 0 ? null : value; break;
        }
        if (own.IsEmpty) auto.PerGame!.Remove(own);
        if (auto.PerGame is { Count: 0 }) auto.PerGame = null;
    }
}
