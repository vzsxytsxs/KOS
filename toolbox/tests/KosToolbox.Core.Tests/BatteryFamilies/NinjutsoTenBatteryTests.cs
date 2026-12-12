using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class NinjutsoTenBatteryTests
{
    // tests/ninjutso_driver_test.cpp: feature report 06, 16 bytes, the command echoed at [1], the value at [8].
    static byte[] Reply(byte command, int value)
    {
        var r = Hex($"06 {command:X2}", 16);
        r[8] = (byte)value;
        return r;
    }

    static readonly HidDevice Receiver = Device(Col(0x093A, 0xEB01, "mi_01", 0xFF01, 0x0001, 0, 0, 16));

    [Fact]
    public void Codec_ReadsTheEchoedValue()
    {
        Assert.Equal((byte)1, NinjutsoTenBattery.Value(Reply(0x13, 1), NinjutsoTenBattery.Online));
        Assert.Equal((byte)0x43, NinjutsoTenBattery.Value(Reply(0x12, 0x43), NinjutsoTenBattery.Level));
        Assert.Null(NinjutsoTenBattery.Value(Reply(0x12, 0x43), NinjutsoTenBattery.Charging)); // another command's echo
        Assert.Null(NinjutsoTenBattery.Value(Reply(0x12, 0x43)[..15], NinjutsoTenBattery.Level));
        Assert.Equal(Hex("12 00 00 01"), NinjutsoTenBattery.Request(NinjutsoTenBattery.Level));
    }

    [Theory] // receiver 67 % not charging; cable 0 % and 100 % charging; 101 rejected; offline gives nothing
    [InlineData(1, 0x43, 0, 67, false)]
    [InlineData(1, 0x00, 1, 0, true)]
    [InlineData(1, 0x64, 1, 100, true)]
    [InlineData(1, 101, 0, null, null)]
    [InlineData(0, 0x43, 0, null, null)]
    public void Read_AsksOnlineLevelCharging(int online, int level, int charging, int? percent, bool? isCharging)
    {
        var (battery, sent, _) = Read(Receiver, "Ninjutso Ten",
            Each(r => Reply(r[1], r[1] switch { 0x13 => online, 0x12 => level, _ => charging })));
        Assert.Equal(percent is null ? null : new PeripheralBattery(percent, isCharging), battery);
        if (percent is not null)
            Assert.Equal(new[] { Hex("06 13 00 00 01", 16), Hex("06 12 00 00 01", 16), Hex("06 11 00 00 01", 16) }, sent);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "Ninjutso Ten");
}
