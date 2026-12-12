using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Batteries;
using Xunit;
using static KosToolbox.Core.Tests.BatteryHarness;

namespace KosToolbox.Core.Tests;

[Collection("PeripheralDriver statics")]
public class NordicStatusBatteryTests
{
    // Status replies laid out as Wireless Battery's tests/ninjutso_driver_test.cpp builds them (same 05 15 frame, 32 bytes):
    // [9] battery, [10] charging, [12] online.
    static byte[] Status(byte battery, bool charging = false, bool online = true, bool full = false) =>
        Hex($"05 15 00 00 00 00 00 00 00 {battery:X2} {(charging ? 1 : 0):X2} {(full ? 1 : 0):X2} {(online ? 1 : 0):X2}", 32);

    static readonly Peripherals.Hid.HidDevice Receiver = Device(Col(0x1915, 0xAC1C, "mi_02", 0xFFA0, 0x0001, 0, 0, 32));
    static readonly Peripherals.Hid.HidDevice Cable = Device(Col(0x1915, 0xAC11, "mi_02", 0xFFA0, 0x0001, 0, 0, 32));

    [Fact]
    public void Codec_DecodesTheSourceSamples_AndRejectsTheirBadFrames()
    {
        Assert.True(NordicStatusBattery.IsStatus(Status(32)));
        Assert.Equal(new PeripheralBattery(32, false), NordicStatusBattery.Decode(Status(32), cable: false));
        Assert.True(NordicStatusBattery.Decode(Status(32, true, online: false), cable: false).Asleep);
        Assert.Equal(new PeripheralBattery(32, true), NordicStatusBattery.Decode(Status(32, true, online: false), cable: true)); // a cable is always linked
        var wrongId = Status(32);
        wrongId[0] = 4;
        var wrongCommand = Status(32);
        wrongCommand[1] = 0x28;
        Assert.False(NordicStatusBattery.IsStatus(wrongId));
        Assert.False(NordicStatusBattery.IsStatus(wrongCommand));
        Assert.False(NordicStatusBattery.IsStatus(new byte[12]));
        Assert.False(NordicStatusBattery.IsStatus(Status(101)));
        // Derived (no source sample): [11] full on external power reads 100 % charging.
        Assert.Equal(new PeripheralBattery(100, true), NordicStatusBattery.Decode(Status(97, full: true), cable: true));
        Assert.Equal(Hex("15 00 00 01"), NordicStatusBattery.Request());
        // Ninjutso's reading of the same frame (ninjutso_driver_test.cpp): Status(0, charging) is 100 % charging.
        Assert.Equal(new PeripheralBattery(100, true), NordicStatusBattery.Decode(Status(0, true), cable: false, ninjutso: true));
        Assert.Equal(new PeripheralBattery(32, false), NordicStatusBattery.Decode(Status(32), cable: false, ninjutso: true));
        Assert.True(NordicStatusBattery.Decode(Status(0, true, online: false), cable: false, ninjutso: true).Asleep);
    }

    [Fact]
    public void Read_SendsTheStatusQuery_AndAsksAgainWhileTheMouseIsNotLinked()
    {
        var replies = new Queue<byte[]>(new[] { Status(32, true, online: false), Status(31) });
        var (battery, sent, _) = Read(Receiver, "Sprime PM1", Each(_ => replies.Dequeue()));
        Assert.Equal(new PeripheralBattery(31, false), battery);
        Assert.Equal(2, sent.Count);
        Assert.All(sent, s => Assert.Equal(Hex("05 15 00 00 01", 32), s));
    }

    [Fact]
    public void Read_AReceiverWhoseMouseStaysUnlinked_IsAsleep_AfterFourTries()
    {
        var (battery, sent, _) = Read(Receiver, "Sprime PM1", Each(_ => Status(0, true, online: false)));
        Assert.True(battery!.Asleep);
        Assert.Equal(4, sent.Count);
    }

    [Fact]
    public void Silent_GivesNoLevel_WithinTheBudget()
    {
        Silent(Receiver, "Sprime PM1");
        Silent(Cable, "Sprime PM1");
    }
}
