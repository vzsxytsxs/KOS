using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class EweadnBatteryTests
{
    // Replies from Wireless Battery's tests/beiying_driver_test.cpp and docs/eweadn.md (feature report 03, 64 bytes).
    static readonly byte[] LinkUp = Hex("03 50 00 01 00 00 01", 64), LinkDown = Hex("03 50 00 01 00 00 00", 64);
    static readonly byte[] S9Pro93 = Hex("03 50 00 0B 00 01 5D 21 07 01 90 65 04 A5 5A 00", 64);
    static readonly byte[] Charging57 = Hex("03 50 00 01 00 81 B9", 64);
    static readonly byte[] Cable80 = Hex("03 50 00 01 00 81 50", 64);
    static readonly byte[] Rk34 = Hex("03 50 00 0B 02 01 22 21 07 01 30 75 08 A5 5A", 64), Rk48 = Hex("03 50 00 0B 02 01 30", 64);
    static readonly byte[] Rk101 = Hex("03 50 00 0B 02 01 65", 64), Doc94 = Hex("03 50 00 0B 02 01 5E 21 07 01 90 65 04 A5 5A 00", 64);

    static readonly byte[] LinkQuery = Hex("03 97 50 00 00 47 00", 64), BatteryQuery = Hex("03 20 50 00 00 4F 81", 64);
    static readonly byte[] RkQuery = Hex("03 22 50 00 02 4F 81", 64);

    static Peripherals.Hid.HidDevice Mouse(ushort pid) => Device(Col(0x372E, pid, "mi_02", 0xFF00, 0x0001, 0, 0, 64));

    [Fact]
    public void Codec_BuildsTheDocumentedRequests_AndDecodesTheSamples()
    {
        Assert.Equal(LinkQuery[1..], EweadnBattery.Request(EweadnBattery.Link, 0x00, EweadnBattery.EweadnSequence));
        Assert.Equal(BatteryQuery[1..], EweadnBattery.Request(EweadnBattery.Battery, EweadnBattery.BatterySub, EweadnBattery.EweadnSequence));
        Assert.Equal(RkQuery[1..], EweadnBattery.Request(EweadnBattery.Battery, EweadnBattery.BatterySub, EweadnBattery.RkSequence));
        Assert.Equal((byte)1, EweadnBattery.Data(LinkUp, 0, rk: false));
        Assert.Equal(new PeripheralBattery(93, false), EweadnBattery.Decode(EweadnBattery.Data(S9Pro93, 0, false)!.Value));
        Assert.Equal(new PeripheralBattery(57, true), EweadnBattery.Decode(EweadnBattery.Data(Charging57, 0, false)!.Value));
        Assert.Equal(new PeripheralBattery(80, false), EweadnBattery.Decode(EweadnBattery.Data(Cable80, 0, false)!.Value));
        Assert.Equal(new PeripheralBattery(34, false), EweadnBattery.Decode(EweadnBattery.Data(Rk34, 2, true)!.Value));
        Assert.Equal(new PeripheralBattery(48, false), EweadnBattery.Decode(EweadnBattery.Data(Rk48, 2, true)!.Value));
        Assert.Equal(new PeripheralBattery(94, false), EweadnBattery.Decode(EweadnBattery.Data(Doc94, 2, true)!.Value));
        Assert.Null(EweadnBattery.Decode(EweadnBattery.Data(Rk101, 2, true)!.Value)); // 101 %
        Assert.Null(EweadnBattery.Data(S9Pro93, 2, true)); // sequence 00 answers an EWEADN request, not an RK one
        Assert.Null(EweadnBattery.Data(Hex("03 50 02 01 00 00 01", 64), 0, false)); // ack not 0
    }

    [Fact]
    public void Read_Receiver_ChecksTheLinkFirst()
    {
        var (battery, sent, _) = Read(Mouse(0x1026), "EWEADN wireless mouse",
            Each(r => r.SequenceEqual(LinkQuery) ? LinkUp : r.SequenceEqual(BatteryQuery) ? S9Pro93 : null));
        Assert.Equal(new PeripheralBattery(93, false), battery);
        Assert.Equal(new[] { LinkQuery, BatteryQuery }, sent);
    }

    [Fact]
    public void Read_ReceiverWithTheMouseOff_IsAsleep()
    {
        var (battery, sent, _) = Read(Mouse(0x103D), "EWEADN wireless mouse", Each(r => r.SequenceEqual(LinkQuery) ? LinkDown : null));
        Assert.Equal(new PeripheralBattery(null, null, Asleep: true), battery);
        Assert.Single(sent); // no battery query
    }

    [Fact]
    public void Read_Cable_AsksTheBatteryOnly()
    {
        var (battery, sent, _) = Read(Mouse(0x1027), "EWEADN S9 Ultra", Each(r => r.SequenceEqual(BatteryQuery) ? Cable80 : null));
        Assert.Equal(new PeripheralBattery(80, false), battery);
        Assert.Equal(BatteryQuery, Assert.Single(sent));
    }

    [Fact]
    public void Read_Rk_SkipsAStaleReply()
    {
        var (battery, sent, ms) = Read(Mouse(0x1019), "Royal Kludge M3", r => r.SequenceEqual(RkQuery) ? new[] { S9Pro93, Rk34 } : Array.Empty<byte[]>());
        Assert.Equal(new PeripheralBattery(34, false), battery);
        Assert.Equal(RkQuery, Assert.Single(sent));
        Assert.Equal(300, ms); // 200 ms, then 100 ms for the second read
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Mouse(0x1026), "EWEADN wireless mouse");
        Silent(Mouse(0x1019), "Royal Kludge M3");
    }
}
