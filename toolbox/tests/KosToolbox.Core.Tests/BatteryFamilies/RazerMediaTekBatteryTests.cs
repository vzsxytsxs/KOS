using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class RazerMediaTekBatteryTests
{
    /// <summary>A reply as Wireless Battery's tests/razer_barracuda_chroma_test.cpp builds it: 02 02 seq 00 00 00 05 00 80 80 cmd 01 01 value .. [62] = XOR of [1..61].</summary>
    static byte[] Reply(byte command, byte value, byte sequence = 0x60)
    {
        var r = Hex($"02 02 {sequence:X2} 00 00 00 05 00 80 80 {command:X2} 01 01 {value:X2}", 64);
        r[62] = BatteryIo.Xor(r.AsSpan(1, 61));
        return r;
    }

    static readonly HidDevice Chroma = Device(Col(0x1532, 0x0574, "mi_03", 0xFF14, 0x0001, 64, 64, 0));
    static readonly HidDevice HyperSpeed = Device(Col(0x1532, 0x0565, "mi_03", 0xFF14, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        var battery = Reply(0x21, 0x48);
        Assert.Equal((byte)0x0E, battery[62]);
        Assert.Equal(72, RazerMediaTekBattery.Value(battery, 0x21, 0x60, chroma: true));
        var charging = Reply(0x2A, 0x01);
        Assert.Equal((byte)0x4C, charging[62]);
        Assert.Equal(1, RazerMediaTekBattery.Value(charging, 0x2A, 0x60, chroma: true));
        Assert.Null(RazerMediaTekBattery.Value(battery, 0x2A, 0x60, chroma: true)); // another command's reply
        Assert.Null(RazerMediaTekBattery.Value(battery, 0x21, 0x61, chroma: false)); // another sequence
        var bad = Reply(0x21, 0x48);
        bad[62] ^= 1;
        Assert.Null(RazerMediaTekBattery.Value(bad, 0x21, 0x60, chroma: false)); // checksum
        var error = Reply(0x21, 0x48);
        error[1] = 0x03;
        error[62] = BatteryIo.Xor(error.AsSpan(1, 61));
        Assert.Equal(72, RazerMediaTekBattery.Value(error, 0x21, 0x60, chroma: false));
        Assert.Null(RazerMediaTekBattery.Value(error, 0x21, 0x60, chroma: true)); // the Chroma checks the whole header
        Assert.Equal(Hex("00 60 00 00 00 04 00 00 80 21", 63)[..61], RazerMediaTekBattery.Request(0x21, 0x60)[..61]);
        Assert.Equal((byte)0xC7, RazerMediaTekBattery.Request(0x21, 0x60)[61]);
        Assert.Equal((byte)0xCC, RazerMediaTekBattery.Request(0x2A, 0x60)[61]);
    }

    [Fact]
    public void Read_TheChroma_SendsTheTwoGets()
    {
        var (battery, sent, _) = Read(Chroma, "Razer Barracuda X Chroma", Each(r => Reply(r[10], r[10] == 0x21 ? (byte)72 : (byte)1)));
        Assert.Equal(new PeripheralBattery(72, true), battery);
        var expected = new[] { (Command: (byte)0x21, Crc: (byte)0xC7), (Command: (byte)0x2A, Crc: (byte)0xCC) };
        Assert.Equal(2, sent.Count);
        for (var i = 0; i < 2; i++)
        {
            var want = Hex($"02 00 60 00 00 00 04 00 00 80 {expected[i].Command:X2}", 64);
            want[62] = expected[i].Crc;
            Assert.Equal(want, sent[i]);
        }
    }

    [Fact]
    public void Read_TheHyperSpeed_EchoesItsSequence()
    {
        var (battery, sent, _) = Read(HyperSpeed, "Razer BlackShark V2 HyperSpeed", Each(r => Reply(r[10], r[10] == 0x21 ? (byte)55 : (byte)0, r[2])));
        Assert.Equal(new PeripheralBattery(55, false), battery);
        Assert.All(sent, s => Assert.Equal(0x60, s[2] & 0xE0));
        Assert.All(sent, s => Assert.Equal(BatteryIo.Xor(s.AsSpan(0, 62)), s[62]));
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Chroma, "Razer Barracuda X Chroma");
        Silent(HyperSpeed, "Razer BlackShark V2 HyperSpeed");
    }

    [Fact]
    public void TheHyperSpeed_PrefersFF14_OverFF00()
    {
        // 1532:0565 has two models: FF14 first, FF00 only when there is no FF14.
        var both = Device(Col(0x1532, 0x0565, "mi_02", 0xFF00, 0x0001, 64, 64, 0), Col(0x1532, 0x0565, "mi_03", 0xFF14, 0x0001, 64, 64, 0));
        Assert.Equal(0xFF14, OpenedPage(both));
        Assert.Equal(0xFF00, OpenedPage(Device(Col(0x1532, 0x0565, "mi_02", 0xFF00, 0x0001, 64, 64, 0))));
        Assert.Null(VendorBatteryDriver.ClaimFamily(Device(Col(0x1532, 0x0574, "mi_02", 0xFF14, 0x0001, 64, 64, 0)))); // the Chroma: interface 3 only
    }

    static ushort OpenedPage(HidDevice device)
    {
        ushort page = 0;
        PeripheralDriver.Delay = ms => ScriptedHid.Clock += ms;
        BatteryIo.Now = () => ScriptedHid.Clock;
        PeripheralDriver.Opener = (c, _) =>
        {
            page = c.UsagePage;
            return new ScriptedHid(c, _ => Array.Empty<byte[]>());
        };
        try { VendorBatteryDriver.ClaimFamily(device)!.ReadBattery(); }
        finally { BatteryIo.Now = () => Environment.TickCount64; }
        return page;
    }
}
