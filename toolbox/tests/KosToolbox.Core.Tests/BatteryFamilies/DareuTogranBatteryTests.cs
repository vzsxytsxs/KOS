using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class DareuTogranBatteryTests
{
    // No sample frame in the source: replies derived from its comment (0A [slot<<4 | 2] len class cmd .. [7] [8] [9]), 65 bytes.
    static byte[] Battery(byte slot, byte status, byte level, byte max) => Hex($"0A {slot << 4 | 2:X2} 04 07 80 00 00 {status:X2} {level:X2} {max:X2}", 65);
    static byte[] List(string entries) => Hex($"0A 02 06 00 A0 00 00 {Hex(entries).Length / 3:X2} {entries}", 65);

    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x260D, 0x1148, "mi_02", 0x000C, 0x0001, 0, 0, 65));
    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x260D, 0x0042, "mi_02", 0x000C, 0x0001, 0, 0, 65));

    [Fact]
    public void Codec_DecodesDerivedReplies()
    {
        Assert.Equal(Hex("00 06 00 A0"), DareuTogranBattery.ListRequest());
        Assert.Equal(Hex("20 04 07 80"), DareuTogranBattery.BatteryRequest(2));
        Assert.True(DareuTogranBattery.Answers(Battery(0, 0, 80, 0), 0x07, 0x80));
        Assert.False(DareuTogranBattery.Answers(Battery(0, 0, 80, 0), 0x00, 0xA0));
        Assert.Equal(new PeripheralBattery(80, false), DareuTogranBattery.Decode(Battery(0, 0, 80, 0))); // max 0 = 100
        Assert.Equal(new PeripheralBattery(50, true), DareuTogranBattery.Decode(Battery(0, 1, 2, 4)));
        Assert.Null(DareuTogranBattery.Decode(Battery(0, 0, 5, 4)));
        Assert.Equal(new byte[] { 2, 3 }, DareuTogranBattery.PresentSlots(List("00 00 00 01 00 46 01 11 48")));
    }

    [Fact]
    public void Cable_AsksSlot0()
    {
        var (battery, sent, _) = Read(Cable, "DAREU A980 Pro", Each(r => r[4] == 0x80 ? Battery(0, 1, 64, 100) : null));
        Assert.Equal(new PeripheralBattery(64, true), battery);
        Assert.Equal(Hex("0A 00 04 07 80", 65), Assert.Single(sent));
    }

    [Fact]
    public void Receiver_ListsThenAsksTheFirstPresentSlot()
    {
        var (battery, sent, _) = Read(Receiver, "DAREU EK75 Pro", Each(r => r[4] switch
        {
            0xA0 => List("00 00 00 01 00 46"),
            0x80 when r[1] == 0x20 => Battery(2, 0, 77, 0),
            _ => null,
        }));
        Assert.Equal(new PeripheralBattery(77, false), battery);
        Assert.Equal(new[] { Hex("0A 00 06 00 A0", 65), Hex("0A 20 04 07 80", 65) }, sent);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Cable, "DAREU A980 Pro");
        Silent(Receiver, "DAREU EK75 Pro");
    }
}
