using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class RoccatKoneXpAirBatteryTests
{
    // Frames from Wireless Battery's tests/roccat_xp_air_test.cpp (id first, 30 bytes).
    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x1E7D, 0x2CB2, "mi_02", 0xFF03, 0xFF00, 0, 0, 30));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(80, false), RoccatKoneXpAirBattery.Decode(Hex("06 01 44 08 0F 01 01 50", 30)));
        Assert.Equal(new PeripheralBattery(90, true), RoccatKoneXpAirBattery.Decode(Hex("06 01 44 08 0F 01 00 5A", 30)));
        Assert.Null(RoccatKoneXpAirBattery.Decode(Hex("06 01 44 00 0F 01 01 50", 30))); // busy
        Assert.Null(RoccatKoneXpAirBattery.Decode(Hex("06 01 44 0C 0F 01 01 50", 30))); // unlinked
        Assert.Null(RoccatKoneXpAirBattery.Decode(Hex("06 01 45 08 0F 01 01 50", 30)));
        Assert.Null(RoccatKoneXpAirBattery.Decode(Hex("06 01 44 08 0F 01 01 65", 30)));
        Assert.Null(RoccatKoneXpAirBattery.Decode(Hex("06 01 44")));
    }

    [Fact]
    public void Read_SendsTheBatteryRead_AndTheCableIsCharging()
    {
        var (battery, sent, _) = Read(Cable, "ROCCAT Kone XP Air", Each(_ => Hex("06 00 44 08 0F 01 01 50", 30)));
        Assert.Equal(new PeripheralBattery(80, true), battery);
        Assert.Equal(Hex("06 00 44 07 00", 30), Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Cable, "ROCCAT Kone XP Air");

    [Fact]
    public void TheDongle_IsNotRead() =>
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x1E7D, 0x2CB6, "mi_02", 0xFF03, 0xFF00, 0, 0, 30))));
}
