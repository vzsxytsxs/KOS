using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class LogitechG735BatteryTests
{
    // tests/logitech_g735_driver_test.cpp: the dongle's 16-byte reply header, then the message; 271 bytes.
    const string ReplyHeader = "F2 00 00 0C 1E 82 40 00 00 F2 00 08 00 00 00 00 ";
    const string RequestHeader = "F2 01 05 1E FA 82 40 CE 00 00 00 20 00 00 00 00 ";

    static byte[] Reply(string message) => Hex(ReplyHeader + message, 271);

    static readonly HidDevice Dongle = Device(Col(0x046D, 0x0AD8, "mi_03", 0xFF03, 0x0001, 271, 271, 0));

    static PeripheralBattery? Battery(string message) => LogitechG735Battery.Answer(Reply(message), 2, 0) is { } d ? LogitechG735Battery.Decode(d) : null;

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal((byte)2, LogitechG735Battery.Answer(Reply("00 0B 02 00 03"), 0, 0)![0]);
        Assert.Equal(new PeripheralBattery(41, false), Battery("02 0B 29 28 00"));
        Assert.Equal(new PeripheralBattery(80, true), Battery("02 0B 50 50 01"));
        Assert.Equal(new PeripheralBattery(80, true), Battery("02 0B 50 50 02"));
        Assert.Equal(new PeripheralBattery(99, false), Battery("02 0B 63 62 00"));
        Assert.Null(Battery("02 0B C8 00 00")); // level 200
        Assert.Null(LogitechG735Battery.Answer(Reply("00 0D 07"), 0, 0)); // G HUB's software id
        Assert.Null(LogitechG735Battery.Answer(Reply("02 0D 05 05 00"), 2, 0));
        Assert.Empty(LogitechG735Battery.Answer(Reply("FF 00 0B 05"), 0, 0)!); // error: headset off
        Assert.Equal(Hex(RequestHeader + "00 0B 01 04")[1..], LogitechG735Battery.Request(0, 0, 0x01, 0x04));
    }

    [Fact]
    public void Read_FindsTheFeature_ThenReadsIt_SkippingOtherApps()
    {
        var (battery, sent, _) = Read(Dongle, "Logitech G735", r => r[16] switch
        {
            0 => new[] { Reply("00 0D 07"), Reply("00 0B 02 00 03") },
            2 => new[] { Reply("02 0D 05 05 00"), Reply("02 0B 29 28 00") },
            _ => Array.Empty<byte[]>(),
        });
        Assert.Equal(new PeripheralBattery(41, false), battery);
        Assert.Equal(new[] { Hex(RequestHeader + "00 0B 01 04", 271), Hex(RequestHeader + "02 0B", 271) }, sent);
    }

    [Fact]
    public void Read_DongleError_IsTheHeadsetOff()
    {
        var (battery, sent, _) = Read(Dongle, "Logitech G735", Each(_ => Reply("FF 00 0B 05")));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
        Assert.Single(sent);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Dongle, "Logitech G735");
}
