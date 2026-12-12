using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class CbmouseBatteryTests
{
    // Frames from Wireless Battery's tests/aula_sc580_test.cpp and cbmouse_reader_test.cpp (32-byte payload, checksum last), with
    // KOS's report id 0 in front: 33 bytes, checksum at [32].
    static byte[] Reply(string head, byte checksum = 0)
    {
        var r = Hex("00 " + head, 33);
        r[32] = checksum;
        return r;
    }

    static readonly byte[] Awake = Reply("30 00 01 0B 4D 31 33 37 01 16 11 AA 00 5A 01", 0x15);
    static readonly byte[] Asleep = Reply("30 02 01");
    static readonly byte[] Charging = Reply("30 00 01 0B 4D 31 33 37 01 16 11 AA 01 64 01", 0x20);
    static readonly byte[] Full = Reply("30 00 01 0B 4D 31 33 37 01 16 11 AA 02 64 01", 0x21);
    static readonly byte[] Push = Reply("D1 01 5A 00 01 11 01");
    static readonly byte[] AjazzAwake = Reply("10 00 01 0B 4D 31 37 39 01 16 11 AA 00 40 01", 0x01);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x089D, 0x062F, "mi_01", 0xFF02, 0x0000, 33, 33, 0));
    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x088D, 0x062E, "mi_01", 0xFF02, 0x0000, 33, 33, 0));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(Hex("30 00 01"), CbmouseBattery.Request(CbmouseBattery.Sc580Info));
        Assert.Equal(Hex("10"), CbmouseBattery.Request(CbmouseBattery.Aj179Info));
        Assert.True(CbmouseBattery.Summed(Awake));
        Assert.Equal(new PeripheralBattery(90, false), CbmouseBattery.Decode(Awake, CbmouseBattery.Sc580Info));
        Assert.Equal(new PeripheralBattery(null, true), CbmouseBattery.Decode(Charging, CbmouseBattery.Sc580Info)); // fixed 100 while charging
        Assert.True(CbmouseBattery.Summed(Full));
        Assert.Equal(new PeripheralBattery(100, true), CbmouseBattery.Decode(Full, CbmouseBattery.Sc580Info)); // full, on the cable
        Assert.True(CbmouseBattery.Summed(AjazzAwake));
        Assert.Equal(new PeripheralBattery(64, false), CbmouseBattery.Decode(AjazzAwake, CbmouseBattery.Aj179Info));
        var ajazzOver = Reply("10 00 01 0B 4D 31 37 39 01 16 11 AA 00 65 01", 0x26);
        Assert.True(CbmouseBattery.Summed(ajazzOver));
        Assert.Null(CbmouseBattery.Decode(ajazzOver, CbmouseBattery.Aj179Info));
        Assert.False(CbmouseBattery.Summed(Reply("10"))); // the AJ179's all-zero echo
        var noLink = Reply("30 00 01 0B 4D 31 33 37 01 16 11 AA 00 5A 00", 0x14);
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), CbmouseBattery.Decode(noLink, CbmouseBattery.Sc580Info));
        var over = Reply("30 00 01 0B 4D 31 33 37 01 16 11 AA 00 65 01", 0x20);
        Assert.Null(CbmouseBattery.Decode(over, CbmouseBattery.Sc580Info));
        var damaged = (byte[])Awake.Clone();
        damaged[32] ^= 1;
        Assert.False(CbmouseBattery.Summed(damaged));
        Assert.False(CbmouseBattery.Summed(Reply("30 00 01"))); // a zero-data echo sums to 0 but isn't a reply
    }

    [Fact]
    public void Read_SendsDeviceInfo_SkippingPushesAndStaleReplies()
    {
        var n = 0;
        var (battery, sent, _) = Read(Receiver, "AULA SC580", _ => ++n == 1 ? new[] { Push, Reply("13 00 01") } : new[] { Awake });
        Assert.Equal(new PeripheralBattery(90, false), battery);
        Assert.Equal(2, sent.Count); // a frame of another command makes the request go out again
        Assert.All(sent, s => Assert.Equal(Hex("00 30 00 01", 33), s));
    }

    [Fact]
    public void Read_Busy_AsksAgain_Offline_IsAsleep()
    {
        var n = 0;
        var (battery, sent, _) = Read(Receiver, "AULA SC580", _ => ++n == 1 ? new[] { Reply("30 01 01") } : new[] { Awake });
        Assert.Equal(new PeripheralBattery(90, false), battery);
        Assert.Equal(2, sent.Count);
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), Read(Receiver, "AULA SC580", Each(_ => Asleep)).Battery);
        Assert.Equal(new PeripheralBattery(null, true), Read(Cable, "AULA SC580", Each(_ => Charging)).Battery);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Receiver, "AULA SC580");
        Silent(Cable, "AULA SC580");
    }
}
