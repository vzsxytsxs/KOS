using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class AtkMercuryBatteryTests
{
    // No sample frame in the source's tests or docs: replies derived from the constants in its comment (the M1 firmware reply,
    // AA 03 04 + little-endian value), 64 bytes.
    static byte[] Value(uint v) => Hex($"AA 03 04 {(byte)v:X2} {(byte)(v >> 8):X2} {(byte)(v >> 16):X2} {(byte)(v >> 24):X2}", 64);
    static readonly byte[] M1 = Hex("AA 01 00 00 01 03 FF 25 05 08 11 34", 64);

    static readonly HidDevice Receiver = Device(Col(0x373B, 0x107C, "mi_00&col02", 0xFF22, 0x0001, 0, 0, 64) with { Version = 0x0005 });

    static byte[]? Mailbox(byte[] r, uint pointer = AtkMercuryBattery.ExpectedPointer, uint level = 72) => r[1] switch
    {
        0x01 => M1,
        0x03 when r[5..9].SequenceEqual(Hex("01 00 FE 94")) => Value(pointer),
        0x03 when r[5..9].SequenceEqual(Hex("01 00 FE 78")) => Value(level),
        _ => null,
    };

    [Fact]
    public void Codec_BuildsTheMemoryReads_AndChecksTheFirmware()
    {
        Assert.Equal(Hex("03 00 01 04 01 00 FE 94"), AtkMercuryBattery.MemoryRead(AtkMercuryBattery.PointerAddress));
        Assert.Equal(Hex("03 00 01 04 01 00 FE 78"), AtkMercuryBattery.MemoryRead(AtkMercuryBattery.LevelAddress));
        Assert.True(AtkMercuryBattery.KnownFirmware(M1));
        Assert.True(AtkMercuryBattery.KnownFirmware(Hex("AA 01 00 00 00 07", 64))); // the Joule firmware
        Assert.False(AtkMercuryBattery.KnownFirmware(Hex("AA 01 00 00 00 08", 64)));
        Assert.Equal(0x0100FE5Cu, AtkMercuryBattery.MemoryValue(Value(0x0100FE5C)));
        Assert.Null(AtkMercuryBattery.MemoryValue(Hex("AA 03 05 5C FE 00 01", 64)));
    }

    [Fact]
    public void Read_IdentifiesThenReadsThePointerAndTheLevel()
    {
        var (battery, sent, ms) = Read(Receiver, "ATK Mercury I / M1", Each(r => Mailbox(r)));
        Assert.Equal(new PeripheralBattery(72, null), battery);
        Assert.Equal(new[] { Hex("AA 01", 64), Hex("AA 03 00 01 04 01 00 FE 94", 64), Hex("AA 03 00 01 04 01 00 FE 78", 64) }, sent);
        Assert.Equal(900, ms);
    }

    [Fact]
    public void Read_StopsOnAnUnexpectedPointer_OrLevel()
    {
        Assert.Null(Read(Receiver, "ATK Mercury I / M1", Each(r => Mailbox(r, pointer: 0x0100FE5D))).Battery);
        Assert.Null(Read(Receiver, "ATK Mercury I / M1", Each(r => Mailbox(r, level: 101))).Battery);
    }

    [Fact]
    public void OtherCollectionsOrRevisions_AreRefused()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Device(Col(0x373B, 0x107C, "mi_00&col02", 0xFF22, 0x0001, 0, 0, 64))));
        Assert.IsNotType<VendorBatteryDriver>(PeripheralRegistry.Claim(Device(Col(0x373B, 0x107C, "mi_00&col01", 0xFF22, 0x0001, 0, 0, 64) with { Version = 5 })));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "ATK Mercury I / M1");
}
