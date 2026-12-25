namespace KosGovernor.Core;

/// <summary>
/// What the engine keeps about anti-cheat compatibility: the switch as last read and the settings the engine acts on with it applied (<see cref="AntiCheatPolicy"/>).
/// The engine reads the switch (<see cref="Refresh"/>) when the configuration loads and when gamemode turns on, and every gamemode feature reads
/// <see cref="Effective"/>; nothing else reads the profile's own settings. The switch holds until the next <see cref="Refresh"/>: a configuration
/// reload during a session reads it again (and a profile switch is a reload), so a switch that changed meanwhile takes effect then.
/// </summary>
public sealed class AntiCheatState
{
    /// <summary>The switch with the settings built for it, replaced whole: the on-screen display's and the phone's threads read them while the engine refreshes.</summary>
    sealed record Built(bool On, GamemodeSystemSettings? Profile, GamemodeSystemSettings? Settings);
    volatile Built _now = new(true, null, null); // never read yet: the cautious side
    string? _logged;

    /// <summary>The switch as last read; on Automatic, whether the games open now run in safe mode.</summary>
    public bool On => _now.On;

    /// <summary>
    /// Reads the switch with <paramref name="read"/> (a read that throws counts as on, and says so through <paramref name="warn"/>), drops the settings built for the
    /// previous state, and logs through <paramref name="info"/> what is skipped, and on Automatic why (<paramref name="reason"/>), once per change.
    /// </summary>
    public void Refresh(Func<bool> read, GamemodeSystemSettings profile, Action<string> info, Action<string>? warn = null, Func<string?>? reason = null)
    {
        bool on;
        try { on = read(); }
        catch (Exception ex)
        {
            on = true;
            warn?.Invoke($"Anti-cheat compatibility: the switch couldn't be read ({ex.Message}); it counts as on.");
        }
        _now = new(on, profile, AntiCheatPolicy.Effective(profile, on));
        var line = on ? AntiCheatPolicy.LogLine(AntiCheatPolicy.Skipped(profile), reason?.Invoke()) : null;
        if (line == _logged) return;
        info(line ?? "Anti-cheat compatibility is off: RTSS control, the thread director and the memory clean work as configured.");
        _logged = line;
    }

    /// <summary>The settings to act on: <paramref name="profile"/> itself with the switch off, else without what the switch skips.</summary>
    public GamemodeSystemSettings Effective(GamemodeSystemSettings profile)
    {
        var now = _now;
        return ReferenceEquals(now.Profile, profile) ? now.Settings! : AntiCheatPolicy.Effective(profile, now.On);
    }
}
