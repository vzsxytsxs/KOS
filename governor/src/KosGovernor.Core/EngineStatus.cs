using System.Globalization;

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
    /// <summary>The instant replay's state ("Off", "Recording (...)", "Unavailable: ..."); its process is KosReplay.exe, not this one.</summary>
    public string Replay { get; init; } = "Off";
    /// <summary>The quick panel's state ("Off", "On", "On, but another program has its key").</summary>
    public string Panel { get; init; } = "Off";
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
            Line("Process rules", $"{f.Rules} rule{(f.Rules == 1 ? "" : "s")} · {f.Profile}", true, EngineTask.Rules),
            new("Gamemode", !f.Gamemode ? f.AutoGamemode ? "Off · turns on when a game starts" : "Off"
                : f.GamemodeGame is { } game ? $"On · {game}" + (f.GameProfile is { } gp ? $" · its profile {gp}" : "") : "On · turned on by hand", f.Gamemode),
            Line("GPU fan curve", f.FanCurveRunning ? "Running" : "Off", f.FanCurveRunning, EngineTask.FanCurve),
            Line("GPU gamemode profile", f.GpuProfileApplied ? "Applied" : f.GpuProfileChosen ? "Waiting for gamemode" : "None chosen",
                f.GpuProfileApplied, EngineTask.GpuProfile),
            Line("Peripherals", Peripherals(f), f.Batteries > 0 || f.PeripheralProfiles > 0, EngineTask.Peripherals),
            new("Timer resolution", f.TimerHeld is { } t ? (t / 10000.0).ToString("0.###", CultureInfo.InvariantCulture) + " ms held" : "Off", f.TimerHeld is not null),
            Line("RTSS overlay", f.Overlay ? "Showing" : "Off", f.Overlay, EngineTask.Rtss),
            new("Killswitch", !f.Killswitch ? "Off" : f.KillswitchBlocksLan ? "On · every connection cut, local network too" : "On · the internet is cut", f.Killswitch),
            Line("KOS Firewall", Firewall(f), f.FirewallOn && f.FirewallFilters > 0, EngineTask.Firewall),
            Line("KOS Equalizer", Equalizer(f), f.EqualizerGamemode > 0 && !f.EqualizerBypassed, EngineTask.Equalizer),
            Line("Taskbar style", f.TransparentTaskbar ?? "Off", f.TransparentTaskbar is not null, EngineTask.Shell),
            Line("Phone API", !f.PhoneApi ? "Off" : f.PhoneClients == 0 ? "On · no phone connected" : $"On · {f.PhoneClients} phone{(f.PhoneClients == 1 ? "" : "s")} connected",
                f.PhoneApi, EngineTask.Phone),
            Line("Game library", f.LibraryGames == 0 ? "No games found" : $"{f.LibraryGames} game{(f.LibraryGames == 1 ? "" : "s")} · read again when a launcher's files change",
                f.LibraryGames > 0, EngineTask.Library),
            new("Instant replay", f.Replay.StartsWith("Recording", StringComparison.Ordinal) ? f.Replay + " · its own process, KosReplay.exe" : f.Replay,
                f.Replay.StartsWith("Recording", StringComparison.Ordinal)),
            new("Quick panel", f.Panel == "On" ? "On · its window waits hidden until its key" : f.Panel, f.Panel == "On"),
            Line("Tray and this window", "Open", true, EngineTask.Tray),
        };
        // What no task accounts for: the runtime, the configuration in memory, threads waiting.
        var measured = lines.Where(l => l.CpuPercent is not null).ToList();
        lines.Add(new("Everything else", "Runtime and idle threads", true,
            Math.Max(0, s.CpuPercent - measured.Sum(l => l.CpuPercent!.Value)), Math.Max(0, s.PrivateBytes - measured.Sum(l => l.Bytes!.Value))));
        return new(s.CpuPercent, s.PrivateBytes, lines);
    }

    /// <summary>The filtering itself runs in Windows; the engine's share is the popups and the count.</summary>
    static string Firewall(EngineFacts f) => !f.FirewallOn ? "Off"
        : f.FirewallFilters == 0 ? "On, but no filters in place: open KOS Firewall"
        : $"{f.FirewallFilters} filters · {f.FirewallBlocked} blocked{(f.FirewallPopups ? "" : " · no popups")}";

    /// <summary>The sound is processed in the audio engine; the engine's share is switching profiles at gamemode.</summary>
    static string Equalizer(EngineFacts f) => f.EqualizerDevices == 0 ? "Off"
        : $"{f.EqualizerDevices} device{(f.EqualizerDevices == 1 ? "" : "s")}"
          + (f.EqualizerBypassed ? " · switched off: flat" : f.EqualizerGamemode == 0 ? " · no gamemode profile" : f.Gamemode ? " · gamemode profile playing" : " · gamemode profile waiting");

    static string Peripherals(EngineFacts f)
    {
        var parts = new List<string>();
        if (f.Batteries > 0) parts.Add($"{f.Batteries} batter{(f.Batteries == 1 ? "y" : "ies")}");
        if (f.PeripheralProfiles > 0)
            parts.Add($"gamemode profile {(f.PeripheralProfilesApplied ? "applied" : "waiting")} ({f.PeripheralProfiles} device{(f.PeripheralProfiles == 1 ? "" : "s")})");
        return parts.Count == 0 ? "Nothing to do" : string.Join(" · ", parts);
    }

    /// <summary>Two decimals: an idle task uses hundredths of a percent, and less than that still isn't nothing.</summary>
    public static string Cpu(double percent) => percent <= 0 ? "0 %" : percent < 0.005 ? "< 0.01 %" : percent.ToString("0.00", CultureInfo.InvariantCulture) + " %";

    public static string Memory(long bytes, bool estimate) => (estimate ? "≈ " : "") + (bytes < 1024 * 1024
        ? (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB" : (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB");
}
