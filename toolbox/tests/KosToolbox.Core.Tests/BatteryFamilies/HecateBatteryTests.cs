using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class HecateBatteryTests
{
    // From the captures quoted in Wireless Battery's src/drivers/hecate_mojhon.cpp (no test file): receiver D0 35 BB 01 → D0 35 BB 0A 00 01
    // LL CH, cable E0 35 BB 01 → E0 35 BB 07 00 01 LL CH; 64-byte reports.
    static readonly byte[] ReceiverQuery = Hex("D0 35 BB 01", 64), CableQuery = Hex("E0 35 BB 01", 64);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x35BB, 0xA00B, "mi_03", 0xFF02, 0x0002, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x35BB, 0xA211, "mi_03", 0xFF02, 0x0002, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheCaptureLayout()
    {
        Assert.Equal(new PeripheralBattery(85, false), HecateBattery.Decode(Hex("D0 35 BB 0A 00 01 55 00", 64), HecateBattery.Receiver));
        Assert.Equal(new PeripheralBattery(40, true), HecateBattery.Decode(Hex("E0 35 BB 07 00 01 28 01", 64), HecateBattery.Cable));
        Assert.Null(HecateBattery.Decode(Hex("D0 35 BB 07 00 01 55 00", 64), HecateBattery.Receiver)); // the cable's kind byte
        Assert.Null(HecateBattery.Decode(Hex("D0 35 BB 0A 00 01 00 00", 64), HecateBattery.Receiver)); // 0 %
        Assert.Null(HecateBattery.Decode(Hex("D0 35 BB 0A 00 01 65 00", 64), HecateBattery.Receiver)); // 101 %
    }

    [Fact]
    public void Read_SendsEachLinksQuery()
    {
        var (battery, sent, _) = Read(Receiver, "HECATE G5 Max", Each(r => r.SequenceEqual(ReceiverQuery) ? Hex("D0 35 BB 0A 00 01 55 00", 64) : null));
        Assert.Equal(new PeripheralBattery(85, false), battery);
        Assert.Equal(ReceiverQuery, Assert.Single(sent));
        (battery, sent, _) = Read(Cable, "HECATE G5 Max", Each(r => r.SequenceEqual(CableQuery) ? Hex("E0 35 BB 07 00 01 28 01", 64) : null));
        Assert.Equal(new PeripheralBattery(40, true), battery);
        Assert.Equal(CableQuery, Assert.Single(sent));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Receiver, "HECATE G5 Max");
        Silent(Cable, "HECATE G5 Max");
    }
}
