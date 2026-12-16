using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class DeluxM800BatteryTests
{
    // No sample in the source's tests: replies derived from the documented layout (feature 0C: [2] 20, [6] link, [8..11] "M802",
    // [18] level, [19] state).
    static byte[] Reply(int link, int level, int state)
    {
        var r = Hex("0C 01 20 00 00 00 00 00 4D 38 30 32", 33);
        r[6] = (byte)link;
        r[18] = (byte)level;
        r[19] = (byte)state;
        return r;
    }

    static HidDevice Receiver(string product, ushort pid = 0x5B2F) => Device(Col(0x248A, pid, "mi_01", 0xFF00, 0x0001, 0, 0, 33, product));

    [Fact]
    public void Codec_DecodesTheLayout()
    {
        Assert.Equal(new PeripheralBattery(80, false), DeluxM800Battery.Decode(Reply(1, 80, 0)));
        Assert.Equal(new PeripheralBattery(60, true), DeluxM800Battery.Decode(Reply(1, 60, 1)));
        Assert.Equal(new PeripheralBattery(100, true), DeluxM800Battery.Decode(Reply(1, 0, 2))); // full
        Assert.Equal(new PeripheralBattery(null, true), DeluxM800Battery.Decode(Reply(0, 0, 1))); // charging, no level
        Assert.Null(DeluxM800Battery.Decode(Reply(0, 0, 0)));
        Assert.Null(DeluxM800Battery.Decode(Reply(1, 101, 0)));
        Assert.False(DeluxM800Battery.Answers(Hex("0C 01 21", 33)));
        Assert.Equal(Hex("01 20 00 07"), DeluxM800Battery.Request(7));
    }

    [Fact]
    public void Read_SendsTheStatusQuery_WithASequenceNumber()
    {
        var (battery, sent, _) = Read(Receiver("Wireless Receiver"), "Delux M800 Pro", Each(_ => Reply(1, 80, 0)));
        Assert.Equal(new PeripheralBattery(80, false), battery);
        var request = Assert.Single(sent);
        Assert.Equal(Hex("0C 01 20 00"), request[..4]);
        Assert.Equal(33, request.Length);
    }

    [Fact]
    public void Read_AsksAReceiverAgain_WhenItsLinkByteIs0()
    {
        var asks = 0;
        var (battery, sent, _) = Read(Receiver("Wireless Receiver"), "Delux M800 Pro", Each(_ => ++asks == 1 ? Reply(0, 0, 0) : Reply(1, 70, 0)));
        Assert.Equal(new PeripheralBattery(70, false), battery);
        Assert.Equal(2, sent.Count);
        Assert.Equal((byte)(sent[0][4] + 1), sent[1][4]);
    }

    [Fact]
    public void TheProductString_TellsTheSoraFromTheDelux()
    {
        foreach (ushort pid in new ushort[] { 0x5B2F, 0x5B2E })
        {
            Assert.Equal("Ninjutso Sora", VendorBatteryDriver.ClaimFamily(Receiver("Ninjutso Sora", pid))!.Model);
            Assert.Equal("Delux M800 Pro", VendorBatteryDriver.ClaimFamily(Receiver("Wireless Receiver", pid))!.Model);
        }
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget() => Silent(Receiver("Ninjutso Sora"), "Ninjutso Sora");
}
