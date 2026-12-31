using System.Globalization;
using KosToolbox.Core.Text;

namespace KosGovernor.Core;

/// <summary>One line of the status window. CPU and memory are null where the line has no work of its own to measure.</summary>
public sealed record StatusLine(string Name, string State, bool Active, double? CpuPercent = null, long? Bytes = null, bool Estimate = true);

/// <summary>What the status window shows: the engine's totals, then one line per task.</summary>
public sealed record StatusView(double CpuPercent, long PrivateBytes, IReadOnlyList<StatusLine> Lines);

/// <summary>What the engine knows about its tasks right now, as plain values (read only while the status window is open).</summary>
public sealed record EngineFacts
{
    public string Profile { get; init; } = "";
    public int Rules { get; init; }
    public bool Gamemode { get; init; }
    /// <summary>The game that turned gamemode on; null = by hand.</summary>
    public string? GamemodeGame { get; init; }
    /// <summary>The profile of the game that turned gamemode on with settings of its own; null = the active profile.</summary>
    public string? GameProfile { get; init; }
    public bool AutoGamemode { get; init; }
    public bool FanCurveRunning { get; init; }
    /// <summary>A gamemode GPU profile is chosen / is applied now.</summary>
    public bool GpuProfileChosen { get; init; }
    public bool GpuProfileApplied { get; init; }
    public int Batteries { get; init; }
    /// <summary>Devices with a gamemode profile (DPI, polling rate, lighting) / the profile is applied now.</summary>
    public int PeripheralProfiles { get; init; }
    public bool PeripheralProfilesApplied { get; init; }
    /// <summary>The timer resolution held, in 100 ns units; null = none.</summary>
    public uint? TimerHeld { get; init; }
    public bool Overlay { get; init; }
    /// <summary>KOS Firewall is on; its filters in the filter engine; connections they blocked since the engine started; popups on.</summary>
    public bool FirewallOn { get; init; }
    public int FirewallFilters { get; init; }
    public int FirewallBlocked { get; init; }
    public bool FirewallPopups { get; init; }
    /// <summary>Devices KOS Equalizer is on for / of them, those with a gamemode profile.</summary>
    public int EqualizerDevices { get; init; }
    public int EqualizerGamemode { get; init; }
    /// <summary>KOS Equalizer's master switch is off: every device plays flat.</summary>
    public bool EqualizerBypassed { get; init; }
    /// <summary>The killswitch has the network cut (and whether the local network too).</summary>
    public bool Killswitch { get; init; }
    public bool KillswitchBlocksLan { get; init; }
    /// <summary>KOS Shell's transparent taskbar: off, or what it's doing.</summary>
    public string? TransparentTaskbar { get; init; }
    /// <summary>The phone API is on, and the phones connected to it now.</summary>
    public bool PhoneApi { get; init; }
    public int PhoneClients { get; init; }
    /// <summary>Games in the library cache (games.json).</summary>
    public int LibraryGames { get; init; }
    /// <summary>The instant file search's index: null = off, else what it holds or that it still reads the drives.</summary>
    public string? FileIndex { get; init; }
    /// <summary>The instant replay's state ("Off", "Recording (...)", "Unavailable: ..."); its process is KosReplay.exe, not this one.</summary>
    public string Replay { get; init; } = Txt.Off;
    /// <summary>The instant replay records now (its state then says with what).</summary>
    public bool ReplayRecording { get; init; }
    /// <summary>The quick panel's state ("Off", "On", "On, but another program has its key").</summary>
    public string Panel { get; init; } = Txt.Off;
    /// <summary>The quick panel is on and has its key.</summary>
    public bool PanelOn { get; init; }
    /// <summary>The taskbar widget's state as BarHost gives it (off, on, starting, waiting for the desktop, or why it gave up); its process is KosBar.exe.</summary>
    public string Bar { get; init; } = Txt.Off;
    /// <summary>Couch mode's state as CouchHost gives it (off, on, starting, or why it gave up); its process is KosCouch.exe.</summary>
    public string Couch { get; init; } = Txt.Off;
}

