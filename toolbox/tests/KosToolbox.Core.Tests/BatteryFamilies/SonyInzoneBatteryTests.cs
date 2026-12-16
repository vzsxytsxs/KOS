using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class SonyInzoneBatteryTests
{
    // The reply event of Wireless Battery's tests/sony_inzone_protocol_test.cpp, in report 02 with its length in front.
    const string Event50 = "04 FF 0B 00 96 C3 14 04 10 02 00 00 32 B5";

    static byte[] Report(string packet) => Hex($"02 {Hex(packet).Length:X2} {packet}", 64);

    /// <summary>A battery reply event for <paramref name="tid"/> with <paramref name="payload"/>, checksum filled (derived frame).</summary>
    static byte[] Reply(int tid, string payload, byte type = 0x10)
    {
        var body = Hex($"00 96 C3 14 04 {type:X2} {tid & 0xFF:X2} {tid >> 8:X2} {payload}");
        var sum = BatteryIo.Sum(body);
        return Report($"04 FF {body.Length + 1:X2} {Convert.ToHexString(body)} {sum:X2}");
    }

    static readonly Peripherals.Hid.HidDevice H9II = Device(Col(0x054C, 0x0FA8, "mi_03", 0xFF04, 0x0001, 64, 64, 0));
    static readonly Peripherals.Hid.HidDevice Buds = Device(Col(0x054C, 0x0EC2, "mi_03", 0xFF04, 0x0001, 64, 64, 0));

    [Fact]
    public void Codec_BuildsTheSourceRequests_AndDecodesItsReply()
    {
        Assert.Equal(Hex("0C 01 00 FC 08 96 C3 41 04 01 02 00 A1"), SonyInzoneBattery.Request(2));
        Assert.Equal(0xA2, SonyInzoneBattery.Request(3)[^1]);
        Assert.Equal(Hex("02 01 A2"), SonyInzoneBattery.Request(0x0102)[^3..]);
        Assert.Equal(Hex("0C 01 00 FC 08 96 C3 41 04 01 05 00 A4"), SonyInzoneBattery.Request(5));
        var payload = SonyInzoneBattery.Payload(Report(Event50), 2, 2);
        Assert.Equal(Hex("00 32"), payload);
        Assert.Equal(new PeripheralBattery(50, false), SonyInzoneBattery.Headset(payload));
        Assert.Null(SonyInzoneBattery.Payload(Report(Event50), 3, 2)); // another transaction
        Assert.Null(SonyInzoneBattery.Payload(Report(Event50[..^2] + "B4"), 2, 2)); // bad checksum
        Assert.Null(SonyInzoneBattery.Payload(Report(Event50.Replace("C3 14", "C3 24")[..^2] + "C5"), 2, 2)); // addressed to the dongle, not the PC
        Assert.True(SonyInzoneBattery.Headset(Hex("00 FF")).Asleep);
        // Buds: derived frames for the documented [status][percent] × left, right, case layout.
        Assert.Equal(new PeripheralBattery(60, null), SonyInzoneBattery.Buds(Hex("00 50 00 3C 00 64")));
        Assert.Equal(new PeripheralBattery(80, null), SonyInzoneBattery.Buds(Hex("00 50 00 FF 00 64")));
        Assert.True(SonyInzoneBattery.Buds(Hex("00 FF 00 FF 00 64")).Asleep);
    }

    [Fact]
    public void Read_SendsTheBatteryGet_AndMatchesItsTransaction()
    {
        var (battery, sent, _) = Read(H9II, "Sony INZONE H9 II", Each(r =>
        {
            int tid = r[11] | r[12] << 8; // [0] id, [1] length, packet from [2]: tid at packet [9..10]
            return Reply(tid, "01 4B");
        }));
        Assert.Equal(new PeripheralBattery(75, true), battery);
        var s = Assert.Single(sent);
        Assert.Equal(64, s.Length);
        Assert.Equal(Hex("02 0C 01 00 FC 08 96 C3 41 04 01"), s[..11]);
        Assert.True((s[11] | s[12] << 8) > 1); // tids 0 and 1 are never used
        Assert.Equal(BatteryIo.Sum(s.AsSpan(6, 7)), s[13]);
    }

    [Fact]
    public void Read_Buds_TakesTheLowerBudOutOfTheCase()
    {
        var (battery, _, _) = Read(Buds, "Sony INZONE Buds", Each(r => Reply(r[11] | r[12] << 8,"00 46 00 37 00 64", type: 0xA0)));
        Assert.Equal(new PeripheralBattery(55, null), battery);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(H9II, "Sony INZONE H9 II");
        Silent(Buds, "Sony INZONE Buds");
    }
}
