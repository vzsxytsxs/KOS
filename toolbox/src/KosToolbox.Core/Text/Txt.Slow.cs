using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Diagnose › Slow.</summary>
public static partial class Txt
{
    public static string PageSlow => L("What's slow", "What's slow");
    public static string PageSlowSubtitle => L("Why the PC feels slow right now, from what Windows already records. Nothing is changed.", "Why the PC feels slow right now, from what Windows already records. Nothing is changed.");
    public static string SlowVerdictNothing => L("Nothing stands out right now: no window is frozen, the disks answer quickly and there is free memory.", "Nothing stands out right now: no window is frozen, the disks answer quickly and there is free memory.");
    public static string SlowNow => L("Now", "Now");
    public static string SlowSampling => L("Sampling for 3 seconds…", "Sampling for 3 seconds…");
    public static string SlowHungNone => L("No window is marked as not responding.", "No window is marked as not responding.");
    public static string SlowDisksNoCounters => L("The disk counters (PhysicalDisk) aren't available, so disk speed can't be read.", "The disk counters (PhysicalDisk) aren't available, so disk speed can't be read.");
    public static string SlowRecentHangs => L("Programs that stopped responding (30 days)", "Programs that stopped responding (30 days)");
    public static string SlowHangsNone => L("No program stopped responding in the last 30 days (Application log, Application Hang).", "No program stopped responding in the last 30 days (Application log, Application Hang).");
    public static string SlowSinceBoot => L("Since boot", "Since boot");
    public static string SlowStartupNone => L("None of the sign-in programs (Run keys and Startup folders) is running in this session, or they started more than 15 minutes after boot.", "None of the sign-in programs (Run keys and Startup folders) is running in this session, or they started more than 15 minutes after boot.");
    public static string SlowStartupNote => L("When each sign-in program started, counted from boot: not how much it slowed the boot. A program that starts late was waiting for something, or for the programs before it.", "When each sign-in program started, counted from boot: not how much it slowed the boot. A program that starts late was waiting for something, or for the programs before it.");
    public static string SlowBootLogEmpty => L("Windows' own boot-timing log is empty here because the diagnostic services are off, so how long each program delayed the boot isn't known.", "Windows' own boot-timing log is empty here because the diagnostic services are off, so how long each program delayed the boot isn't known.");
    public static string SlowMore => L("Drivers holding the processor (DPC/ISR) are measured on Latency; crashes and driver resets are on Stability.", "Drivers holding the processor (DPC/ISR) are measured on Latency; crashes and driver resets are on Stability.");
    public static string SlowOpenLatency => L("Open Latency", "Open Latency");
    public static string SlowOpenStability => L("Open Stability", "Open Stability");
    public static string SlowFine => L("fine", "fine");
    public static string SlowSlow => L("slow", "slow");
    public static string SlowVerySlow => L("very slow", "very slow");
    public static string SlowIdle => L("idle", "idle");

    public static string SlowVerdictHung(IEnumerable<string> programs) => L($"Not responding now: {string.Join(", ", programs)}.", $"Not responding now: {string.Join(", ", programs)}.");
    public static string SlowVerdictDisk(string disk, double ms) => L($"The disk answers slowly: {ms:N0} ms per request ({disk}).", $"The disk answers slowly: {ms:N0} ms per request ({disk}).");
    public static string SlowVerdictMemory(double commitPercent, double availableMb) => L($"Memory is nearly full: {commitPercent:N0} % committed, {availableMb:N0} MB free, so Windows moves memory to the page file.", $"Memory is nearly full: {commitPercent:N0} % committed, {availableMb:N0} MB free, so Windows moves memory to the page file.");
    public static string SlowVerdictHangs(string program, int count) => L($"{program} stopped responding {count} times in the last 30 days.", $"{program} stopped responding {count} times in the last 30 days.");

    // layout system: tiles, banner, short lines (the full text goes in the (i) tooltip)
    public static string SlowTileMemory => L("Memory", "Memory");
    public static string SlowSampleAgain => L("Sample again", "Sample again");
    public static string SlowAboutSinceBoot => L("About these times", "About these times");
    public static string SlowStartupNoneShort => L("No sign-in program is still running from this boot.", "No sign-in program is still running from this boot.");
    public static string SlowTileDiskValue(DiskSample d) => d.Speed == DiskSpeed.Idle ? SlowIdle : $"{d.LatencyMs:N1} ms";
    public static string SlowTileDiskDetail(DiskSample d) => d.Speed == DiskSpeed.Idle ? $"{d.TransfersPerSecond:N0} requests/s"
        : $"{d.BusyPercent:N0} % busy · queue {d.Queue:N1} · {d.TransfersPerSecond:N0} req/s";
    public static string SlowTileMemoryValue(MemorySample m) => L($"{m.CommitPercent:N0} %", $"{m.CommitPercent:N0} %");
    public static string SlowTileMemoryDetail(MemorySample m) => L($"committed · {m.AvailableMb:N0} MB free", $"committed · {m.AvailableMb:N0} MB free");
    public static string SlowSampledAt(DateTime at) => L($"3 s sample · {at:t}", $"3 s sample · {at:t}");

    public static string SlowDiskName(string number, string? letters) => letters is null ? $"Disk {number}" : $"Disk {number} ({letters})";
    public static string SlowDiskSpeed(DiskSpeed s) => s switch { DiskSpeed.VerySlow => SlowVerySlow, DiskSpeed.Slow => SlowSlow, DiskSpeed.Idle => SlowIdle, _ => SlowFine };
    public static string SlowDiskDetail(DiskSample d) => L($"{d.LatencyMs:N1} ms per request · queue {d.Queue:N1} · {d.BusyPercent:N0} % busy · {d.TransfersPerSecond:N0} requests/s", $"{d.LatencyMs:N1} ms per request · queue {d.Queue:N1} · {d.BusyPercent:N0} % busy · {d.TransfersPerSecond:N0} requests/s");
    public static string SlowMemory(MemorySample m) => L($"Memory: {m.CommitPercent:N0} % committed (of RAM plus page file) · {m.AvailableMb:N0} MB of {m.TotalMb:N0} MB free", $"Memory: {m.CommitPercent:N0} % committed (of RAM plus page file) · {m.AvailableMb:N0} MB of {m.TotalMb:N0} MB free");
    public static string SlowHangCount(int count, string? path) => L($"{count} time{(count == 1 ? "" : "s")}{(path is null ? "" : $" · {path}")}", $"{count} time{(count == 1 ? "" : "s")}{(path is null ? "" : $" · {path}")}");
    public static string SlowBoot(DateTime boot, TimeSpan uptime, bool? fastStartup) =>
        $"Last boot {boot:g} · up for {(uptime.TotalDays >= 1 ? $"{(int)uptime.TotalDays} d {uptime.Hours} h" : $"{(int)uptime.TotalHours} h {uptime.Minutes} min")}" +
        $" · Fast Startup {fastStartup switch { true => "on (a shutdown doesn't restart Windows; boot is the last restart)", false => "off", null => "not set (on by default)" }}";
    public static string SlowAfterBoot(double seconds) => L($"+{seconds:N0} s", $"+{seconds:N0} s");
    public static string SlowStartupRefused(int count) => L($"{count} process{(count == 1 ? "" : "es")} didn't give their start time (running as administrator or another user).", $"{count} process{(count == 1 ? "" : "es")} didn't give their start time (running as administrator or another user).");
}
