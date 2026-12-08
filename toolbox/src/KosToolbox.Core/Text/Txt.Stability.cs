using KosToolbox.Core.SystemInfo;

namespace KosToolbox.Core.Text;

/// <summary>Texts for Hardware › Stability.</summary>
public static partial class Txt
{
    public static string PageStability => L("Stability", "Stability");
    public static string PageStabilitySubtitle => L("Blue screens, unexpected restarts, display driver resets and hardware errors, from the System log.", "Blue screens, unexpected restarts, display driver resets and hardware errors, from the System log.");
    public static string StabilityNote => L("Check here after changing an overclock, an undervolt or memory timings. The KOS cleanup's \"Clear event logs\" erases this history, and its crash dump cleanup deletes the dumps.", "Check here after changing an overclock, an undervolt or memory timings. The KOS cleanup's \"Clear event logs\" erases this history, and its crash dump cleanup deletes the dumps.");
    public static string StabilityEvents => L("History", "History");
    public static string StabilityNone => L("Nothing in the System log: no crashes, driver resets or hardware errors recorded.", "Nothing in the System log: no crashes, driver resets or hardware errors recorded.");
    public static string StabilityDumps => L("Crash dumps", "Crash dumps");
    public static string StabilityOpenDumps => L("Open folder", "Open folder");
    public static string StabilityNoDumps => L("No crash dumps.", "No crash dumps.");
    public static string StabilityDumpsOff => L("No crash dumps: Windows can't write one while the page file is off or too small (\"No crash dump written\" above).", "No crash dumps: Windows can't write one while the page file is off or too small (\"No crash dump written\" above).");
    public static string StabilityDumpsNeedAdmin => L("Listing the crash dumps needs the toolbox running as administrator.", "Listing the crash dumps needs the toolbox running as administrator.");
    public static string ColTime => L("Time", "Time");
    public static string ColEvent => L("Event", "Event");
    public static string ColDetails => L("Details", "Details");
    public static string StabilitySessions => L("Gamemode sessions", "Gamemode sessions");
    public static string StabilitySessionsNote => L("KOS Engine records each gamemode session: CPU, memory and GPU load, clocks and limits, and what interfered (busy programs, the game losing focus, devices and network links dropping, driver resets).", "KOS Engine records each gamemode session: CPU, memory and GPU load, clocks and limits, and what interfered (busy programs, the game losing focus, devices and network links dropping, driver resets).");
    public static string StabilityNoSessions => L("No sessions yet: turn gamemode on in KOS Governor, play, and turn it off.", "No sessions yet: turn gamemode on in KOS Governor, play, and turn it off.");

    // layout system: tiles and grouped history
    public static string StabilityTileRestarts => L("Unexpected restarts · 30 days", "Unexpected restarts · 30 days");
    public static string StabilityTileBlueScreens => L("Blue screens", "Blue screens");
    public static string StabilityTileDriverResets => L("Display driver resets", "Display driver resets");
    public static string StabilityTileHardware => L("Hardware errors (WHEA)", "Hardware errors (WHEA)");
    public static string StabilityTileDumps => L("Crash dumps", "Crash dumps");
    public static string StabilityDumpsOffShort => L("Page file off: a crash leaves no dump", "Page file off: a crash leaves no dump");
    public static string StabilityAfterOverclock => L("Check here after an overclock or undervolt", "Check here after an overclock or undervolt");
    public static string StabilityOff => L("Off", "Off");
    public static string StabilityLast30 => L("last 30 days", "last 30 days");
    public static string StabilityTimes(int n) => L($"{n}×", $"{n}×");
    public static string StabilityRange(DateTime first, DateTime last) =>
        first.Date == last.Date ? $"{last:MMM d}, {last.ToShortTimeString()}" : $"{first:MMM d} → {last:MMM d}";
    public static string StabilityDumpsCount(int n) => n == 0 ? "None" : n.ToString();

    public static string StabilitySessionLabel(DateTime start, DateTime end, string? game)
    {
        var t = end - start;
        var length = t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min" : $"{Math.Max(0, (int)t.TotalSeconds)} s";
        return $"{start:g} · {length}{(game is null ? "" : $" · {game}")}";
    }

    /// <summary>Counts of the last 30 days by kind; empty = nothing.</summary>
    public static string StabilitySummary(IReadOnlyDictionary<StabilityKind, int> recent) =>
        StabilityCounts(recent) is { Length: > 0 } text ? $"Last 30 days: {text}." : "Nothing in the last 30 days.";

    public static string StabilityCounts(IReadOnlyDictionary<StabilityKind, int> recent)
    {
        string? Part(StabilityKind k, string one, string many) => recent.TryGetValue(k, out var n) && n > 0 ? $"{n} {(n == 1 ? one : many)}" : null;
        return string.Join(", ", new[]
        {
            Part(StabilityKind.BlueScreen, "blue screen", "blue screens"), Part(StabilityKind.UnexpectedRestart, "unexpected restart", "unexpected restarts"),
            Part(StabilityKind.DriverReset, "display driver reset", "display driver resets"), Part(StabilityKind.HardwareError, "hardware error", "hardware errors"),
        }.Where(p => p is not null));
    }
}
