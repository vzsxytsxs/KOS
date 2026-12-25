namespace KosGovernor.Core;

/// <summary>
/// What KOS Governor skips while anti-cheat compatibility is on (<c>KosToolbox.Core.SystemInfo.AntiCheatCompat</c>; docs/anticheat.md): its RTSS control
/// (starting RTSS, the on-screen display, the frame limits and the limiter mode), the thread director (cores of their own for the game's threads, moving other
/// programs off the game's cores, lowering other programs' priorities) and gamemode's memory clean. The engine acts on <see cref="Effective"/> instead of the
/// profile's own settings, so each feature is switched at the place that already decides it. Nothing is removed from the profile: with the switch off the settings
/// work again. Rules that only set a game's own priority and CPU sets, and the other gamemode changes, are not touched.
/// </summary>
public static class AntiCheatPolicy
{
    /// <summary>The settings the engine acts on: <paramref name="s"/> itself with the switch off, else a copy without what the switch skips (<paramref name="s"/> is not changed).</summary>
    public static GamemodeSystemSettings Effective(GamemodeSystemSettings s, bool compat)
    {
        if (!compat) return s;
        var e = s.Copy();
        (e.RtssKeepRunning, e.RtssOsd, e.RtssFrameLimit, e.RtssLimiterMode) = (false, false, 0, RtssLimiterMode.Own);
        e.RtssGameLimits = new();
        (e.ThreadDirector, e.CleanMemory) = (false, false);
        return e;
    }

    /// <summary>What the switch skips among what <paramref name="s"/> turns on (empty when none of it is on), for the log.</summary>
    public static IReadOnlyList<string> Skipped(GamemodeSystemSettings s)
    {
        var skipped = new List<string>();
        if (s.RtssKeepRunning || s.RtssOsd || s.RtssFrameLimit > 0 || s.RtssGameLimits.Count > 0 || s.RtssLimiterMode != RtssLimiterMode.Own) skipped.Add("RTSS control");
        if (s.ThreadDirector) skipped.Add("thread director");
        if (s.CleanMemory) skipped.Add("memory clean");
        return skipped;
    }

    /// <summary>The line the engine logs when the switch is on (once per change of what it skips).</summary>
    public static string LogLine(IReadOnlyList<string> skipped, string? why = null) =>
        "Anti-cheat compatibility is on" + (why is null ? ": " : $" (automatic: {why}): ") + (skipped.Count == 0 ? "nothing in this profile needs skipping" : "skipping " + string.Join(", ", skipped))
        + ". Rules that only set a program's own priority or CPU sets (a game's included) still apply as configured.";
}
