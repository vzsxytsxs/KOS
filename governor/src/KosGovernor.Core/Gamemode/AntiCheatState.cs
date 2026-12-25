namespace KosGovernor.Core;

/// <summary>
/// What the engine keeps about anti-cheat compatibility: the switch as last read and the settings the engine acts on with it applied (<see cref="AntiCheatPolicy"/>).
/// The engine reads the switch (<see cref="Refresh"/>) when the configuration loads and when gamemode turns on, and every gamemode feature reads
/// <see cref="Effective"/>; nothing else reads the profile's own settings. The switch holds until the next <see cref="Refresh"/>: a configuration
/// reload during a session reads it again (and a profile switch is a reload), so a switch that changed meanwhile takes effect then.
/// </summary>
public sealed class AntiCheatState
{
    bool _on = true; // never read yet: the cautious side
    string? _logged;
    GamemodeSystemSettings? _effective;

    /// <summary>The switch as last read; on Automatic, whether the games open now run in safe mode.</summary>
    public bool On => _on;

    /// <summary>
    /// Reads the switch with <paramref name="read"/> (a read that throws counts as on, and says so through <paramref name="warn"/>), drops the settings built for the
    /// previous state, and logs through <paramref name="info"/> what is skipped, and on Automatic why (<paramref name="reason"/>), once per change.
    /// </summary>
    public void Refresh(Func<bool> read, GamemodeSystemSettings profile, Action<string> info, Action<string>? warn = null, Func<string?>? reason = null)
    {
        try { _on = read(); }
        catch (Exception ex)
        {
            _on = true;
            warn?.Invoke($"Anti-cheat compatibility: the switch couldn't be read ({ex.Message}); it counts as on.");
        }
        _effective = null;
        var line = _on ? AntiCheatPolicy.LogLine(AntiCheatPolicy.Skipped(profile), reason?.Invoke()) : null;
        if (line == _logged) return;
        info(line ?? "Anti-cheat compatibility is off: RTSS control, the thread director and the memory clean work as configured.");
        _logged = line;
    }

    /// <summary>The settings to act on: <paramref name="profile"/> itself with the switch off, else without what the switch skips.</summary>
    public GamemodeSystemSettings Effective(GamemodeSystemSettings profile) => _effective ??= AntiCheatPolicy.Effective(profile, _on);
}
