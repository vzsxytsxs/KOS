using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class LamzuBatteryTests
{
    // Replies as Wireless Battery's tests/wlmouse_driver_test.cpp and arbiter_driver_test.cpp build them: feature report 0, 65 bytes.
    static byte[] Reply(int charging, int percent) => Hex($"00 A1 00 02 02 00 83 {charging:X2} {percent:X2}", 65);

    static HidDevice Mouse(ushort vid, ushort pid) => Device(Col(vid, pid, "mi_01", 0xFF00, 0x0001, 0, 0, 65));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(96, false), LamzuBattery.Decode(Hex("00 A1 00 02 02 00 83 00 60", 65), false));
        Assert.Equal(new PeripheralBattery(95, true), LamzuBattery.Decode(Hex("00 A1 00 02 02 00 83 01 5F", 65), false));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), LamzuBattery.Decode(Reply(0, 0), false)); // a dongle without its mouse
        Assert.Null(LamzuBattery.Decode(Reply(0, 0), true)); // a cable at 0 % has no level
        Assert.Null(LamzuBattery.Decode(Reply(0, 101), false));
        Assert.Null(LamzuBattery.Decode(Hex("00 00 00 02 02 00 83 00 60", 65), false)); // the request echoed: no A1
        Assert.Null(LamzuBattery.Decode(Hex("00 A1 00 02 03 00 83 00 60", 65), false)); // derived: [4] must be 02
        Assert.True(LamzuBattery.IsCable(0x373E, 0x001C));
        Assert.False(LamzuBattery.IsCable(0x373E, 0x001E));
        Assert.True(LamzuBattery.IsCable(0x37B0, 0x0017));
        Assert.False(LamzuBattery.IsCable(0x37B0, 0x0019));
    }

    [Theory] // arbiter_driver_test.cpp case 6: LAMZU through the LAMZU driver
    [InlineData(0x373E, 0x0016, 0, 71, "LAMZU Maya X V2", false)]
    [InlineData(0x373E, 0x001E, 1, 50, "LAMZU Maya X", true)]
    [InlineData(0x37B0, 0x0019, 0, 90, "LAMZU Thorn", false)]
    public void Read_ThroughTheRegistry_SendsTheStatusQuery(int vid, int pid, int charging, int percent, string model, bool expectCharging)
    {
        var (battery, sent, _) = Read(Mouse((ushort)vid, (ushort)pid), model, Each(r => r[6] == 0x83 ? Reply(charging, percent) : null));
        Assert.Equal(new PeripheralBattery(percent, expectCharging), battery);
        Assert.Equal(Hex("00 00 00 02 02 00 83", 65), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Mouse(0x37B0, 0x0019), "LAMZU Thorn");
}
