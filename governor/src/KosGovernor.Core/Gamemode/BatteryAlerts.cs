using KosToolbox.Core.Peripherals;

namespace KosGovernor.Core;

/// <summary>
/// When a device battery gets a notice (pure: the clock comes in; <see cref="PeripheralBatteryMonitor"/> shows them). Low: at or under the
/// device's warning level, not charging, once; armed again only when the level climbs <see cref="Rearm"/> points above the limit, the
/// device charges, or the limit is changed. Full (optional): reaching 100 % once per charge, where a charge is a reading that says charging
/// at or under <see cref="FullRearm"/> (a trickle charge flapping between 99 and 100, or a coarse level bouncing a step at rest, is not
/// one); so never for a device already full the first time this engine run sees it (engine start, or plugged in full), and never for a
/// device that doesn't report charging. 100 % counts with or without the charging flag (some drop it once full). A device asleep, a reading with no percent, or a stale one (taken more than
/// <see cref="StaleAfter"/> ago: a read that straddled a sleep of the PC) says nothing about now: no notice and nothing changes. A device
/// hidden on the toolbox from both the tray and KOS Bar (<see cref="GamemodePeripheral.TrayHidden"/>, <see cref="GamemodePeripheral.BarHidden"/>) gets no notice: the rules still run and its notices are used up,
/// so showing it again doesn't bring a burst of old ones. State is per device key for the whole engine run, so a device that goes and
/// comes back (unplugged, a resume) is not warned twice.
/// </summary>
internal sealed class BatteryAlerts(Func<DateTime>? clock = null)
{
    public enum Kind { None, Low, Full }

    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(1);
    public const int Rearm = 10, FullRearm = 95;

    readonly Func<DateTime> _clock = clock ?? (() => DateTime.UtcNow);
    readonly Dictionary<string, State> _devices = new();

    sealed class State
    {
        public int Level;
        public bool LowArmed = true, FullArmed;
    }

    /// <param name="key">The device (its HID key).</param>
    /// <param name="readAt">When the read started.</param>
    /// <param name="level">The device's warning level: 0 = off, else 5 to 40 (<see cref="GamemodePeripheral.WarnLevel"/>).</param>
    /// <param name="fullNotice">The full-charge notice is on.</param>
    /// <param name="hidden">The device is hidden on the toolbox.</param>
    public Kind Check(string key, PeripheralBattery battery, DateTime readAt, int level, bool fullNotice, bool hidden)
    {
        if (battery.Asleep || battery.Percent is not { } p || _clock() - readAt > StaleAfter) return Kind.None;
        if (!_devices.TryGetValue(key, out var s)) _devices[key] = s = new State { Level = level };
        var charging = battery.Charging == true; // unknown counts as not charging
        if (level != s.Level) (s.Level, s.LowArmed) = (level, true);
        if (charging || p >= level + Rearm) s.LowArmed = true;
        if (charging && p <= FullRearm) s.FullArmed = true;
        var notice = Kind.None;
        if (s.LowArmed && level > 0 && !charging && p <= level) (s.LowArmed, notice) = (false, Kind.Low);
        if (s.FullArmed && p >= 100) (s.FullArmed, notice) = (false, fullNotice ? Kind.Full : Kind.None);
        return hidden ? Kind.None : notice;
    }
}
