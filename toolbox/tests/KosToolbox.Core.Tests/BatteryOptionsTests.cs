using System.Text.Json;
using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Persistence;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The battery notice options in gamemode-peripheral.json (phase 19 item 7).</summary>
public sealed class BatteryOptionsTests
{
    [Fact]
    public void The_warning_level_is_the_device_own_or_the_general_one_off_or_held_to_5_to_40()
    {
        var o = new GamemodePeripheral();
        Assert.Equal(15, o.WarnLevel(0x1532_007E)); // today's level is the default
        o.BatteryWarn = 25;
        o.BatteryWarnDevices[0x1532_007E] = 0;
        o.BatteryWarnDevices[0x046D_C539] = 3;
        o.BatteryWarnDevices[0x054C_09CC] = 90;
        Assert.Equal(0, o.WarnLevel(0x1532_007E));
        Assert.Equal(5, o.WarnLevel(0x046D_C539));
        Assert.Equal(40, o.WarnLevel(0x054C_09CC));
        Assert.Equal(25, o.WarnLevel(0x1234_5678));
        o.BatteryWarn = -1;
        Assert.Equal(0, o.WarnLevel(0x1234_5678));
    }

    [Fact]
    public void An_options_file_from_before_keeps_15_and_the_levels_round_trip()
    {
        var old = JsonSerializer.Deserialize("""{"Devices":[],"TrayHidden":[1]}""", KosJson.Default.GamemodePeripheral)!;
        Assert.Equal(15, old.WarnLevel(1));
        Assert.False(old.BatteryFullNotice);
        Assert.True(old.KeepBatteryHistory); // the history records unless turned off
        Assert.False(JsonSerializer.Deserialize("""{"KeepBatteryHistory":false}""", KosJson.Default.GamemodePeripheral)!.KeepBatteryHistory);
        var o = new GamemodePeripheral { BatteryWarn = 20, BatteryFullNotice = true };
        o.BatteryWarnDevices[0x1532_007E] = 30;
        var back = JsonSerializer.Deserialize(JsonSerializer.Serialize(o, KosJson.Default.GamemodePeripheral), KosJson.Default.GamemodePeripheral)!;
        Assert.Equal((20, 30, true), (back.WarnLevel(1), back.WarnLevel(0x1532_007E), back.BatteryFullNotice));
        var nulls = JsonSerializer.Deserialize("""{"BatteryWarnDevices":null}""", KosJson.Default.GamemodePeripheral)!;
        Assert.Equal(15, nulls.WarnLevel(1));
    }
}
