using KosGovernor.Core;
using KosToolbox.Core.Peripherals;
using Xunit;
using Kind = KosGovernor.Core.BatteryAlerts.Kind;

namespace KosGovernor.Core.Tests;

/// <summary>The battery notices (phase 19 item 7): low once, armed again by +10 points, by charging or by a new limit; full once per charge,
/// never at first sight; asleep, stale and hidden devices get nothing.</summary>
public sealed class BatteryAlertsTests
{
    static readonly DateTime T0 = new(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
    DateTime _now = T0;
    readonly BatteryAlerts _alerts;

    public BatteryAlertsTests() => _alerts = new BatteryAlerts(() => _now);

    Kind At(int percent, bool? charging = false, int level = 15, bool full = false, bool hidden = false, bool asleep = false, string key = "mouse")
    {
        _now += TimeSpan.FromMinutes(5);
        return _alerts.Check(key, new PeripheralBattery(asleep ? null : percent, charging, asleep), _now, level, full, hidden);
    }

    [Fact]
    public void Warns_once_at_or_under_the_level()
    {
        Assert.Equal(Kind.None, At(16));
        Assert.Equal(Kind.Low, At(15));
        Assert.Equal(Kind.None, At(14));
        Assert.Equal(Kind.None, At(5));
    }

    [Fact]
    public void Warns_at_start_when_already_low_and_not_charging_unknown_counts_as_not_charging()
    {
        Assert.Equal(Kind.Low, At(10, charging: null));
    }

    [Fact]
    public void Armed_again_only_ten_points_above_the_limit()
    {
        Assert.Equal(Kind.Low, At(15));
        Assert.Equal(Kind.None, At(24)); // nine above: still used up
        Assert.Equal(Kind.None, At(14));
        Assert.Equal(Kind.None, At(25)); // ten above: armed
        Assert.Equal(Kind.Low, At(15));
    }

    [Fact]
    public void Charging_arms_again_and_never_warns()
    {
        Assert.Equal(Kind.Low, At(10));
        Assert.Equal(Kind.None, At(9, charging: true));
        Assert.Equal(Kind.Low, At(10));
    }

    [Fact]
    public void Off_never_warns_and_a_new_limit_arms_again()
    {
        Assert.Equal(Kind.None, At(3, level: 0));
        Assert.Equal(Kind.Low, At(12, level: 15));
        Assert.Equal(Kind.None, At(11, level: 15));
        Assert.Equal(Kind.Low, At(11, level: 20)); // the user raised the limit: a fresh warning
    }

    [Fact]
    public void Asleep_and_stale_readings_say_nothing_and_change_nothing()
    {
        Assert.Equal(Kind.None, At(0, asleep: true));
        _now += TimeSpan.FromMinutes(5);
        Assert.Equal(Kind.None, _alerts.Check("mouse", new PeripheralBattery(10, false), _now - BatteryAlerts.StaleAfter - TimeSpan.FromSeconds(1), 15, false, false));
        // neither the sleep nor the stale reading used the warning up
        Assert.Equal(Kind.Low, At(10));
        Assert.Equal(Kind.None, At(30, asleep: true)); // asleep: no re-arm either
        Assert.Equal(Kind.None, At(10));
    }

    [Fact]
    public void A_fresh_reading_just_inside_the_stale_limit_counts()
    {
        _now += TimeSpan.FromMinutes(5);
        Assert.Equal(Kind.Low, _alerts.Check("mouse", new PeripheralBattery(10, false), _now - BatteryAlerts.StaleAfter, 15, false, false));
    }

    [Fact]
    public void Hidden_devices_never_warn_and_showing_them_again_brings_no_old_notice()
    {
        Assert.Equal(Kind.None, At(10, hidden: true));
        Assert.Equal(Kind.None, At(9));
        Assert.Equal(Kind.None, At(90, charging: true, full: true, hidden: true));
        Assert.Equal(Kind.None, At(100, charging: true, full: true, hidden: true));
        Assert.Equal(Kind.None, At(100, charging: true, full: true));
    }

    [Fact]
    public void A_device_that_goes_and_comes_back_still_low_is_not_warned_again()
    {
        Assert.Equal(Kind.Low, At(12));
        // unplugged (no reading at all), plugged back in: same key
        _now += TimeSpan.FromHours(3);
        Assert.Equal(Kind.None, At(11));
        Assert.Equal(Kind.Low, At(11, key: "other mouse")); // each device has its own
    }

    [Fact]
    public void Full_once_per_charge()
    {
        Assert.Equal(Kind.None, At(80, charging: true, full: true));
        Assert.Equal(Kind.Full, At(100, charging: true, full: true));
        Assert.Equal(Kind.None, At(100, charging: true, full: true));
        Assert.Equal(Kind.None, At(99, charging: true, full: true)); // a trickle charge flapping 99/100
        Assert.Equal(Kind.None, At(100, charging: false, full: true));
        Assert.Equal(Kind.None, At(96, full: true));
        Assert.Equal(Kind.None, At(100, charging: true, full: true));
        Assert.Equal(Kind.None, At(60, full: true)); // a real discharge, then a new charge
        Assert.Equal(Kind.None, At(70, charging: true, full: true));
        Assert.Equal(Kind.Full, At(100, charging: true, full: true));
    }

    [Fact]
    public void A_level_bouncing_back_to_100_at_rest_is_not_a_charge()
    {
        Assert.Equal(Kind.None, At(100, full: true));
        Assert.Equal(Kind.None, At(95, full: true)); // a coarse level, one step down
        Assert.Equal(Kind.None, At(100, full: true)); // and back up, never charging
        Assert.Equal(Kind.None, At(97, charging: true, full: true)); // plugged in just over 95: not counted either
        Assert.Equal(Kind.None, At(100, charging: true, full: true));
    }

    [Fact]
    public void Full_even_when_the_device_drops_the_charging_flag_once_full()
    {
        Assert.Equal(Kind.None, At(90, charging: true, full: true));
        Assert.Equal(Kind.Full, At(100, charging: false, full: true));
    }

    [Fact]
    public void Never_full_for_a_device_already_full_at_first_sight()
    {
        Assert.Equal(Kind.None, At(100, charging: true, full: true));
        Assert.Equal(Kind.None, At(100, charging: true, full: true));
        Assert.Equal(Kind.None, At(100, charging: false, full: true, key: "headset"));
    }

    [Fact]
    public void Full_needs_the_option()
    {
        Assert.Equal(Kind.None, At(50, charging: true));
        Assert.Equal(Kind.None, At(100, charging: true));
    }
}
