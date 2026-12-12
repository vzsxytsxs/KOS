using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class RoccatKoneProAirBatteryTests
{
    // No test frames in the source: derived from roccat.cpp's documented answer 90 0A 04 00 00 LL (and 90 0A 03 = asleep), id 0 in front.
    static byte[] Reply(string payload) => Hex("00 " + payload, 65);

    static readonly Peripherals.Hid.HidDevice Dongle = Device(Col(0x1E7D, 0x2C8E, "mi_02", 0xFF00, 0x0001, 65, 65, 0));
    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x1E7D, 0x2C92, "mi_01", 0xFF13, 0x0001, 65, 65, 0));

    [Fact]
    public void Codec_DecodesTheDerivedFrames()
    {
        Assert.Equal(new PeripheralBattery(80, null), RoccatKoneProAirBattery.Decode(Reply("90 0A 04 00 00 50"), cable: false));
        Assert.Equal(new PeripheralBattery(80, true), RoccatKoneProAirBattery.Decode(Reply("90 0A 04 00 00 50"), cable: true));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), RoccatKoneProAirBattery.Decode(Reply("90 0A 03"), cable: false));
        Assert.Null(RoccatKoneProAirBattery.Decode(Reply("90 0A 04 00 00 00"), cable: false));
        Assert.Null(RoccatKoneProAirBattery.Decode(Reply("90 0A 04 00 00 65"), cable: false));
        Assert.Null(RoccatKoneProAirBattery.Decode(Reply("90 0B 04 00 00 50"), cable: false));
    }

    [Fact]
    public void Read_SendsTheBatteryRequest()
    {
        var (battery, sent, _) = Read(Dongle, "ROCCAT Kone Pro Air", _ => new[] { Reply("A1 00"), Reply("90 0A 04 00 00 3C") });
        Assert.Equal(new PeripheralBattery(60, null), battery);
        Assert.Equal(Hex("00 90 0A", 65), Assert.Single(sent));
        Assert.Equal(new PeripheralBattery(60, true), Read(Cable, "ROCCAT Kone Pro Air", _ => new[] { Reply("90 0A 04 00 00 3C") }).Battery);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Dongle, "ROCCAT Kone Pro Air");
        Silent(Cable, "ROCCAT Kone Pro Air");
    }

    [Fact]
    public void TheCable_IsReadOnInterface1Only() =>
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x1E7D, 0x2C92, "mi_02", 0xFF13, 0x0001, 65, 65, 0))));
}
