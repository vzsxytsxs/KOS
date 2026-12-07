using KosGovernor.Core;
using KosToolbox.Core.Peripherals;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>Peripherals from the phone: only the settings the device's driver writes, and only values the device itself reported it takes.</summary>
public sealed class PhonePeripheralsTests
{
    static readonly IReadOnlySet<PeripheralSetting> All = new HashSet<PeripheralSetting>
        { PeripheralSetting.Dpi, PeripheralSetting.PollingRate, PeripheralSetting.Profile, PeripheralSetting.Lighting, PeripheralSetting.Brightness };

    static PeripheralState Mouse() => new()
    {
        Name = "Mouse", Dpi = new PeripheralDpi(1600, 1600, 100, 26000, 50), Polling = new PeripheralPolling(1000, [125, 500, 1000, 4000]),
        Profile = 1, Profiles = 5, Brightness = 80, Lighting = new PeripheralLighting(LightingEffect.Static, 0x00FF00),
    };

    static PhonePeripheral View(PeripheralState? s = null, IReadOnlySet<PeripheralSetting>? writable = null, bool dock = false) =>
        PhonePeripherals.View("abc", "Mouse", PeripheralKind.Mouse, s ?? Mouse(), writable ?? All, dock);

    [Fact]
    public void The_view_offers_only_what_the_driver_writes_and_the_device_reported()
    {
        var v = View();
        Assert.Equal(["dpi", "polling", "profile", "lighting", "brightness"], v.Settings);
        Assert.Equal((1600, 100, 26000, 50), (v.Dpi, v.DpiMin, v.DpiMax, v.DpiStep));
        Assert.Equal(("static", 0x00FF00), (v.Effect, v.Color));
        Assert.Equal(["dpi"], View(writable: new HashSet<PeripheralSetting> { PeripheralSetting.Dpi }).Settings);
        Assert.DoesNotContain("lighting", View(dock: true).Settings); // a dock showing the battery: the engine's light
        Assert.Equal(["lighting"], View(new PeripheralState { Name = "Bare" }).Settings); // nothing reported: only the light, which needs no reading
        var asleep = PhonePeripherals.View("abc", "Mouse", PeripheralKind.Mouse, null, All, false);
        Assert.True(asleep.Asleep);
        Assert.Empty(asleep.Settings);
        Assert.Equal("other", View(Mouse() with { Lighting = new PeripheralLighting(LightingEffect.Other, null) }).Effect);
        Assert.Null(View().Battery); // none reported
        var wireless = View(Mouse() with { Battery = new PeripheralBattery(72, true) });
        Assert.Equal((72, true), (wireless.Battery, wireless.Charging));
    }

    [Theory]
    [InlineData("dpi", 800, null, true)]
    [InlineData("dpi", 26000, null, true)]
    [InlineData("dpi", 50, null, false)]        // under the minimum
    [InlineData("dpi", 26050, null, false)]     // over the maximum
    [InlineData("dpi", 825, null, false)]       // not a step of 50
    [InlineData("polling", 4000, null, true)]
    [InlineData("polling", 2000, null, false)]  // not a rate it has
    [InlineData("profile", 5, null, true)]
    [InlineData("profile", 0, null, false)]
    [InlineData("profile", 6, null, false)]
    [InlineData("lighting", 2, 0xFF0000, true)]
    [InlineData("lighting", 4, null, false)]    // "other" can't be set
    [InlineData("lighting", 1, 0x1000000, false)]
    [InlineData("lighting", 1, -1, false)]
    [InlineData("brightness", 100, null, true)]
    [InlineData("brightness", 101, null, false)]
    [InlineData("sleep", 60, null, false)]      // not a setting the phone may change
    [InlineData("magnetic", 1, null, false)]
    [InlineData(null, 1, null, false)]
    public void A_value_is_taken_only_within_what_the_device_reported(string? setting, int value, int? color, bool ok) =>
        Assert.Equal(ok, PhonePeripherals.Problem(View(), setting, value, color) is null);

    [Fact]
    public void Nothing_is_taken_for_a_device_that_didn_t_answer_or_a_setting_its_driver_doesn_t_write()
    {
        Assert.NotNull(PhonePeripherals.Problem(PhonePeripherals.View("a", "M", PeripheralKind.Mouse, null, All, false), "dpi", 800, null));
        Assert.NotNull(PhonePeripherals.Problem(View(writable: new HashSet<PeripheralSetting>()), "dpi", 800, null));
        Assert.NotNull(PhonePeripherals.Problem(View(dock: true), "lighting", 1, 0xFF0000));
        Assert.NotNull(PhonePeripherals.Problem(View(), "dpi", null, null));
    }

