using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class HoltekBatteryTests
{
    // Replies as Wireless Battery's tests/holtek_reader_test.cpp builds them (82 .. [8] battery [9] link), with KOS's report id 0 in
    // front: 82 at [1], battery at [9], link at [10]; 65 bytes.
    static byte[] Reply(byte battery, byte link)
    {
        var r = Hex("00 82", 65);
        r[9] = battery;
        r[10] = link;
        return r;
    }

    static readonly byte[] Notification = Hex("00 12", 65); // a DPI / rate report the dongle may send first

    static readonly HidDevice Dongle = Device(Col(0x373B, 0x1178, "mi_01", 0xFF10, 0x0001, 65, 65, 9));

    /// <summary>
    /// Like <see cref="BatteryHarness.Read"/>, but the script's replies to a feature report arrive as input reports, as this dongle
    /// answers GetConfigData on its interrupt-in pipe.
    /// </summary>
    static (PeripheralBattery? Battery, List<byte[]> Sent) ReadInputReply(Func<byte[], IEnumerable<byte[]>> script)
    {
        PeripheralDriver.Delay = ms => ScriptedHid.Clock += ms;
        BatteryIo.Now = () => ScriptedHid.Clock;
        ScriptedHid? hid = null;
        PeripheralDriver.Opener = (c, _) =>
        {
            hid = new ScriptedHid(c, r => { hid!.Push(script(r).ToArray()); return Array.Empty<byte[]>(); });
            return hid;
        };
        try
        {
            var driver = Assert.IsType<VendorBatteryDriver>(PeripheralRegistry.Claim(Dongle));
            Assert.Equal("ATK 8K Nano mouse", driver.Model);
            return (driver.ReadBattery(), hid!.Sent);
        }
        finally { BatteryIo.Now = () => Environment.TickCount64; }
    }

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.True(HoltekBattery.IsReply(Reply(0xC0, 1)));
        Assert.False(HoltekBattery.IsReply(Notification));
        Assert.Equal(new PeripheralBattery(64, true), HoltekBattery.Decode(Reply(0x40 | 0x80, 0x01))); // the charging bit stays out of the level
        Assert.Equal(new PeripheralBattery(46, false), HoltekBattery.Decode(Reply(46, 0x01)));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), HoltekBattery.Decode(Reply(0, 0x00))); // no mouse linked
        Assert.Null(HoltekBattery.Decode(Reply(0x00, 0x01)));
        Assert.Null(HoltekBattery.Decode(Reply(0x65, 0x01)));
    }

    [Fact]
    public void Read_SetsGetConfigData_AndSkipsANotification()
    {
        var (battery, sent) = ReadInputReply(_ => new[] { Notification, Reply(0xC0, 1) });
        Assert.Equal(new PeripheralBattery(64, true), battery);
        Assert.Equal(Hex("00 82", 9), Assert.Single(sent));
    }

    [Fact]
    public void Read_WithoutThe82Echo_GivesNothing() => Assert.Null(ReadInputReply(_ => new[] { Notification }).Battery);

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Dongle, "ATK 8K Nano mouse");
}