public static class EngineStatus
{
    public static StatusView Build(EngineFacts f, TaskMeter.Sample s)
    {
        // The estimates count memory a task took and gave back: together they never get more than the process holds above its base
        long room = Math.Max(0, s.PrivateBytes - s.BaseBytes), claimed = s.Tasks.Sum(t => t.Bytes);
        var scale = claimed > room && claimed > 0 ? (double)room / claimed : 1;
        TaskMeter.Usage U(EngineTask t) => s.Tasks[(int)t];
        StatusLine Line(string name, string state, bool active, EngineTask t) => new(name, state, active, U(t).CpuPercent, (long)(U(t).Bytes * scale));
        var lines = new List<StatusLine>
        {
            Line(Txt.EngStProcessRules, Txt.EngStRules(f.Rules, f.Profile), true, EngineTask.Rules),
            new("Gamemode", !f.Gamemode ? f.AutoGamemode ? Txt.EngStGamemodeAutoOff : Txt.Off
                : f.GamemodeGame is { } game ? Txt.EngStGamemodeGame(game, f.GameProfile) : Txt.EngStGamemodeByHand, f.Gamemode),
            Line(Txt.EngStFanCurve, f.FanCurveRunning ? Txt.Running : Txt.Off, f.FanCurveRunning, EngineTask.FanCurve),
            Line(Txt.EngStGpuProfile, f.GpuProfileApplied ? Txt.EngStApplied : f.GpuProfileChosen ? Txt.EngStWaitingGamemode : Txt.EngStNoneChosen,
                f.GpuProfileApplied, EngineTask.GpuProfile),
            Line(Txt.PagePeripherals, Peripherals(f), f.Batteries > 0 || f.PeripheralProfiles > 0, EngineTask.Peripherals),
            new(Txt.EngStTimer, f.TimerHeld is { } t ? Txt.EngStTimerHeld((t / 10000.0).ToString("0.###", CultureInfo.InvariantCulture)) : Txt.Off, f.TimerHeld is not null),
            Line(Txt.EngStRtss, f.Overlay ? Txt.EngStShowing : Txt.Off, f.Overlay, EngineTask.Rtss),
            new(Txt.EngKillswitch, !f.Killswitch ? Txt.Off : f.KillswitchBlocksLan ? Txt.EngStKillswitchLan : Txt.EngStKillswitchInternet, f.Killswitch),
            Line("KOS Firewall", Firewall(f), f.FirewallOn && f.FirewallFilters > 0, EngineTask.Firewall),
            Line("KOS Equalizer", Equalizer(f), f.EqualizerGamemode > 0 && !f.EqualizerBypassed, EngineTask.Equalizer),
            Line(Txt.EngTaskbarStyle, f.TransparentTaskbar ?? Txt.Off, f.TransparentTaskbar is not null, EngineTask.Shell),
            Line(Txt.PhoneApiTitle, !f.PhoneApi ? Txt.Off : f.PhoneClients == 0 ? Txt.EngStNoPhone : Txt.EngStPhones(f.PhoneClients),
                f.PhoneApi, EngineTask.Phone),
            Line(Txt.EngStLibrary, f.LibraryGames == 0 ? Txt.EngStNoGames : Txt.EngStGames(f.LibraryGames),
                f.LibraryGames > 0, EngineTask.Library),
            Line(Txt.EngStSearch, f.FileIndex ?? Txt.Off, f.FileIndex is not null, EngineTask.Search),
            new(Txt.GameReplayLabel, f.ReplayRecording ? f.Replay + Txt.EngStReplayOwnProcess : f.Replay, f.ReplayRecording),
            new(Txt.PanelNoticeTitle, f.PanelOn ? Txt.EngStPanelOn : f.Panel, f.PanelOn),
            new(Txt.BarTitle, f.Bar, f.Bar == Txt.On), // its process is KosBar.exe
            new(Txt.CouchTitle, f.Couch, f.Couch.StartsWith(Txt.On, StringComparison.Ordinal)), // its process is KosCouch.exe
            Line(Txt.EngStTray, Txt.EngStOpen, true, EngineTask.Tray),
        };
        // What no task accounts for: the runtime, the configuration in memory, threads waiting.
        var measured = lines.Where(l => l.CpuPercent is not null).ToList();
        lines.Add(new(Txt.EngStElse, Txt.EngStRuntime, true,
            Math.Max(0, s.CpuPercent - measured.Sum(l => l.CpuPercent!.Value)), Math.Max(0, s.PrivateBytes - measured.Sum(l => l.Bytes!.Value))));
        return new(s.CpuPercent, s.PrivateBytes, lines);
    }

    /// <summary>The filtering itself runs in Windows; the engine's share is the popups and the count.</summary>
    static string Firewall(EngineFacts f) => !f.FirewallOn ? Txt.Off
        : f.FirewallFilters == 0 ? Txt.EngStFirewallNoFilters
        : Txt.EngStFirewall(f.FirewallFilters, f.FirewallBlocked, f.FirewallPopups);

    /// <summary>The sound is processed in the audio engine; the engine's share is switching profiles at gamemode.</summary>
    static string Equalizer(EngineFacts f) => f.EqualizerDevices == 0 ? Txt.Off
        : Txt.EngStDevices(f.EqualizerDevices)
          + (f.EqualizerBypassed ? Txt.EngStEqBypassed : f.EqualizerGamemode == 0 ? Txt.EngStEqNoProfile : f.Gamemode ? Txt.EngStEqPlaying : Txt.EngStEqWaiting);

    static string Peripherals(EngineFacts f)
    {
        var parts = new List<string>();
        if (f.Batteries > 0) parts.Add(Txt.EngStBatteries(f.Batteries));
        if (f.PeripheralProfiles > 0) parts.Add(Txt.EngStPeripheralProfile(f.PeripheralProfilesApplied, f.PeripheralProfiles));
        return parts.Count == 0 ? Txt.EngStNothing : string.Join(" · ", parts);
    }

    /// <summary>Two decimals: an idle task uses hundredths of a percent, and less than that still isn't nothing.</summary>
    public static string Cpu(double percent) => percent <= 0 ? "0 %" : percent < 0.005 ? "< 0.01 %" : percent.ToString("0.00", CultureInfo.InvariantCulture) + " %";

    public static string Memory(long bytes, bool estimate) => (estimate ? "≈ " : "") + (bytes < 1024 * 1024
        ? (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB" : (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB");
}
