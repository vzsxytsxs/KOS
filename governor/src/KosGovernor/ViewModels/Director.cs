using System.Windows.Input;
using KosGovernor.Core;

namespace KosGovernor.ViewModels;

/// <summary>One processor on the Director page: its number, role (Game, Own, Free, Avoided, Other), what runs there and how busy.</summary>
public sealed record DirectorCoreTile(string Label, string Role, string Detail, double Busy, string Kind)
{
    public string BusyText => Busy > 0 ? $"{Busy:P0}" : "";
}

public sealed record DirectorThreadRow(string Tid, string Name, string Cpu, string Switches, string Decision, bool LeftAlone);
public sealed record DirectorEventRow(string Time, string Text);

/// <summary>
/// The Director page (and the Processes column): what KOS Engine's thread director is doing, from the snapshot it publishes
/// (<see cref="DirectorChannel"/>, read only). Without a game: "Waiting for a game" and what it will do.
/// </summary>
public sealed class DirectorViewModel : ObservableObject
{
    /// <summary>Where the snapshot comes from: the engine's file; the probe sets made-up data (KOS_PROBE_DIRECTOR=sample).</summary>
    static readonly DirectorChannel.Reader Channel = new();
    public static Func<DirectorSnapshot?> Source { get; set; } = () => Channel.Read();

    DirectorSnapshot? _s;

    public DirectorViewModel(Action? openGamemode = null) => OpenGamemodeCommand = new RelayCommand(() => openGamemode?.Invoke());

    public ICommand OpenGamemodeCommand { get; }
    public DirectorSnapshot? Snapshot => _s;
    public bool Active => _s?.Active == true;
    public bool Waiting => !Active;

    public string Title => Active ? Txt.GcDirTitle(Pretty(_s!.Game)) : Txt.GcDirWaiting;
    public string Subtitle => Active ? Txt.GcDirSubtitle(_s!.Game, _s.Pid, Since(_s.At - _s.Since)) : "";
    public string Summary => Active
        ? Txt.GcDirSummary(_s!.GameCores, _s.Widened, OwnCount, $"{_s.Load:P0}")
        : Txt.GcDirIdleSummary;
    public double Load => _s?.Load ?? 0;
    public string WidenText => _s is null ? "" : _s.Widened
        ? Txt.GcDirNarrows($"{_s.NarrowAt:P0}", $"{_s.NarrowSeconds:0}", $"{_s.CoolSeconds:0}")
        : Txt.GcDirWidens($"{_s.WidenAt:P0}", $"{_s.WidenSeconds:0}", $"{_s.HotSeconds:0}");
    /// <summary>Director › Settings, "How it decides": when the game gets the other cores too and when it loses them, with the engine's own numbers (a new snapshot holds them).</summary>
    public static string HowWide => HowWideText(new DirectorSnapshot());
    internal static string HowWideText(DirectorSnapshot s) => Txt.GvDirHowWideText($"{s.WidenAt:P0}", $"{s.WidenSeconds:0}", $"{s.NarrowAt:P0}", $"{s.NarrowSeconds:0}");
    public IReadOnlyList<DirectorCoreTile> Cores => _s?.Active != true ? [] : _s.Cores.Select(Tile).ToList();
    public IReadOnlyList<DirectorThreadRow> Threads => _s?.Active != true ? [] : _s.Threads.Select(t => new DirectorThreadRow(t.Tid.ToString(), t.Name ?? Txt.GcDirNoName,
        $"{t.Busy:P0}", t.Switches is { } x ? x.ToString("N0") : "—", t.Decision, LeftAlone(t.Decision))).ToList();
    /// <summary>The engine writes the decision in its own language, which may differ from this window's.</summary>
    static bool LeftAlone(string decision) => LeftAlonePrefixes.Any(p => decision.StartsWith(p, StringComparison.Ordinal));
    /// <summary>The "Left alone: " start of Txt.EngDirLeftAlone in both languages, from the text itself.</summary>
    static readonly string[] LeftAlonePrefixes = [Prefix(false), Prefix(true)];
    static string Prefix(bool portuguese) { using (KosToolbox.Core.Text.UiLanguage.Use(portuguese)) return Txt.EngDirLeftAlone(""); }
    public IReadOnlyList<DirectorEventRow> History => _s?.History.Select(e => new DirectorEventRow(e.Time.ToString("T"), e.Text)).ToList() ?? [];
    public string MovedText => _s is { Moved.Count: > 0 } s ? Txt.EngDirPrograms(s.Moved.Count, string.Join(", ", s.Moved)) : Txt.GcNone;
    public string LoweredText => _s is { } s && (s.Lowered.Count > 0 || s.LoweredThreads > 0)
        ? $"{string.Join(", ", s.Lowered)}{(s.LoweredThreads > 0 ? Txt.GcDirTimeCriticalThreads(s.LoweredThreads) : "")}" : Txt.GcNone;
    public string AvoidedText => _s?.Cores.Where(c => c.Role == "Avoided").Select(c => $"CPU {c.Cpu}: {c.Reason}").DefaultIfEmpty("").Aggregate((a, b) => a.Length == 0 ? b : $"{a} · {b}") ?? "";
    /// <summary>The sidebar's count: the game's name while directing, else "idle".</summary>
    public string SideText => Active ? Pretty(_s!.Game) : Txt.GcDirIdle;
    int OwnCount => _s?.Cores.Count(c => c.Role == "Own") ?? 0;

    /// <summary>The Processes column: what the director did to that process.</summary>
    public string ColumnFor(int pid, string name) => _s?.ColumnFor(pid, name) ?? "";

    /// <summary>The game process's panel: which threads have a core of their own.</summary>
    public string OwnCoresFor(int pid) => _s?.OwnCoresFor(pid) ?? "";

    /// <summary>Whether that process is the game being directed (the panel's Director block).</summary>
    public bool IsGame(int pid) => _s is { Active: true } s && s.Pid == pid;

    public void Update(DirectorSnapshot? s)
    {
        _s = s;
        foreach (var n in new[] { nameof(Snapshot), nameof(Active), nameof(Waiting), nameof(Title), nameof(Subtitle), nameof(Summary), nameof(Load), nameof(WidenText),
                     nameof(Cores), nameof(Threads), nameof(History), nameof(MovedText), nameof(LoweredText), nameof(AvoidedText), nameof(SideText) })
            Raise(n);
    }

    static DirectorCoreTile Tile(DirectorCore c) => c.Role switch
    {
        "Own" => new($"CPU {c.Cpu}", Txt.GcDirOwnTile(c.Tid), c.Thread ?? "", c.Busy, "Own"),
        "Free" => new($"CPU {c.Cpu}", Txt.GcDirFreeTile, "", 0, "Free"),
        "Avoided" => new($"CPU {c.Cpu}", Txt.GcDirAvoidedTile, c.Reason ?? "", 0, "Avoided"),
        "Game" => new($"CPU {c.Cpu}", Txt.GcGame, "", 0, "Game"),
        _ => new($"CPU {c.Cpu}", Txt.GcDirOtherTile, "", 0, "Other"),
    };

    static string Pretty(string exe) => exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4] : exe;
    static string Since(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min" : $"{Math.Max(0, (int)t.TotalSeconds)} s";
}
