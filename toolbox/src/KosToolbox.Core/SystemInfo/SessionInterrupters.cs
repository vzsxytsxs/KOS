namespace KosToolbox.Core.SystemInfo;

/// <summary>What a program that took the processor from a game is; it decides what may be done to it (<see cref="Interrupter.MaySuspend"/>).</summary>
public enum InterrupterKind { Program, Windows, Service, AntiCheat, Launcher, Overlay, VoiceOrRecording, Peripheral, Kos, Unknown, Accessibility, Security, Shared }

/// <summary>A program that ran in place of the game's busiest threads while they still had work.</summary>
public sealed class Interrupter
{
    /// <summary>The program's file (backup.exe), as a rule names it.</summary>
    public string Exe { get; set; } = "";
    /// <summary>Its own description (Contoso Backup); empty when it has none.</summary>
    public string Title { get; set; } = "";
    public InterrupterKind Kind { get; set; }
    public double Ms { get; set; }
    public int Times { get; set; }

    /// <summary>Only an ordinary program may stop for a game. One that isn't known for sure isn't one.</summary>
    public static bool MaySuspend(InterrupterKind kind) => kind == InterrupterKind.Program;
    /// <summary>Launchers and overlays still work in efficiency mode; voice, mouse apps, Windows and anti-cheats are left alone.</summary>
    public static bool MayThrottle(InterrupterKind kind) => kind is InterrupterKind.Program or InterrupterKind.Launcher or InterrupterKind.Overlay;
}

/// <summary>Who interrupted the game, from a few short looks during the session.</summary>
public sealed class SessionInterrupters
{
    public int Samples { get; set; }
    /// <summary>How long the looks were, together: the amounts are shown per second of it.</summary>
    public double Seconds { get; set; }
    /// <summary>The ones that took the most, most first.</summary>
    public List<Interrupter> List { get; set; } = new();
}
