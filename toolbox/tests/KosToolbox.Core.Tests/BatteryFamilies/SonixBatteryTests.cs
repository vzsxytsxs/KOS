using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class SonixBatteryTests
{
    // Frames from Wireless Battery's tests/sonix_driver_test.cpp, with the unnumbered report's id 0 in front (33 bytes).
    static byte[] Reply(string payload) => Hex("00 " + payload, 33);

    /// <summary>An info packet for <paramref name="address"/> whose 24 data bytes hold mode / level / charging at data [16..18] (first packet).</summary>
    static byte[] Info(int address, byte mode, byte level, byte charging)
    {
        var r = Reply($"55 10 18 {address:X2} 00");
        if (address == 0) { r[9 + 16] = mode; r[9 + 17] = level; r[9 + 18] = charging; }
        return r;
    }

    static Peripherals.Hid.HidDevice Dongle(ushort vid, ushort pid, string mi = "mi_03") => Device(Col(vid, pid, mi, 0xFF60, 0x0061, 33, 33, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal((byte)0x49, SonixBattery.Level(Reply("20 01 00 49")));
        Assert.Equal(new PeripheralBattery(73, null), SonixBattery.DecodeLevel(0x49));
        Assert.Equal(new PeripheralBattery(100, null), SonixBattery.DecodeLevel(0x64));
        Assert.True(SonixBattery.DecodeLevel(0x00).Asleep);
        Assert.True(SonixBattery.DecodeLevel(0x65).Asleep);
        Assert.True(SonixBattery.DecodeLevel(0xFF).Asleep);
        foreach (var noise in new[] { "20", "00 01 00 49", "20 02 00 49", "20 01 01 49" })
            Assert.Null(SonixBattery.Level(Reply(noise)));
        var request = SonixBattery.LevelRequest();
        Assert.Equal(32, request.Length);
        Assert.Equal(Hex("20 01"), request[..2]);
        Assert.Equal(0x21, request[31]);
        Assert.Equal(Hex("AA 10 18 18 00 00 01"), SonixBattery.InfoRequest(24, true)[..7]);
    }

    [Fact]
    public void Read_SkipsNoise_AndSendsOneLevelRequest()
    {
        var (battery, sent, _) = Read(Dongle(0x05AC, 0x024F), "AJAZZ AK820 MAX / AULA F108 Pro",
            _ => new[] { Reply("20"), Reply("00 01 00 49"), Reply("20 02 00 49"), Reply("20 01 01 49"), Reply("20 01 00 49") });
        Assert.Equal(new PeripheralBattery(73, null), battery);
        var request = new byte[33];
        request[1] = 0x20;
        request[2] = 0x01;
        request[32] = 0x21;
        Assert.Equal(new[] { request }, sent);
    }

    [Fact]
    public void Read_An0C45DongleWithoutALevel_AsksTheDeviceInfo()
    {
        static Func<byte[], IEnumerable<byte[]>> Script(byte? level, byte mode, byte value, byte charging) => Each(r => r[1] switch
        {
            0x20 => level is { } l ? Reply($"20 01 00 {l:X2}") : null,
            0xAA => Info(r[4], mode, value, charging),
            _ => null,
        });
        var (battery, sent, _) = Read(Dongle(0x0C45, 0xFEFE), "AJAZZ AK980 V2 / AK820 Max Plus", Script(0, 2, 0x63, 0));
        Assert.Equal(new PeripheralBattery(99, false), battery);
        Assert.Equal(Hex("00 AA 10 18 00 00 00 00", 33), sent[1]);
        Assert.Equal(Hex("00 AA 10 18 18 00 00 01", 33), sent[2]);
        Assert.Equal(new PeripheralBattery(40, true), Read(Dongle(0x0C45, 0xFDFD), "AJAZZ AK820 Pro", Script(0, 2, 40, 1)).Battery);
        Assert.Equal(new PeripheralBattery(40, true), Read(Dongle(0x0C45, 0xFDFD), "AJAZZ AK820 Pro", Script(null, 2, 40, 1)).Battery); // no 20 01 reply at all
        foreach (var (mode, value) in new (byte, byte)[] { (4, 40), (2, 0), (2, 101) })
            Assert.True(Read(Dongle(0x0C45, 0xFEFE), "AJAZZ AK980 V2 / AK820 Max Plus", Script(0, mode, value, 0)).Battery!.Asleep);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Dongle(0x05AC, 0x024F), "AJAZZ AK820 MAX / AULA F108 Pro");
        Silent(Dongle(0x0C45, 0xFEFE), "AJAZZ AK980 V2 / AK820 Max Plus"); // two level requests and one info packet: 1.5 s
    }

    [Fact]
    public void TheApple05ACDongle_IsReadOnlyOnItsInterface3Collection()
    {
        PeripheralDriver.Opener = (_, _) => throw new InvalidOperationException("claiming never opens a device");
        // MCHOSE K87 receivers share 05AC:024F with no FF60 collection on interface 3: not this family's.
        Assert.False(PeripheralRegistry.Claim(Dongle(0x05AC, 0x024F, "mi_01")) is VendorBatteryDriver);
        Assert.False(PeripheralRegistry.Claim(Device(Col(0x05AC, 0x024F, "mi_03", 0xFF60, 0x0061, 65, 65, 0))) is VendorBatteryDriver);
    }
}
