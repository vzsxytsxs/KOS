using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class DarkrimBatteryTests
{
    // A reply frame as Wireless Battery's tests/darkrim_driver_test.cpp builds it (FE seq 10 00 02 00 00 03 00 01 01 value + CRC).
    static byte[] Frame(byte seq, byte value)
    {
        var f = Hex($"FE {seq:X2} 10 00 02 00 00 03 00 01 01 {value:X2} 00 00");
        Seal(f);
        return f;
    }

    static void Seal(byte[] f)
    {
        var crc = DarkrimBattery.Crc(f.AsSpan(0, 12));
        f[12] = (byte)(crc >> 8);
        f[13] = (byte)crc;
    }

    static byte[] Report(byte[] frame) => Hex("00 " + Convert.ToHexString(frame), 65);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x3654, 0x6901, "mi_03", 0xFF02, 0x0002, 65, 65, 0));

    [Fact]
    public void Codec_MatchesTheDocumentedFrames()
    {
        // docs/darkrim.md
        Assert.Equal(Hex("FE 03 10 00 01 00 01 02 00 01 00 9B 15"), DarkrimBattery.Request(3));
        Assert.Equal(new PeripheralBattery(40, false), DarkrimBattery.Decode(Hex("FE 03 10 00 02 00 00 03 00 01 01 28 96 0D"), 3));
        Assert.Equal(new PeripheralBattery(90, true), DarkrimBattery.Decode(Hex("FE 04 10 00 02 00 00 03 00 01 01 DA 70 ED"), 4));
        Assert.Equal(new PeripheralBattery(90, false), DarkrimBattery.Decode(Hex("FE 04 10 00 02 00 00 03 00 01 01 5A E1 65"), 4));
        Assert.Null(DarkrimBattery.Decode(Hex("FE 00 11 00 03 00 00 03 00 01 01 28 C6 61"), 3)); // a notification
        Assert.Equal(Frame(3, 40), Hex("FE 03 10 00 02 00 00 03 00 01 01 28 96 0D"));
    }

    [Fact]
    public void Codec_DecodesTheSourceValues_AndRejectsEachFault()
    {
        foreach (var value in new byte[] { 0, 100, 0x80, 0xE4 })
            Assert.Equal(new PeripheralBattery(value & 0x7F, (value & 0x80) != 0), DarkrimBattery.Decode(Frame(5, value), 5));
        Assert.Null(DarkrimBattery.Decode(Frame(5, 101), 5));
        // The faults tests/darkrim_driver_test.cpp rejects, one per copy of a good frame: the byte changed, the bits flipped, and whether
        // the CRC is made right again (so only the field itself is wrong).
        (int At, byte Flip, bool Resealed)[] faults =
        {
            (0, 1, true), (1, 1, true), (2, 1, true), (3, 1, true), (4, 1, true), (5, 1, true), (6, 2, true),
            (7, 1, false), (8, 1, false), (9, 1, true), (10, 1, true), (12, 1, false), (13, 1, false),
        };
        foreach (var (at, flip, resealed) in faults)
        {
            var bad = Frame(5, 40);
            bad[at] ^= flip;
            if (resealed) Seal(bad);
            Assert.Null(DarkrimBattery.Decode(bad, 5));
        }
        Assert.Null(DarkrimBattery.Decode(new byte[8], 5));
    }

    [Fact]
    public void Read_SendsTheSequencedGet_AndSkipsOtherFrames()
    {
        var (battery, sent, _) = Read(Receiver, "DARKRIM SHADOW", r =>
        {
            var bad = Frame(r[2], 40);
            bad[13] ^= 1;
            return new[] { Report(Hex("FE 00 11 00 03 00 00 03 00 01 01 28 C6 61")), Report(bad), Report(Frame(r[2], 0xDA)) };
        });
        Assert.Equal(new PeripheralBattery(90, true), battery);
        var s = Assert.Single(sent);
        Assert.Equal(Hex("00 " + Convert.ToHexString(DarkrimBattery.Request(s[2])), 65), s);
        Assert.InRange(s[2], 1, 15);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "DARKRIM SHADOW");
}
