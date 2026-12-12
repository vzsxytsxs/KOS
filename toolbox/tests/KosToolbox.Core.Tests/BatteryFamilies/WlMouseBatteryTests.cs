using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class WlMouseBatteryTests
{
    // Replies from Wireless Battery's tests/wlmouse_driver_test.cpp, zero padded to 65 bytes (feature report 0, id at [0]).
    static byte[] Reply(string hex) => Hex(hex, 65);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x36A7, 0xA882, "mi_02", 0xFFFF, 0x0000, 0, 0, 65));
    static readonly Peripherals.Hid.HidDevice MiniProCable = Device(Col(0x36A7, 0xA869, "mi_02", 0xFFFF, 0x0000, 0, 0, 65));

    [Fact]
    public void Codec_DecodesTheSourceSamples()
    {
        Assert.Equal(new PeripheralBattery(96, false), WlMouseBattery.Decode(Reply("00 A1 00 02 02 00 83 00 60")));
        Assert.Equal(new PeripheralBattery(95, true), WlMouseBattery.Decode(Reply("00 A1 00 02 02 00 83 01 5F")));
        Assert.Equal(new PeripheralBattery(97, true), WlMouseBattery.Decode(Reply("00 A1 00 02 02 00 83 01 61")));
        Assert.Null(WlMouseBattery.Decode(Reply("00 00 00 02 02 00 83"))); // our own request echoed back
        // Derived: A2 also answers, A0 is the mouse asleep, a level above 100 is no reply.
        Assert.Equal(new PeripheralBattery(50, false), WlMouseBattery.Decode(Reply("00 A2 00 02 02 00 83 00 32")));
        Assert.True(WlMouseBattery.Decode(Reply("00 A0 00 02 02 00 83"))!.Asleep);
        Assert.Null(WlMouseBattery.Decode(Reply("00 A1 00 02 02 00 83 00 65")));
    }

    [Fact]
    public void Read_SendsTheFeature83Query_AndReadsPastTheEcho()
    {
        var (battery, sent, _) = Read(MiniProCable, "WLMouse Beast X Mini Pro",
            _ => new[] { Reply("00 00 00 02 02 00 83"), Reply("00 A1 00 02 02 00 83 01 61") });
        Assert.Equal(new PeripheralBattery(97, true), battery);
        Assert.Equal(Reply("00 00 00 02 02 00 83"), Assert.Single(sent));
        Assert.True(Read(Receiver, "WLMouse mouse", Each(_ => Reply("00 A0 00 02 02 00 83"))).Battery!.Asleep);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver, "WLMouse mouse");
}