    [Fact]
    public void A_dock_showing_the_battery_says_so_and_offers_only_to_turn_it_off()
    {
        // the Peripherals page's option: lighting refused (the engine's), the phone may turn the option off, even with the dock asleep
        var dock = PhonePeripherals.View("d", "Dock", PeripheralKind.Mouse, Mouse(), All, dockBattery: true, dockBatteryOption: true);
        Assert.True(dock.DockBattery);
        Assert.DoesNotContain("lighting", dock.Settings);
        Assert.Contains("brightness", dock.Settings);
        Assert.Contains("dockBattery", dock.Settings);
        Assert.Null(PhonePeripherals.Problem(dock, "dockBattery", 0, null));
        Assert.Null(PhonePeripherals.Problem(dock, "dockBattery", 1, null));
        Assert.NotNull(PhonePeripherals.Problem(dock, "dockBattery", 2, null));
        // a dock not showing the battery: the phone may turn it on, and still sets its light
        var off = PhonePeripherals.View("d", "Dock", PeripheralKind.Mouse, Mouse(), All, dockBattery: false, dockBatteryOption: true);
        Assert.Contains("dockBattery", off.Settings);
        Assert.Contains("lighting", off.Settings);
        Assert.Null(PhonePeripherals.Problem(off, "dockBattery", 1, null));
        Assert.NotNull(PhonePeripherals.Problem(dock, "lighting", 1, 0xFF0000));
        var asleep = PhonePeripherals.View("d", "Dock", PeripheralKind.Mouse, null, All, dockBattery: true, dockBatteryOption: true);
        Assert.Null(PhonePeripherals.Problem(asleep, "dockBattery", 0, null));
        // gamemode's profile for the dock: the phone says so, but turning it off is the toolbox's
        var gamemode = PhonePeripherals.View("d", "Dock", PeripheralKind.Mouse, Mouse(), All, dockBattery: true, dockBatteryOption: false);
        Assert.DoesNotContain("dockBattery", gamemode.Settings);
        Assert.NotNull(PhonePeripherals.Problem(gamemode, "dockBattery", 0, null));
        // not showing it: nothing to turn off
        Assert.NotNull(PhonePeripherals.Problem(View(), "dockBattery", 0, null));
    }

    [Theory]
    [InlineData(true, false, null, true, false)]
    [InlineData(true, true, null, true, false)]   // gamemode, no choice for the dock: the option
    [InlineData(true, true, false, false, true)]  // gamemode turns it off for the session
    [InlineData(false, true, true, true, true)]   // gamemode turns it on for the session
    [InlineData(false, false, true, false, false)] // the gamemode choice counts only in gamemode
    public void The_dock_shows_the_battery_by_the_option_or_gamemode_s_choice(bool option, bool gamemode, bool? forDock, bool shown, bool fromGamemode)
    {
        var config = new GamemodePeripheral { DockBattery = option, Devices = [new GamemodePeripheralEntry { VendorId = 0x1532, ProductId = 0x7E, DockBattery = forDock }] };
        Assert.Equal(shown, config.DockBatteryShown(0x1532, 0x7E, gamemode));
        Assert.Equal(fromGamemode, config.DockBatteryFromGamemode(0x1532, 0x7E, gamemode));
        Assert.Equal(option, config.DockBatteryShown(0x1532, 0x7F, gamemode)); // another dock: the option
    }

    [Fact]
    public void The_id_names_no_path_and_stays_the_same_for_a_device()
    {
        var device = new KosToolbox.Core.Peripherals.Hid.HidDevice(@"\\?\hid#vid_1532&pid_00b7#7&1a2b&0&0000", []);
        var id = PhonePeripherals.IdOf(device);
        Assert.Matches("^[0-9A-F]{12}$", id);
        Assert.Equal(id, PhonePeripherals.IdOf(device with { }));
        Assert.NotEqual(id, PhonePeripherals.IdOf(new KosToolbox.Core.Peripherals.Hid.HidDevice(@"\\?\hid#vid_1532&pid_00b8#x", [])));
    }
}
